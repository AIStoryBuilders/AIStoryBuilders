// Story media encoder (Docs/Contracts.md, SM §6.8). Runs in the web view on both hosts. Mediabunny is vendored unmodified.
import * as MB from './vendor/mediabunny.min.js';

// 96 kbit/s: Windows' AAC encoder accepts 96, 128, 160 and 192 only.
const FADE = 0.5, ZOOM = 0.08, RATE = 48000, CHUNK = 1 << 20, BITRATE = 96000;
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
                const clip = item.clipUrls?.length ? await openClips(item.clipUrls) : null;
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

// Plays a section's clips one after another, fading from each clip's last frame into the next. After the last one it keeps showing it.
async function openClips(urls) {
    const opened = [];
    for (const url of urls) { const c = await openClip(url); if (c) opened.push(c); }
    if (opened.length === 0) return null;
    let index = 0, start = 0, fadeFrom = null, fadeStart = 0;
    return {
        async at(t) {
            let f = await opened[index].at(t - start);
            while (f.ended && index < opened.length - 1 && t - start >= f.endTime + 1e-6) {
                fadeFrom?.close();
                fadeFrom = f.canvas ? await createImageBitmap(f.canvas) : null;
                fadeStart = t;
                start = t;
                index++;
                f = await opened[index].at(0);
            }
            const fade = fadeFrom && t - fadeStart < FADE ? { image: fadeFrom, alpha: 1 - (t - fadeStart) / FADE } : null;
            const last = index === opened.length - 1;
            return { canvas: f.canvas, ended: f.ended && last, endTime: start + f.endTime, fade };
        },
        async close() { fadeFrom?.close(); for (const c of opened) await c.close(); }
    };
}

// A clip's last frame as JPEG bytes, so the next clip of a section can start where this one ends.
export async function lastFrame(url) {
    const clip = await openClip(url);
    if (!clip) return null;
    try {
        const f = await clip.at(Number.MAX_SAFE_INTEGER);
        if (!f.canvas) return null;
        const canvas = new OffscreenCanvas(f.canvas.width, f.canvas.height);
        canvas.getContext('2d').drawImage(f.canvas, 0, 0);
        const blob = await canvas.convertToBlob({ type: 'image/jpeg', quality: 0.92 });
        return new Uint8Array(await blob.arrayBuffer());
    } finally { await clip.close(); }
}

// Steps through a clip's frames in order. After the last one it keeps showing it.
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
            return { canvas: current?.canvas, ended: !next, endTime: (current?.timestamp ?? 0) - first };
        },
        async close() { await frames.return?.(); }
    };
}

async function draw(ctx, plan, item, picture, clip, at) {
    const w = plan.width, h = plan.height, part = item.seconds > 0 ? at / item.seconds : 0;
    if (clip) {
        const f = await clip.at(at);
        if (f.canvas) {
            // Longer narration holds the last frame, with the same slow zoom as a still.
            const rest = f.ended ? Math.max(0, at - f.endTime) / Math.max(1, item.seconds) : 0;
            cover(ctx, f.canvas, w, h, 1 + ZOOM * rest);
            if (f.fade) {
                ctx.globalAlpha = f.fade.alpha;
                cover(ctx, f.fade.image, w, h, 1);
                ctx.globalAlpha = 1;
            }
            return;
        }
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

function cover(ctx, image, w, h, scale) {
    const k = Math.max(w / image.width, h / image.height) * scale;
    const iw = image.width * k, ih = image.height * k;
    ctx.drawImage(image, (w - iw) / 2, (h - ih) / 2, iw, ih);
}
