// Offers the app's tools to AI agents in this browser through WebMCP (Docs/Architecture.md, WM §5). It only passes calls to
// .NET: BrowserWebMcpHost.InvokeToolAsync. WebMCP is a draft and its API has moved, so every known shape is handled here and
// nowhere else:
//   window.toolManager.registerTool({ name, naturalLanguageProperties, execute })    the draft of December 2026
//   document.modelContext.registerTool({ name, description, inputSchema, execute })  Chrome and Edge origin trials
//   navigator.modelContext.registerTool(...)                                         earlier trial versions
let registration = null;

function registrar() {
    if (typeof window.toolManager?.registerTool === 'function') return { target: window.toolManager, nested: true };
    if (typeof document.modelContext?.registerTool === 'function') return { target: document.modelContext, nested: false };
    if (typeof navigator.modelContext?.registerTool === 'function') return { target: navigator.modelContext, nested: false };
    return null;
}

export const isSupported = () => registrar() !== null;

export function useTrialTokens(tokens) {
    for (const token of tokens ?? []) {
        if (!token) continue;
        const meta = document.createElement('meta');
        meta.httpEquiv = 'origin-trial';
        meta.content = token;
        document.head.append(meta);
    }
}

function definition(tool, dotnet, nested) {
    const execute = async input => JSON.parse(await dotnet.invokeMethodAsync('InvokeToolAsync', tool.name, JSON.stringify(input ?? {})));
    const about = {
        title: tool.title,
        description: tool.description,
        inputSchema: tool.inputSchema,
        annotations: { readOnlyHint: tool.readOnly, consequentialHint: tool.consequential },
    };
    return nested
        ? { name: tool.name, naturalLanguageProperties: { ...about, outputSchema: {} }, execute }
        : { name: tool.name, ...about, execute };
}

/** Registers the tools in place of the ones registered before. Returns what went wrong, or null. All or nothing. */
export async function register(tools, dotnet) {
    unregisterAll();
    const found = registrar();
    if (!found) return "This browser doesn't support WebMCP.";
    const controller = new AbortController();
    registration = { controller, target: found.target, names: [] };
    try {
        for (const tool of tools) {
            await found.target.registerTool(definition(tool, dotnet, found.nested), { signal: controller.signal });
            registration.names.push(tool.name);
        }
        return null;
    } catch (error) {
        unregisterAll();
        return error?.message || String(error);
    }
}

export function unregisterAll() {
    if (!registration) return;
    const { controller, target, names } = registration;
    registration = null;
    controller.abort();
    // Versions from before the abort signal.
    if (typeof target.unregisterTool === 'function') {
        for (const name of names) { try { target.unregisterTool(name); } catch { /* the signal already removed it */ } }
    }
}

/** Finds app_info the way an agent does and runs it. Returns what is wrong, or null. */
export async function check(expected) {
    const context = document.modelContext ?? navigator.modelContext;
    if (typeof context?.getTools !== 'function') return registration?.names.length === expected ? null : 'Not every tool is registered.';
    const mine = (await context.getTools()).filter(t => registration?.names.includes(t.name));
    if (mine.length !== expected) return `The browser shows ${mine.length} of ${expected} tools.`;
    const info = mine.find(t => t.name === 'app_info');
    if (!info) return null;   // "Read stories" is off
    const result = typeof info.execute === 'function' ? await info.execute({})
        : typeof context.executeTool === 'function' ? await context.executeTool(info, {}) : null;
    return result === null || JSON.stringify(result).includes('AI StoryBuilders') ? null : 'The app_info tool gave an unexpected answer.';
}
