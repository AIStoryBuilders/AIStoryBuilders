// Browser storage for story media (Docs/Story-Media-Plan.md SM23): the origin private file system.
// A writable file only replaces the old one when it is closed, so a failed write leaves the old file.

async function folder(path, create) {
    let dir = await navigator.storage.getDirectory();
    for (const name of path) dir = await dir.getDirectoryHandle(name, { create });
    return dir;
}

async function file(path, name) {
    try { return await (await (await folder(path, false)).getFileHandle(name)).getFile(); }
    catch (e) { if (e.name === 'NotFoundError') return null; throw e; }
}

async function need(path, name) {
    const f = await file(path, name);
    if (!f) throw new Error('The file is missing.');
    return f;
}

// Asked once, the first time something is stored: without it the browser may clear media when space runs low.
let asked = false;
function keep() {
    if (asked) return;
    asked = true;
    navigator.storage.persist?.().catch(() => { });
}

export async function readText(path, name) { const f = await file(path, name); return f ? f.text() : null; }
export async function readBytes(path, name) { return new Uint8Array(await (await need(path, name)).arrayBuffer()); }

export async function writeBytes(path, name, bytes) {
    keep();
    const w = await (await (await folder(path, true)).getFileHandle(name, { create: true })).createWritable();
    try { await w.write(bytes); await w.close(); }
    catch (e) { try { await w.abort(); } catch { /* already closed */ } throw e; }
    return true;
}

export async function remove(path, name) {
    try { await (await folder(path, false)).removeEntry(name, { recursive: true }); }
    catch (e) { if (e.name !== 'NotFoundError') throw e; }
    return true;
}

export async function list(path) {
    const result = [];
    for (const sub of ['assets', 'outputs']) {
        try {
            for await (const [name, handle] of (await folder([...path, sub], false)).entries())
                if (handle.kind === 'file') result.push({ folder: sub, name, size: (await handle.getFile()).size });
        } catch (e) { if (e.name !== 'NotFoundError') throw e; }
    }
    return result;
}

export async function url(path, name, type) { return URL.createObjectURL(new Blob([await need(path, name)], { type })); }

export async function download(path, name, type, suggested) {
    const a = document.createElement('a');
    a.href = await url(path, name, type);
    a.download = suggested;
    document.body.appendChild(a);
    a.click();
    a.remove();
    setTimeout(() => URL.revokeObjectURL(a.href), 60000);
    return true;
}

export async function openSink(path, name) {
    keep();
    const dir = await folder(path, true);
    const handle = await dir.getFileHandle(name, { create: true });
    const w = await handle.createWritable();
    return {
        writeAt: (position, data) => w.write({ type: 'write', position, data }),
        commit: async () => { await w.close(); return (await handle.getFile()).size; },
        abort: async () => { try { await w.abort(); } catch { /* already closed */ } try { await dir.removeEntry(name); } catch { /* never there */ } }
    };
}
