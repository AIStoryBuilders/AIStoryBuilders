# AI StoryBuilders 4.0 quick start video

A Remotion project that turns the user-guide screenshots into a narrated quick start
video. The narration is made with ElevenLabs text-to-speech.

| File | What it holds |
|---|---|
| `scenes.json` | Scene order, the narration text, the screenshot for each scene and where its slow zoom aims |
| `public/images/` | Copies of the screenshots from `Docs/images/user-guide/`. In `05-new-story-filled.png` an error message was painted out. |
| `public/audio/` | Narration clips, one per scene, from `npm run narrate` |
| `public/opener.mp4` | The 10-second opener clip. It is not in git: copy `AIInnovative Opener_1080p.mp4` from the project's video assets here before you render. |
| `public/logo-reveal.mp4` | The 7-second closing clip. It is not in git: copy `Minimal Logo Reveal_1080p.mp4` from the project's video assets here before you render. |
| `public/features/lighthouse.mp4` | The Lighthouse movie, made with the app, for the movie features video. It is not in git: put your copy here before you render that video. |
| `src/` | The compositions: `QuickStart` (with captions), `QuickStartNoCaptions` (for sites that add their own captions) and `QuickStartVertical` (1080x1920 with captions, for YouTube Shorts and Instagram Reels) |

## Make the video

```bash
npm install
```

Narration (only when `scenes.json` text changes). `ELEVENLABS_SETTINGS` points to an `appsettings.json` with an
`ElevenLabs` section (`BaseUrl`, `ApiKey`, `MichaelVoiceId` or `VoiceId`, `TtsModelId`, voice settings). Get the
key from the [ElevenLabs API keys page](https://elevenlabs.io/app/developers/api-keys). It is
read from that file and never printed.

```bash
node scripts/narrate.mjs --force
```

Render both versions, then make copies under 10 MB for upload forms:

```bash
npm run render
```

```bash
npm run render:nocaptions
```

```bash
npm run render:vertical
```

```bash
npm run web
```

The output goes to `out/`, which is not in git. Use `npm run studio` to preview and tweak scenes.

## Movie features video (32 seconds)

`src/MovieFeatures.tsx` makes a short video about the story media features: the 10-second opener, 15 seconds of features
that end on AIStoryBuilders.com, then the 7-second closing. `MovieFeatures` is 1920x1080 for YouTube and
`MovieFeaturesVertical` is 1080x1920 for Instagram Reels and YouTube Shorts.

```bash
npm run render:movie
```

```bash
npm run render:movie:vertical
```

Its files are in `public/features/`: screenshots from `Docs/images/`, a movie made with the app (`lighthouse.mp4`), music
made with ElevenLabs, and `valerie.wav`. The voice is the ElevenLabs voice Valerie (model `eleven_v4`), with
three pauses shortened (by 0.15 s, 0.25 s and 0.2 s) and played at 1.1 times its speed. If you record it again, update the
word times in `MovieFeatures.tsx`.

`lighthouse.mp4` is not in git (13 MB). It is a re-encoded copy, without sound, of `The Lighthouse - Selected sections.mp4`,
which the app exported. Make it before you render:

```bash
ffmpeg -i "The Lighthouse - Selected sections.mp4" -an -c:v libx264 -crf 16 -g 15 -pix_fmt yuv420p public/features/lighthouse.mp4
```
