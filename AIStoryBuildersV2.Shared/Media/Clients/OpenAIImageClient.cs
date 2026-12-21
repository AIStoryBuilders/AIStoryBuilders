using System.Text.Json;
using System.Text.Json.Nodes;

namespace AIStoryBuildersV2.Shared.Media;

/// <summary>OpenAI's Image API: generations without references, edits with them (Docs/Contracts.md, SM §6.10).</summary>
public sealed class OpenAIImageClient(MediaHttp http, string model, string key, bool isBrowser) : IImageClient
{
    const string Size = "1536x1024";

    public string Signature => "OpenAI\n" + model;

    /// <summary>OpenAI documents no limit; its examples use four.</summary>
    public int MaxReferences => 4;
    public int MaxCharacterReferences => 3;

    public async Task<MediaOutcome<MediaBytes>> CreateAsync(ImageRequest request, CancellationToken ct)
    {
        var reply = await http.SendAsync(MediaProvider.OpenAI, key, () => request.References.Count == 0 ? Generate(request) : Edit(request), ct, isBrowser);
        if (!reply.Ok) return MediaOutcome<MediaBytes>.From(reply);
        try
        {
            using var doc = JsonDocument.Parse(reply.Body);
            var data = Convert.FromBase64String(doc.RootElement.GetProperty("data")[0].GetProperty("b64_json").GetString()!);
            return MediaOutcome<MediaBytes>.Ok(new(MediaFile.MatchesContent("png", data) ? "image/png" : "image/jpeg", data));
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or IndexOutOfRangeException or FormatException or ArgumentNullException or InvalidOperationException)
        {
            return MediaOutcome<MediaBytes>.Refused("The provider returned no image. It may have declined the request.");
        }
    }

    HttpRequestMessage Generate(ImageRequest request) => new(HttpMethod.Post, "v1/images/generations")
    {
        Content = new StringContent(new JsonObject { ["model"] = model, ["prompt"] = request.Prompt, ["size"] = Size, ["output_format"] = "jpeg" }.ToJsonString(),
            System.Text.Encoding.UTF8, "application/json"),
    };

    HttpRequestMessage Edit(ImageRequest request)
    {
        var form = new MultipartFormDataContent
        {
            { new StringContent(model), "model" }, { new StringContent(request.Prompt), "prompt" },
            { new StringContent(Size), "size" }, { new StringContent("jpeg"), "output_format" },
        };
        for (var i = 0; i < request.References.Count; i++)
        {
            var image = request.References[i].Image;
            var part = new ByteArrayContent(image.Data);
            part.Headers.ContentType = new(image.MimeType);
            form.Add(part, "image[]", $"reference{i + 1}.{MediaFile.ExtensionFor(image.MimeType)}");
        }
        return new(HttpMethod.Post, "v1/images/edits") { Content = form };
    }
}
