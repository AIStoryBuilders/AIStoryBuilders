using AIStoryBuildersV2.Shared.Llm;
using AIStoryBuildersV2.Shared.Media;

namespace AIStoryBuildersV2.Shared.Settings;

/// <summary>What the "?" beside a key explains. Chat and media providers share these (KH-D6).</summary>
public enum KeyHelpTopic { OpenAI, AzureOpenAI, Anthropic, GoogleAI, ElevenLabs, DataExchange, Ollama }

/// <param name="Title">The dialog's title.</param>
/// <param name="HeadingId">The id of the level-3 heading in Docs/User-Guide.md that holds the steps.</param>
/// <param name="PageUrl">The provider's public page; null for DataExchange, whose address is configuration (D34).</param>
public sealed record KeyHelpEntry(KeyHelpTopic Topic, string Title, string HeadingId, string? PageUrl);

/// <summary>
/// Where people get each provider's key (KH-D5). The steps themselves live only in the user guide; a test checks that the
/// guide links to the same pages.
/// </summary>
public static class ProviderKeyHelp
{
    /// <summary>Null when the provider needs no help (the testing provider).</summary>
    public static KeyHelpTopic? TopicFor(LlmProvider provider) => provider switch
    {
        LlmProvider.OpenAI => KeyHelpTopic.OpenAI,
        LlmProvider.AzureOpenAI => KeyHelpTopic.AzureOpenAI,
        LlmProvider.Anthropic => KeyHelpTopic.Anthropic,
        LlmProvider.GoogleAI => KeyHelpTopic.GoogleAI,
        LlmProvider.DataExchange => KeyHelpTopic.DataExchange,
        LlmProvider.Ollama => KeyHelpTopic.Ollama,
        _ => null,
    };

    /// <inheritdoc cref="TopicFor(LlmProvider)"/>
    public static KeyHelpTopic? TopicFor(MediaProvider provider) => provider switch
    {
        MediaProvider.GoogleAI => KeyHelpTopic.GoogleAI,
        MediaProvider.OpenAI => KeyHelpTopic.OpenAI,
        MediaProvider.ElevenLabs => KeyHelpTopic.ElevenLabs,
        _ => null,
    };

    public static KeyHelpEntry Get(KeyHelpTopic topic) => topic switch
    {
        KeyHelpTopic.OpenAI => new(topic, "Get an OpenAI API key", "openai-key", "https://platform.openai.com/api-keys"),
        KeyHelpTopic.AzureOpenAI => new(topic, "Get an Azure OpenAI key and endpoint", "azure-openai-key", "https://portal.azure.com/"),
        KeyHelpTopic.Anthropic => new(topic, "Get an Anthropic API key", "anthropic-key", "https://platform.claude.com/keys/api-keys"),
        KeyHelpTopic.GoogleAI => new(topic, "Get a Google AI API key", "google-ai-key", "https://aistudio.google.com/apikey"),
        KeyHelpTopic.ElevenLabs => new(topic, "Get an ElevenLabs API key", "elevenlabs-key", "https://elevenlabs.io/app/developers/api-keys"),
        KeyHelpTopic.DataExchange => new(topic, "Get a Blazor DataExchange token", "blazor-dataexchange-token", null),
        KeyHelpTopic.Ollama => new(topic, "Set up Ollama", "ollama-setup", "https://ollama.com/download"),
        _ => throw new ArgumentOutOfRangeException(nameof(topic), topic, null),
    };
}
