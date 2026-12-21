#if WINDOWS
using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using AIStoryBuildersV2.Shared.Hosting;
using AIStoryBuildersV2.Shared.Mcp;
using AIStoryBuildersV2.Shared.Stories;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace AIStoryBuildersV2.Services;

/// <summary>
/// The local MCP server (Docs/Architecture.md, MC §5.5): Kestrel on 127.0.0.1 only, Streamable HTTP at /mcp, no
/// authentication. Requests whose Host or Origin isn't this server's own are refused, so a web page in the user's browser
/// can't call it (MC-D2). It starts and stops when the setting changes (MC-D3).
/// </summary>
public sealed class McpServerHost(McpSettingsService settings, McpToolCatalog catalog, LogService log) : IMcpServerStatus, IAsyncDisposable
{
    readonly SemaphoreSlim _gate = new(1, 1);
    WebApplication? _app;

    public McpServerState State { get; private set; } = McpServerState.Off;
    public string? Url { get; private set; }
    public string? Error { get; private set; }
    public int ToolCount { get; private set; }
    (int Port, AgentToolGroups Groups) _running;
    public event Action? Changed;

    public void Start()
    {
        settings.Changed += () => _ = ApplyAsync();
        _ = ApplyAsync();
    }


    async Task ApplyAsync()
    {
        await _gate.WaitAsync();
        try
        {
            McpSettings s;
            try { s = await settings.GetAsync(); }
            catch (Exception ex)
            {
                await StopAsync();
                Set(McpServerState.Failed, null, "The MCP settings couldn't be read: " + ex.Message);
                return;
            }
            // The other settings are read at each call, so a restart would only drop connected agents.
            if (s.Enabled && State == McpServerState.Running && _running == (s.Port, s.Groups)) return;
            await StopAsync();
            if (!s.Enabled) { Set(McpServerState.Off, null, null); return; }
            Set(McpServerState.Starting, null, null);
            try
            {
                List<McpTool> tools = [.. catalog.ToolsIn(s.Groups)];
                _app = Build(s.Port, tools);
                await _app.StartAsync();
                (_running, ToolCount) = ((s.Port, s.Groups), tools.Count);
                Set(McpServerState.Running, $"http://127.0.0.1:{s.Port}/mcp", null);
                log.WriteToLog($"MCP server running on port {s.Port}.");
            }
            catch (Exception ex)
            {
                await StopAsync();
                var inUse = ex is IOException { InnerException: SocketException { SocketErrorCode: SocketError.AddressAlreadyInUse } } or SocketException { SocketErrorCode: SocketError.AddressAlreadyInUse }
                            || ex.Message.Contains("address already in use", StringComparison.OrdinalIgnoreCase);
                Set(McpServerState.Failed, null, inUse ? $"Port {s.Port} is in use." : ex.Message);
                log.WriteToLog($"MCP server didn't start: {ex.GetType().Name}: {ex.Message}");
            }
        }
        finally { _gate.Release(); }
    }

    void Set(McpServerState state, string? url, string? error)
    {
        (State, Url, Error) = (state, url, error);
        Changed?.Invoke();
    }

    WebApplication Build(int port, IEnumerable<McpTool> tools)
    {
        var builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions { ContentRootPath = AppContext.BaseDirectory, ApplicationName = "AIStoryBuildersV2" });
        builder.Logging.ClearProviders();
        // Loopback only: never 0.0.0.0, and not "localhost", which can mean IPv6 and other names too (§9).
        builder.WebHost.ConfigureKestrel(k => k.Listen(IPAddress.Loopback, port));
        builder.Services.AddMcpServer(o => o.ServerInfo = new Implementation { Name = "AI StoryBuilders", Version = AppRelease.Version })
            .WithHttpTransport()
            .WithTools(tools.Select(Tool));
        var app = builder.Build();
        app.Use((context, next) => Guard(context, port) is { } refused ? refused : next(context));
        app.MapMcp("/mcp");
        return app;
    }

    /// <summary>Sends the first message of an MCP client to this server's own address.</summary>
    public async Task<string?> CheckAsync()
    {
        if (Url is not { } url) return "The MCP server isn't running.";
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
        using var request = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = new StringContent("""{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-06-18","capabilities":{},"clientInfo":{"name":"check","version":"1"}}}""",
                System.Text.Encoding.UTF8, "application/json"),
        };
        request.Headers.Accept.ParseAdd("application/json, text/event-stream");
        try
        {
            using var response = await http.SendAsync(request);
            return response.IsSuccessStatusCode && (await response.Content.ReadAsStringAsync()).Contains("AI StoryBuilders", StringComparison.Ordinal)
                ? null : $"The MCP server answered {(int)response.StatusCode}.";
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException) { return "The MCP server didn't answer: " + ex.Message; }
    }

    /// <summary>Host, Origin and (for POST) Content-Type checks (MC-D2, §9). Null lets the request through.</summary>
    internal static Task? Guard(HttpContext context, int port)
    {
        var request = context.Request;
        string[] own = [$"127.0.0.1:{port}", $"localhost:{port}"];
        if (!own.Contains(request.Host.Value, StringComparer.OrdinalIgnoreCase)) return Refuse(context, StatusCodes.Status403Forbidden, "Wrong Host.");
        if (request.Headers.Origin is { Count: > 0 } origin && !own.Any(h => string.Equals(origin.ToString(), "http://" + h, StringComparison.OrdinalIgnoreCase)))
            return Refuse(context, StatusCodes.Status403Forbidden, "Wrong Origin.");
        // A JSON body forces a browser to ask first (CORS preflight), which this server never approves.
        if (HttpMethods.IsPost(request.Method) && request.ContentType?.Split(';')[0].Trim().Equals("application/json", StringComparison.OrdinalIgnoreCase) != true)
            return Refuse(context, StatusCodes.Status415UnsupportedMediaType, "Send application/json.");
        if (HttpMethods.IsOptions(request.Method)) return Refuse(context, StatusCodes.Status403Forbidden, "Not allowed.");
        return null;
    }

    static Task Refuse(HttpContext context, int status, string message)
    {
        context.Response.StatusCode = status;
        return context.Response.WriteAsync(message);
    }

    static McpServerTool Tool(McpTool tool) => new ErrorFlagTool(McpServerTool.Create(tool.Function, new McpServerToolCreateOptions
    {
        Name = tool.Function.Name,
        Description = tool.Function.Description,
        ReadOnly = tool.ReadOnly,
        Destructive = tool.Destructive,
        OpenWorld = tool.Paid,
    }));

    /// <summary>A Shared tool reports a failure as {"error": …}; MCP clients expect isError on it.</summary>
    sealed class ErrorFlagTool(McpServerTool inner) : DelegatingMcpServerTool(inner)
    {
        public override async ValueTask<CallToolResult> InvokeAsync(RequestContext<CallToolRequestParams> request, CancellationToken ct = default)
        {
            var result = await base.InvokeAsync(request, ct);
            if (result.Content is [TextContentBlock { Text: { } text }, ..] && IsError(text)) result.IsError = true;
            return result;
        }

        static bool IsError(string text)
        {
            if (!text.StartsWith("{\"" + McpToolCatalog.ErrorProperty + "\"", StringComparison.Ordinal)) return false;
            try
            {
                using var doc = JsonDocument.Parse(text);
                return doc.RootElement.ValueKind == JsonValueKind.Object && doc.RootElement.TryGetProperty(McpToolCatalog.ErrorProperty, out _);
            }
            catch (JsonException) { return false; }
        }
    }

    async Task StopAsync()
    {
        if (_app is not { } app) return;
        _app = null;
        try
        {
            using var wait = new CancellationTokenSource(TimeSpan.FromSeconds(3));
            await app.StopAsync(wait.Token);
            await app.DisposeAsync();
        }
        catch (Exception ex) { log.WriteToLog($"MCP server stop: {ex.GetType().Name}: {ex.Message}"); }
    }

    public async ValueTask DisposeAsync()
    {
        await _gate.WaitAsync();
        try { await StopAsync(); }
        finally { _gate.Release(); }
    }
}
#endif
