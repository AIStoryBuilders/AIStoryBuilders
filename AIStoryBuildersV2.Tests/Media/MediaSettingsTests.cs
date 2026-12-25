using System.Net;
using AIStoryBuildersV2.Shared.Knowledge.Persistence;
using AIStoryBuildersV2.Shared.Llm;
using AIStoryBuildersV2.Shared.Media;
using AIStoryBuildersV2.Shared.Settings;

namespace AIStoryBuildersV2.Tests.Media;

public class MediaSettingsTests
{
    readonly MemoryMediaSettingsStore _store = new();
    readonly TestHost _host = new("x");
    readonly StubHandler _http = new((_, _) => StubHandler.Json("{}"));

    MediaSettingsService Service(StoredSettings? chat = null) =>
        new(_store, new MemoryChatSettingsStore(chat ?? StoredSettings.Default), _host, MediaSamples.Http(_http));

    [Fact]
    public async Task One_Google_key_turns_on_everything()
    {
        var s = Service();
        Assert.Equal(MediaCapabilities.None, await s.GetCapabilitiesAsync());
        await s.SaveKeyAsync(MediaProvider.GoogleAI, " key ");
        Assert.Equal(new MediaCapabilities(true, true, true), await s.GetCapabilitiesAsync());
        Assert.Equal("key", _store.Value.KeyOf(MediaProvider.GoogleAI));
    }

    [Theory]
    [InlineData(MediaProvider.OpenAI, true, false, false)]
    [InlineData(MediaProvider.ElevenLabs, false, true, false)]
    public async Task Other_keys_turn_on_only_what_they_can_do(MediaProvider provider, bool images, bool speech, bool motion)
    {
        var s = Service();
        await s.SaveKeyAsync(provider, "key");
        Assert.Equal(new MediaCapabilities(images, speech, motion), await s.GetCapabilitiesAsync());
    }

    [Fact]
    public async Task A_new_key_does_not_replace_an_earlier_choice()
    {
        var s = Service();
        await s.SaveKeyAsync(MediaProvider.ElevenLabs, "a");
        await s.SaveKeyAsync(MediaProvider.GoogleAI, "b");
        Assert.Equal(nameof(MediaProvider.ElevenLabs), (await s.GetAsync()).Speech.Provider);
    }

    [Fact]
    public async Task Clearing_a_key_turns_off_what_used_it()
    {
        var s = Service();
        await s.SaveKeyAsync(MediaProvider.GoogleAI, "key");
        var raised = 0;
        s.Changed += () => raised++;
        await s.ClearKeyAsync(MediaProvider.GoogleAI);
        Assert.Equal(MediaCapabilities.None, await s.GetCapabilitiesAsync());
        Assert.Null((await s.GetAsync()).Image.Provider);
        Assert.Equal(1, raised);
    }

    [Fact]
    public async Task Motion_needs_images()
    {
        var s = Service();
        await s.SaveKeyAsync(MediaProvider.GoogleAI, "key");
        await s.SaveChoiceAsync(MediaFeature.Image, MediaFeatureChoice.Off);
        Assert.Equal(new MediaCapabilities(false, true, false), await s.GetCapabilitiesAsync());
    }

    [Fact]
    public async Task A_host_without_media_has_no_clients()
    {
        var s = Service();
        await s.SaveKeyAsync(MediaProvider.GoogleAI, "key");
        _host.SupportsMedia = false;
        var clients = new MediaClientProvider(s, MediaSamples.Http(_http), _host);
        Assert.Equal(MediaCapabilities.None, await s.GetCapabilitiesAsync());
        Assert.Null(await clients.GetImageAsync());
        Assert.Null(await clients.GetSpeechAsync());
        Assert.Null(await clients.GetMotionAsync());
    }

    [Fact]
    public async Task The_chat_key_is_copied_only_for_the_same_company()
    {
        var s = Service(new StoredSettings(nameof(LlmProvider.GoogleAI), "m", null, "chat-key"));
        Assert.False(await s.CopyChatKeyAsync(MediaProvider.OpenAI));
        Assert.False(await s.CopyChatKeyAsync(MediaProvider.ElevenLabs));
        Assert.True(await s.CopyChatKeyAsync(MediaProvider.GoogleAI));
        Assert.Equal("chat-key", _store.Value.KeyOf(MediaProvider.GoogleAI));
    }

    [Fact]
    public async Task Browser_settings_round_trip_and_bad_json_means_off()
    {
        var kv = new InMemoryKeyValueStore();
        var store = new BrowserMediaSettingsStore(kv);
        await store.SaveAsync(StoredMediaSettings.Default with { Image = new("GoogleAI", "m"), Keys = new Dictionary<string, string> { ["GoogleAI"] = "k" } });
        var back = await store.LoadAsync();
        Assert.Equal("m", back.Image.Model);
        Assert.Equal("k", back.KeyOf(MediaProvider.GoogleAI));
        await kv.SetAsync(MediaConstants.BrowserSettingsKey, "{nope");
        Assert.Null((await store.LoadAsync()).Image.Provider);
    }

    [Fact]
    public void Printing_settings_never_shows_a_key() =>
        Assert.DoesNotContain("secret", (StoredMediaSettings.Default with { Keys = new Dictionary<string, string> { ["OpenAI"] = "secret" } }).ToString());

    [Fact]
    public async Task Check_sends_the_key_in_a_header_only()
    {
        var s = Service();
        await s.SaveKeyAsync(MediaProvider.ElevenLabs, "my-key");
        Assert.Null(await s.CheckKeyAsync(MediaProvider.ElevenLabs));
        var sent = Assert.Single(_http.Sent);
        Assert.Equal("my-key", sent.Headers["xi-api-key"]);
        Assert.DoesNotContain("my-key", sent.Uri.ToString());
    }

    [Fact]
    public async Task Check_reports_a_rejected_key()
    {
        var s = new MediaSettingsService(_store, new MemoryChatSettingsStore(StoredSettings.Default), _host,
            MediaSamples.Http(new StubHandler((_, _) => StubHandler.Json("{}", HttpStatusCode.Unauthorized))));
        await s.SaveKeyAsync(MediaProvider.OpenAI, "bad");
        Assert.Contains("rejected", await s.CheckKeyAsync(MediaProvider.OpenAI));
    }

    [Fact]
    public async Task Lip_sync_costs_extra_so_it_is_only_on_when_chosen_and_only_with_clips_and_voices()
    {
        var s = Service();
        await s.SaveKeyAsync(MediaProvider.GoogleAI, "a");
        await s.SaveKeyAsync(MediaProvider.ElevenLabs, "b");
        Assert.False((await s.GetCapabilitiesAsync()).LipSync);
        await s.SaveChoiceAsync(MediaFeature.LipSync, new(nameof(MediaProvider.ElevenLabs), null));
        Assert.True((await s.GetCapabilitiesAsync()).LipSync);
        Assert.Equal("eleven_lipsync_v1", (await s.ResolveAsync(MediaFeature.LipSync))!.Value.Model);
        await s.SaveChoiceAsync(MediaFeature.Speech, MediaFeatureChoice.Off);
        Assert.False((await s.GetCapabilitiesAsync()).LipSync);
        await s.ClearKeyAsync(MediaProvider.ElevenLabs);
        Assert.Null((await s.GetAsync()).Choice(MediaFeature.LipSync).Provider);
    }

    [Fact]
    public void Settings_from_before_lip_sync_still_load() =>
        Assert.Null(MediaSettingsService.Parse("""{"version":1,"image":{"provider":"GoogleAI","model":"m"}}""").Choice(MediaFeature.LipSync).Provider);
}
