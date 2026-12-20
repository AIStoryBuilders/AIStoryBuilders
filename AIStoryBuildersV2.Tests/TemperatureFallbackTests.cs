using AIStoryBuildersV2.Shared.AI;
using Microsoft.Extensions.AI;

namespace AIStoryBuildersV2.Tests;

public class TemperatureFallbackTests
{
    sealed class PickyClient : IChatClient
    {
        public List<float?> Sent { get; } = [];

        public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
        {
            Check(options);
            return Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, "ok")));
        }

        public async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null,
            [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            await Task.Yield();
            Check(options);
            yield return new ChatResponseUpdate(ChatRole.Assistant, "ok");
        }

        void Check(ChatOptions? options)
        {
            Sent.Add(options?.Temperature);
            if (options?.Temperature is not null) throw new HttpRequestException("Anthropic API error 400: `temperature` is deprecated for this model.");
        }

        public object? GetService(Type serviceType, object? serviceKey = null) => null;
        public void Dispose() { }
    }

    static async Task Ask(IChatClient client, bool streaming, ChatOptions options)
    {
        if (!streaming) { Assert.Equal("ok", (await client.GetResponseAsync("hi", options)).Text); return; }
        var text = "";
        await foreach (var update in client.GetStreamingResponseAsync("hi", options)) text += update.Text;
        Assert.Equal("ok", text);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ARejectedTemperature_IsRemembered(bool streaming)
    {
        var inner = new PickyClient();
        var client = new TemperatureFallbackChatClient(inner);
        var options = new ChatOptions { Temperature = 0.5f };
        await Ask(client, streaming, options);
        await Ask(client, streaming, options);
        await Ask(client, !streaming, options);

        Assert.Equal([0.5f, null, null, null], inner.Sent);
        Assert.Equal(0.5f, options.Temperature);
    }

    [Fact]
    public async Task TheRejection_IsRememberedForThatModelOnly()
    {
        var inner = new PickyClient();
        var client = new TemperatureFallbackChatClient(inner);
        await Ask(client, false, new ChatOptions { Temperature = 0.5f, ModelId = "a" });
        await Ask(client, false, new ChatOptions { Temperature = 0.5f, ModelId = "b" });
        Assert.Equal([0.5f, null, 0.5f, null], inner.Sent);
    }
}
