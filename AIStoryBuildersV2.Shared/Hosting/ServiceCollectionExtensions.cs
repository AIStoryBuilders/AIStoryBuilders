using AIStoryBuildersV2.Shared.AI;
using AIStoryBuildersV2.Shared.Graph;
using AIStoryBuildersV2.Shared.Llm;
using AIStoryBuildersV2.Shared.Media;
using AIStoryBuildersV2.Shared.Settings;
using AIStoryBuildersV2.Shared.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Radzen;

namespace AIStoryBuildersV2.Shared.Hosting;

public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Registers the shared services used by both the MAUI (Windows) app and the Web (WASM) app (Docs/Architecture.md, V2 §5.3).
    /// The host registers its own services first: <see cref="IHostCapabilities"/>, <see cref="IFileExportService"/>,
    /// <see cref="IStoryPersistence"/>, <see cref="IStoryLibraryStore"/>, <see cref="IAppDataStore"/>,
    /// the embedding generator and an <see cref="HttpClient"/>.
    /// </summary>
    public static IServiceCollection AddAIStoryBuildersV2Shared(this IServiceCollection services)
    {
        services.AddRadzenComponents();
        // Scoped: in MAUI, IJSRuntime is scoped to the BlazorWebView, so a singleton would capture the root one and fail.
        services.AddScoped<BrowserInterop>();
        services.AddSingleton<AppSession>();
        // The browser host registers OnlineUpdateCheck (plan Q24).
        services.TryAddSingleton<IUpdateCheck, NoUpdateCheck>();

        // The .stybld and graph manifests carry V1's version as a fixed format version (D6).
        services.AddSingleton(new AppMetadata { Version = StoryStorageConstants.StybldFormatVersion });
        services.TryAddSingleton<IEmbeddingGenerator<string, Embedding<float>>, UnavailableEmbeddingGenerator>();
        services.AddSingleton<LogService>();
        services.AddSingleton<OrchestratorMethods>();
        services.AddSingleton<StoryGraphCache>();
        services.AddSingleton<IGraphBuilder, GraphBuilder>();
        services.AddSingleton<AIStoryBuildersService>();

        // AI settings and the capability gate (D7, D9, D10). The host registers ISettingsStore.
        services.AddSingleton<IModelCapabilityProbe, ModelCapabilityProbe>();
        services.AddSingleton<AppSettingsService>();
        services.AddSingleton<IAppSettingsService>(sp => sp.GetRequiredService<AppSettingsService>());
        services.AddSingleton<IChatClientProvider>(sp => sp.GetRequiredService<AppSettingsService>());

        // Blazor DataExchange (D34). The Web host binds DataExchangeOptions from configuration; the empty default means
        // "not configured", so the user types the gateway URL in Settings.
        services.TryAddSingleton(new DataExchangeOptions());
        services.AddSingleton<DataExchangeConnectService>();

        // Story graph (D17, D26) and manuscript import.
        services.AddSingleton<IGraphQueryService, GraphQueryService>();
        services.AddSingleton<IGraphMutationService, GraphMutationService>();
        services.AddSingleton<ITimelineSummaryGenerator, TimelineSummaryGenerator>();
        services.AddSingleton<ManuscriptParsingService>();
        services.AddSingleton<ParagraphAiHelper>();
        services.AddSingleton<StoryChat.IStoryChatService, StoryChat.StoryChatService>();

        // Per-story knowledge bases (D12, D13). MAUI replaces the deleter with the Recycle Bin one.
        services.TryAddSingleton<Knowledge.IFileDeleter, Knowledge.PermanentFileDeleter>();
        services.AddSingleton<Knowledge.IStoryKnowledgeBaseProvider, Knowledge.StoryKnowledgeBaseProvider>();
        services.AddScoped<Knowledge.ICurrentStoryKnowledgeBase, Knowledge.CurrentStoryKnowledgeBase>();

        // Story media (Docs/Architecture.md, SM §5.1). The host registers IMediaStore and IMediaSettingsStore. Anything that touches
        // IJSRuntime is scoped; there is one scope per web view, so a job survives tab switches (SM18).
        services.TryAddSingleton(_ => MediaHttp.Create());
        services.AddSingleton<MediaSettingsService>();
        services.AddSingleton<IMediaSettingsService>(sp => sp.GetRequiredService<MediaSettingsService>());
        services.AddSingleton<IMediaClientProvider, MediaClientProvider>();
        services.AddSingleton<MediaTextAssistant>();
        services.TryAddSingleton<IMediaPackagePicker, NoMediaPackagePicker>();
        services.AddScoped<MediaIndexService>();
        services.AddScoped<IMediaRenderer, MediaRenderer>();
        services.AddScoped<MediaJobService>();
        services.AddScoped<IMediaJobService>(sp => sp.GetRequiredService<MediaJobService>());
        services.AddScoped<MediaPackageService>();
        services.AddScoped<Components.StoryMedia.MediaUi>();

        // "Search knowledgebase" (D14-D16).
        services.AddSingleton<KnowledgeAssist.KnowledgeSearchChoice>();
        services.AddSingleton<KnowledgeAssist.IKnowledgeContextRetriever, KnowledgeAssist.KnowledgeContextRetriever>();

        // The AI agent tools (Docs/Architecture.md, MC §5.5 and WM §5). The Windows host serves them with an MCP server, the browser
        // host through WebMCP; each registers the settings store and the status.
        services.TryAddSingleton<Mcp.IMcpSettingsStore, Mcp.NoMcpSettingsStore>();
        services.TryAddSingleton<Mcp.IMcpServerStatus, Mcp.NoMcpServerStatus>();
        services.AddSingleton<Mcp.McpSettingsService>();
        services.AddSingleton<Mcp.TitleLocks>();
        services.AddSingleton<Mcp.EstimateLedger>(_ => new());
        services.AddSingleton<Mcp.UiScope>();
        services.AddSingleton<Mcp.McpToolCatalog>();
        services.AddSingleton<Mcp.AgentGate>();
        services.AddSingleton<Mcp.AgentToolBridge>();
        services.AddScoped<Mcp.IAgentPrompt, Components.Agents.DialogAgentPrompt>();
        return services;
    }
}
