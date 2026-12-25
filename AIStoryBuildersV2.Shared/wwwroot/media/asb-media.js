// Story media encoder (Docs/Contracts.md, SM §6.8). Runs in the web view on both hosts. Mediabunny is vendored unmodified.
import * as MB from './vendor/mediabunny.min.js';

// 96 kbit/s: Windows' AAC encoder accepts 96, 128, 160 and 192 only.
const FADE = 0.5, ZOOM = 0.08, RATE = 48000, CHUNK = 1 << 20, BITRATE = 96000;
// Seconds until a clip's colours settle. Its very first frames have more contrast than the rest, and correcting by those fades the picture.
const SETTLED = 0.75;
// The most a steady picture may be enlarged to hide a creeping camera, and how often a clip's framing is looked at.
const MOST_ZOOM = 1.15, LOOK = 0.5;
const cancelled = new Set();

export async function support() {
    if (typeof VideoEncoder === 'undefined' || typeof AudioEncoder === 'undefined') return { h264: false, aac: false, vp9: false, opus: false };
    const size = { width: 1920, height: 1080 }, sound = { numberOfChannels: 1, sampleRate: RATE, bitrate: BITRATE };
    const [h264, aac, vp9, opus] = await Promise.all([
        MB.canEncodeVideo('avc', size), MB.canEncodeAudio('aac', sound), MB.canEncodeVideo('vp9', size), MB.canEncodeAudio('opus', sound)]);
    return { h264, aac, vp9, opus };
}

export function cancel(id) { cancelled.add(id); }

// plan: RenderPlan (camelCase). net: WriteAt(position, bytes) and Progress(0..1). Returns the length in seconds.
export async function render(plan, net, id) {
    const webm = plan.container === 'webm';
    const stream = new WritableStream({ write: c => net.invokeMethodAsync('WriteAt', c.position, c.data) });
    const output = new MB.Output({
        format: webm ? new MB.WebMOutputFormat() : new MB.Mp4OutputFormat({ fastStart: false }),
        target: new MB.StreamTarget(stream, { chunked: true, chunkSize: CHUNK })
    });
    let canvas, ctx, video, audio;
    if (!plan.audioOnly) {
        canvas = new OffscreenCanvas(plan.width, plan.height);
        ctx = canvas.getContext('2d', { alpha: false });
        // Not 'high': it takes almost twice as long, and the pictures are only enlarged a little.
        ctx.imageSmoothingQuality = 'medium';
        video = new MB.CanvasSource(canvas, { codec: webm ? 'vp9' : 'avc', bitrate: 5e6, keyFrameInterval: 5 });
        output.addVideoTrack(video, { frameRate: plan.fps });
    }
    if (plan.items.some(i => i.audioUrl)) {
        audio = new MB.AudioBufferSource({ codec: webm ? 'opus' : 'aac', bitrate: BITRATE });
        output.addAudioTrack(audio);
    }
    const total = plan.items.reduce((s, i) => s + i.seconds, 0);
    const check = () => { if (cancelled.has(id)) throw new DOMException('Stopped.', 'AbortError'); };
    let reported = 0;
    const report = t => {
        const now = performance.now();
        if (now - reported < 250) return;
        reported = now;
        net.invokeMethodAsync('Progress', Math.min(1, t / total));
    };

    try {
        await output.start();
        let time = 0, frame = 0, previous = null;
        for (const item of plan.items) {
            check();
            // Sound is padded to the section's length, so pictures and voices can't drift apart.
            if (audio) await audio.add(await sound(item.audioUrl, item.seconds));
            const end = time + item.seconds;
            if (video) {
                const picture = item.imageUrl ? await bitmap(item.imageUrl) : null;
                const clip = item.clips?.length ? await openClips(item.clips, picture) : null;
                try {
                    for (; frame / plan.fps < end - 1e-6; frame++) {
                        const at = frame / plan.fps - time;
                        await draw(ctx, plan, item, picture, clip, at);
                        if (previous && at < FADE) {
                            ctx.globalAlpha = 1 - at / FADE;
                            ctx.drawImage(previous, 0, 0);
                            ctx.globalAlpha = 1;
                        }
                        await video.add(frame / plan.fps, 1 / plan.fps);
                        if (frame % 15 === 0) { check(); report(time + at); await breathe(); }
                    }
                    previous?.close();
                    previous = await createImageBitmap(canvas);
                } finally {
                    picture?.close();
                    await clip?.close();
                }
            }
            time = end;
            report(time);
        }
        previous?.close();
        check();
        await output.finalize();
        return total;
    } catch (e) {
        try { await output.cancel(); } catch { /* already stopped */ }
        throw e;
    } finally { cancelled.delete(id); }
}

// Lets the page draw and handle clicks. Not setTimeout: browsers slow timers to one a second while the window is covered.
function breathe() {
    return new Promise(done => {
        const { port1, port2 } = new MessageChannel();
        port1.onmessage = () => { port1.close(); done(); };
        port2.postMessage(0);
    });
}

async function get(url) {
    const response = await fetch(url);
    if (!response.ok) throw new Error('A media file could not be read (' + response.status + ').');
    return response.blob();
}

async function bitmap(url) { return createImageBitmap(await get(url)); }

async function sound(url, seconds) {
    const length = Math.max(1, Math.round(seconds * RATE));
    const context = new OfflineAudioContext(1, length, RATE);
    if (!url) return context.createBuffer(1, length, RATE);
    const source = context.createBufferSource();
    source.buffer = await context.decodeAudioData(await (await get(url)).arrayBuffer());
    source.connect(context.destination);
    source.start();
    return context.startRendering();
}

// Shows each of a section's clips at its own time. A clip that is missing leaves its time to the still image, and a short one holds its last frame.
async function openClips(clips, picture) {
    let index = -1, open = null;
    const steady = picture ? await steadyViews(clips, picture) : null;
    return {
        // How much everything is enlarged, and the framing of what is shown now. null: shown as it is.
        view(t) { return steady && { scale: steady.scale, at: index < 0 || !clips[index].url ? null : steady.views[index](t - clips[index].start + (clips[index].from ?? 0)) }; },
        async at(t) {
            let i = clips.length - 1;
            while (i > 0 && t < clips[i].start - 1e-6) i--;
            if (i !== index) {
                await open?.close();
                open = null;
                index = i;
                if (clips[i].url) open = await openClip(clips[i].url);
            }
            return open ? (await open.at(t - clips[i].start + (clips[i].from ?? 0))).canvas : null;
        },
        async close() { await open?.close(); }
    };
}

// Video models let the camera creep closer, even when told not to. When every clip starts from the framing of the section's picture,
// enlarging the whole section a little hides that. null when the clips can't be measured or need too much: then nothing is changed (SM31).
async function steadyViews(clips, picture) {
    const small = grey(picture), views = [];
    let scale = 1;
    for (const c of clips) {
        if (!c.url) { views.push(null); continue; }
        const clip = await openClip(c.url), found = [], from = c.from ?? 0;
        if (!clip) return null;
        try {
            for (let t = from; ; t = Math.min(t + LOOK, from + c.seconds)) {
                const v = fitView(small, grey((await clip.at(t)).canvas));
                if (v) found.push({ t, ...v });
                if (t >= from + c.seconds - 1e-6) break;
            }
        } finally { await clip.close(); }
        if (found.length < Math.max(2, c.seconds / LOOK / 2)) return null;
        // Averaged over about a second, so that measuring doesn't make the picture tremble.
        const view = t => {
            let sum = 0; const v = { scale: 0, x: 0, y: 0 };
            for (const f of found) {
                const w = Math.exp(-(((f.t - t) / 0.7) ** 2)) + 1e-9;
                sum += w; v.scale += w * f.scale; v.x += w * f.x; v.y += w * f.y;
            }
            return { scale: v.scale / sum, x: v.x / sum, y: v.y / sum };
        };
        for (let t = from; t <= from + c.seconds; t += 0.1) {
            const v = view(t);
            scale = Math.max(scale, v.scale / (1 - 2 * Math.max(Math.abs(v.x), Math.abs(v.y))));
        }
        views.push(view);
    }
    return scale > 1.01 && scale <= MOST_ZOOM ? { scale, views } : null;
}

const VW = 320, VH = 180;
function grey(image) {
    const ctx = new OffscreenCanvas(VW, VH).getContext('2d', { willReadFrequently: true });
    ctx.imageSmoothingQuality = 'high';
    cover(ctx, image, VW, VH, 1);
    const d = ctx.getImageData(0, 0, VW, VH).data, out = new Float32Array(VW * VH);
    for (let i = 0; i < out.length; i++) out[i] = d[i * 4] * 0.3 + d[i * 4 + 1] * 0.59 + d[i * 4 + 2] * 0.11;
    return out;
}

// How the camera moved between two pictures of the same scene: a point p of the first is at middle + (p - middle) * scale + (x, y) in the
// second, with x and y as parts of the width and height. Small blocks are looked up in the second picture, and the change most of them
// agree on is the camera's; people who moved don't agree with it. null when too few do.
export function fitView(a, b) {
    const size = 14, reach = 30, half = size / 2, pairs = [];
    const at = (image, x, y) => {
        // Every second pixel is enough, and brightness is left out.
        const v = new Float32Array(half * half); let mean = 0, n = 0;
        for (let j = 0; j < size; j += 2) for (let i = 0; i < size; i += 2) mean += v[n++] = image[(y + j) * VW + x + i];
        mean /= n; let sum = 0;
        for (let i = 0; i < n; i++) { v[i] -= mean; sum += v[i] * v[i]; }
        return { v, norm: Math.sqrt(sum) };
    };
    const alike = (p, x, y) => {
        const q = at(b, x, y); let s = 0;
        for (let i = 0; i < p.v.length; i++) s += p.v[i] * q.v[i];
        return s / (p.norm * q.norm + 1e-6);
    };
    for (let y = 2; y + size < VH - 2; y += 11) for (let x = 2; x + size < VW - 2; x += 11) {
        // Only corners: along a plain edge a block fits everywhere.
        let xx = 0, yy = 0, xy = 0;
        for (let j = 0; j < size; j++) for (let i = 0; i < size; i++) {
            const p = (y + j) * VW + x + i, gx = a[p + 1] - a[p - 1], gy = a[p + VW] - a[p - VW];
            xx += gx * gx; yy += gy * gy; xy += gx * gy;
        }
        if ((xx + yy - Math.sqrt((xx - yy) ** 2 + 4 * xy * xy)) / 2 < 6000) continue;
        const p = at(a, x, y); let best = 0.7, bx = null, by = null;
        const x0 = Math.max(0, x - reach), x1 = Math.min(VW - size, x + reach), y0 = Math.max(0, y - reach), y1 = Math.min(VH - size, y + reach);
        for (let v = y0; v <= y1; v += 2) for (let u = x0; u <= x1; u += 2) { const s = alike(p, u, v); if (s > best) { best = s; bx = u; by = v; } }
        if (bx === null) continue;
        const cx = bx, cy = by;
        for (let v = Math.max(0, cy - 1); v <= Math.min(VH - size, cy + 1); v++) for (let u = Math.max(0, cx - 1); u <= Math.min(VW - size, cx + 1); u++) { const s = alike(p, u, v); if (s > best) { best = s; bx = u; by = v; } }
        pairs.push([x + half - VW / 2, y + half - VH / 2, bx + half - VW / 2, by + half - VH / 2]);
    }
    if (pairs.length < 16) return null;
    const near = (v, limit) => pairs.filter(p => Math.hypot(p[0] * v.s + v.x - p[2], p[1] * v.s + v.y - p[3]) < limit);
    let best = null, most = 0;
    for (let i = 0; i < pairs.length; i++) for (let j = i + 1; j < pairs.length; j++) {
        const p = pairs[i], q = pairs[j], d = Math.hypot(p[0] - q[0], p[1] - q[1]);
        if (d < 80) continue;
        const s = Math.hypot(p[2] - q[2], p[3] - q[3]) / d;
        if (s < 0.8 || s > 1.3) continue;
        const v = { s, x: (p[2] + q[2] - (p[0] + q[0]) * s) / 2, y: (p[3] + q[3] - (p[1] + q[1]) * s) / 2 };
        if (Math.hypot(p[0] * s + v.x - p[2], p[1] * s + v.y - p[3]) > 1.5) continue;
        const n = near(v, 1.5).length;
        if (n > most) { most = n; best = v; }
    }
    if (!best || most < Math.max(12, pairs.length * 0.3)) return null;
    for (let round = 0; round < 3; round++) {
        const kept = near(best, 1.5), n = kept.length, mean = k => kept.reduce((t, p) => t + p[k], 0) / n, m = [0, 1, 2, 3].map(mean);
        let up = 0, down = 0;
        for (const p of kept) { up += (p[0] - m[0]) * (p[2] - m[2]) + (p[1] - m[1]) * (p[3] - m[3]); down += (p[0] - m[0]) ** 2 + (p[1] - m[1]) ** 2; }
        const s = up / down;
        best = { s, x: m[2] - m[0] * s, y: m[3] - m[1] * s };
    }
    return { scale: best.s, x: best.x / VW, y: best.y / VH };
}

// Puts a frame back to the framing of the picture its clip started from. What the camera left out comes from that picture (SM31).
function reframe(ctx, frame, picture, view) {
    const { width: w, height: h } = ctx.canvas, layer = new OffscreenCanvas(w, h), l = layer.getContext('2d');
    const k = 1 / view.scale, x = (w - w * k) / 2 - view.x * w * k, y = (h - h * k) / 2 - view.y * h * k;
    l.drawImage(frame, x, y, w * k, h * k);
    // Only the sides that end inside the picture are blended.
    l.globalCompositeOperation = 'destination-in';
    const soft = 0.04;
    for (const [x0, y0, x1, y1, open] of [[x, 0, x + w * soft, 0, x > 0], [x + w * k, 0, x + w * k - w * soft, 0, x + w * k < w], [0, y, 0, y + h * soft, y > 0], [0, y + h * k, 0, y + h * k - h * soft, y + h * k < h]]) {
        if (!open) continue;
        const g = l.createLinearGradient(x0, y0, x1, y1);
        g.addColorStop(0, 'rgba(0,0,0,0)'); g.addColorStop(1, '#000');
        l.fillStyle = g; l.fillRect(0, 0, w, h);
    }
    cover(ctx, picture, w, h, 1);
    ctx.drawImage(layer, 0, 0);
}

// Cuts a piece out of a clip, without sound, as MP4 bytes.
export async function cut(url, from, seconds) {
    const output = new MB.Output({ format: new MB.Mp4OutputFormat(), target: new MB.BufferTarget() });
    const input = new MB.Input({ source: new MB.BlobSource(await get(url)), formats: MB.ALL_FORMATS });
    const conversion = await MB.Conversion.init({
        input, output, trim: { start: from, end: from + seconds }, audio: { discard: true }, video: { codec: 'avc', bitrate: 12e6, forceTranscode: true }
    });
    if (!conversion.isValid) return null;
    await conversion.execute();
    return new Uint8Array(output.target.buffer);
}

// The frame a clip is cut at, as JPEG bytes, so the next clip of a section can start where this one ends.
// start: the picture the clip was meant to start from. Providers give a picture back with slightly other colours, and in a chain
// of clips that adds up. The clip's beginning shows the same picture, so the two tell which change to take back (SM29). The camera is put back the same way (SM31).
export async function lastFrame(url, seconds, start) {
    const clip = await openClip(url);
    if (!clip) return null;
    try {
        const early = start?.length ? (await clip.at(Math.min(SETTLED, seconds))).canvas : null;
        const map = early ? await colourMap(early, start) : null;
        const f = await clip.at(seconds);
        if (!f.canvas) return null;
        const canvas = new OffscreenCanvas(f.canvas.width, f.canvas.height);
        const ctx = canvas.getContext('2d');
        ctx.drawImage(f.canvas, 0, 0);
        if (map) recolour(ctx, map);
        if (start?.length) await putBack(ctx, start);
        const blob = await canvas.convertToBlob({ type: 'image/jpeg', quality: 0.92 });
        return new Uint8Array(await blob.arrayBuffer());
    } finally { await clip.close(); }
}

async function putBack(ctx, start) {
    try {
        const picture = await createImageBitmap(new Blob([start]));
        try {
            const view = fitView(grey(picture), grey(ctx.canvas));
            if (!view || view.scale > 1.25 || Math.abs(view.scale - 1) + Math.abs(view.x) + Math.abs(view.y) < 0.006) return;
            const frame = new OffscreenCanvas(ctx.canvas.width, ctx.canvas.height);
            frame.getContext('2d').drawImage(ctx.canvas, 0, 0);
            reframe(ctx, frame, picture, view);
        } finally { picture.close(); }
    } catch { /* The next clip can do without. */ }
}

async function colourMap(early, start) {
    try {
        const picture = await createImageBitmap(new Blob([start]));
        try { return fitColours(pixels(early), pixels(picture)); }
        finally { picture.close(); }
    } catch { return null; } // The next clip can do without.
}

// Small, so that grain and tiny shifts average out.
function pixels(image) {
    const w = 160, h = 90, ctx = new OffscreenCanvas(w, h).getContext('2d', { willReadFrequently: true });
    ctx.imageSmoothingQuality = 'high';
    cover(ctx, image, w, h, 1);
    return ctx.getImageData(0, 0, w, h).data;
}

// The change (one row of [r, g, b, offset] for each channel) that turns the colours of one picture into those of another showing
// the same thing. What moved is left out. null when too little matches, or when the change is too big to be a provider's colours.
export function fitColours(from, to) {
    const count = from.length / 4, usable = [];
    for (let i = 0; i < count; i++) {
        let ok = true;
        // Cut off at black or white, a value no longer tells how far it was changed.
        for (let c = 0; c < 3; c++) for (const v of [from[i * 4 + c], to[i * 4 + c]]) if (v < 3 || v > 252) ok = false;
        if (ok) usable.push(i);
    }
    let map = [[1, 0, 0, 0], [0, 1, 0, 0], [0, 0, 1, 0]], kept = usable;
    const enough = count / 10;
    for (let round = 0; round < 6; round++) {
        if (kept.length < enough) return null;
        const next = solve(from, to, kept);
        if (!next) return null;
        map = next;
        const off = usable.map(i => Math.max(...map.map((m, c) => Math.abs(apply(m, from, i * 4) - to[i * 4 + c]))));
        const limit = Math.max(4, [...off].sort((a, b) => a - b)[Math.floor(off.length * 0.6)]);
        if (limit > 12) return null;
        kept = usable.filter((_, n) => off[n] <= limit);
    }
    let change = 0;
    for (const i of usable) for (let c = 0; c < 3; c++) change += Math.abs(apply(map[c], from, i * 4) - from[i * 4 + c]);
    return change / (usable.length * 3) > 25 ? null : map;
}

function apply(m, d, p) { return m[0] * d[p] + m[1] * d[p + 1] + m[2] * d[p + 2] + m[3]; }

// Least squares for the change itself, held slightly towards none: the channels of a grey picture are all the same.
function solve(from, to, kept) {
    const a = Array.from({ length: 4 }, () => new Array(7).fill(0));
    for (const i of kept) {
        const x = [from[i * 4], from[i * 4 + 1], from[i * 4 + 2], 1];
        for (let r = 0; r < 4; r++) {
            for (let c = 0; c < 4; c++) a[r][c] += x[r] * x[c];
            for (let c = 0; c < 3; c++) a[r][4 + c] += x[r] * (to[i * 4 + c] - x[c]);
        }
    }
    for (let r = 0; r < 4; r++) a[r][r] += kept.length * (r < 3 ? 1 : 1e-4);
    for (let p = 0; p < 4; p++) {
        let best = p;
        for (let r = p + 1; r < 4; r++) if (Math.abs(a[r][p]) > Math.abs(a[best][p])) best = r;
        [a[p], a[best]] = [a[best], a[p]];
        if (Math.abs(a[p][p]) < 1e-9) return null;
        for (let r = 0; r < 4; r++) {
            if (r === p) continue;
            const k = a[r][p] / a[p][p];
            for (let c = p; c < 7; c++) a[r][c] -= k * a[p][c];
        }
    }
    return [0, 1, 2].map(c => [0, 1, 2, 3].map(r => a[r][4 + c] / a[r][r] + (r === c ? 1 : 0)));
}

function recolour(ctx, map) {
    const image = ctx.getImageData(0, 0, ctx.canvas.width, ctx.canvas.height), d = image.data;
    for (let p = 0; p < d.length; p += 4) {
        const r = apply(map[0], d, p), g = apply(map[1], d, p), b = apply(map[2], d, p);
        d[p] = r; d[p + 1] = g; d[p + 2] = b; // The array rounds, and stops at 0 and 255.
    }
    ctx.putImageData(image, 0, 0);
}

// Steps through a clip's frames in order, and reads no further than asked. After the last one it keeps showing it.
async function openClip(url) {
    const input = new MB.Input({ source: new MB.BlobSource(await get(url)), formats: MB.ALL_FORMATS });
    const track = await input.getPrimaryVideoTrack();
    if (!track || !(await track.canDecode())) return null;
    const frames = new MB.CanvasSink(track, { poolSize: 2 }).canvases();
    let current = (await frames.next()).value, next = (await frames.next()).value;
    const first = current?.timestamp ?? 0;
    return {
        async at(t) {
            while (next && next.timestamp - first <= t) { current = next; next = (await frames.next()).value; }
            return { canvas: current?.canvas };
        },
        async close() { await frames.return?.(); }
    };
}

async function draw(ctx, plan, item, picture, clip, at) {
    const w = plan.width, h = plan.height, part = item.seconds > 0 ? at / item.seconds : 0;
    if (clip) {
        // No zoom on the still between clips: the next clip starts from this picture.
        const shown = await clip.at(at) ?? picture, view = clip.view(at);
        if (shown && view) return cover(ctx, shown, w, h, view.scale / (view.at?.scale ?? 1), view.at?.x, view.at?.y);
        if (shown) return cover(ctx, shown, w, h, 1);
    }
    if (picture) return cover(ctx, picture, w, h, 1 + ZOOM * (item.zoomIn ? part : 1 - part));
    ctx.fillStyle = '#1c1a27';
    ctx.fillRect(0, 0, w, h);
    if (!item.card) return;
    ctx.fillStyle = '#fffdf9';
    ctx.textAlign = 'center';
    ctx.textBaseline = 'middle';
    let size = Math.round(h / 12);
    const font = () => { ctx.font = `600 ${size}px Newsreader, Georgia, serif`; };
    for (font(); size > 24 && ctx.measureText(item.card).width > w * 0.85; size -= 4) font();
    ctx.fillText(item.card, w / 2, h / 2, w * 0.9);
}

// x and y: how far the middle of the scene is from the middle of the image, as parts of its width and height.
function cover(ctx, image, w, h, scale, x = 0, y = 0) {
    const k = Math.max(w / image.width, h / image.height) * scale;
    const iw = image.width * k, ih = image.height * k;
    ctx.drawImage(image, (w - iw) / 2 - x * iw, (h - ih) / 2 - y * ih, iw, ih);
}
