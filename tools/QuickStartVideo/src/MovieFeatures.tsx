import React from "react";
import {
  AbsoluteFill,
  Audio,
  Easing,
  Img,
  OffthreadVideo,
  Sequence,
  interpolate,
  spring,
  staticFile,
  useCurrentFrame,
  useVideoConfig,
} from "remotion";

/** 10 s opener + 15 s of features + 7 s closing, at 30 fps. */
export const OPENER = 300;
export const FEATURES = 450;
export const CLOSING = 210;
export const MOVIE_FEATURES_FRAMES = OPENER + FEATURES + CLOSING;

export type MovieFeaturesProps = { vertical?: boolean };

const FONT = '"Segoe UI", Inter, system-ui, sans-serif';
const ACCENT = "#a5b4fc";
const clamp = { extrapolateLeft: "clamp", extrapolateRight: "clamp" } as const;

/** Maps a time in the original voice take to a frame of the feature section. The take had
 *  three pauses shortened and was then sped up by 1.1 (see README). */
const VOICE_START = 3;
const at = (t: number) =>
  VOICE_START + ((t - (t > 2.2 ? 0.15 : 0) - (t > 10.2 ? 0.25 : 0) - (t > 13.6 ? 0.2 : 0)) / 1.1) * 30;

const Background: React.FC = () => (
  <AbsoluteFill
    style={{
      background:
        "radial-gradient(1200px 900px at 20% 10%, #3730a3 0%, transparent 60%), radial-gradient(1000px 800px at 90% 100%, #5b21b6 0%, transparent 55%), #12102e",
    }}
  />
);

type Word = [text: string, time: number, accent?: boolean];

/** Headline whose words appear as Valerie says them. `from` is the scene's first frame. */
const Headline: React.FC<{ words: Word[]; from: number; size: number }> = ({ words, from, size }) => {
  const frame = useCurrentFrame() + from;
  return (
    <div
      style={{
        fontFamily: FONT,
        fontWeight: 800,
        fontSize: size,
        lineHeight: 1.12,
        letterSpacing: -1,
        textAlign: "center",
        textWrap: "balance",
        textShadow: "0 4px 24px rgba(0,0,0,0.65)",
      }}
    >
      {words.map(([text, time, accent], i) => {
        const p = interpolate(frame, [at(time) - 3, at(time) + 3], [0, 1], clamp);
        return (
          <span
            key={i}
            style={{
              display: "inline-block",
              marginRight: "0.26em",
              color: accent ? ACCENT : "white",
              opacity: p,
              transform: `translateY(${(1 - p) * 18}px)`,
            }}
          >
            {text}
          </span>
        );
      })}
    </div>
  );
};

/** Part of an image, in the image's own pixels, scaled to fit the box and centred in it. */
const Crop: React.FC<{
  src: string;
  imgW: number;
  crop: [x: number, y: number, w: number, h: number];
  box: { left: number; top: number; width: number; height: number };
  children?: React.ReactNode;
}> = ({ src, imgW, crop: [x, y, w, h], box, children }) => {
  const frame = useCurrentFrame();
  const { fps } = useVideoConfig();
  const enter = spring({ frame, fps, config: { damping: 200 }, durationInFrames: 14 });
  const s = Math.min(box.width / w, box.height / h);
  return (
    <div
      style={{
        position: "absolute",
        left: box.left + (box.width - w * s) / 2,
        top: box.top + (box.height - h * s) / 2,
        width: w * s,
        height: h * s,
        borderRadius: 28,
        overflow: "hidden",
        background: "#ecebf2",
        boxShadow: "0 30px 80px rgba(0,0,0,0.55)",
        transform: `translateY(${(1 - enter) * 60}px) scale(${1 + frame * 0.0006})`,
      }}
    >
      <Img
        src={staticFile(`features/${src}`)}
        style={{ position: "absolute", left: -x * s, top: -y * s, width: imgW * s, maxWidth: "none" }}
      />
      {/* Overlays use the crop's own pixels. */}
      <div style={{ position: "absolute", left: 0, top: 0, width: w, height: h, transform: `scale(${s})`, transformOrigin: "0 0" }}>
        {children}
      </div>
    </div>
  );
};

/** The Lighthouse movie, made with the app. */
const Movie: React.FC<{ startFrom: number; vertical: boolean }> = ({ startFrom, vertical }) => {
  const frame = useCurrentFrame();
  return (
    <AbsoluteFill style={{ background: "black" }}>
      <OffthreadVideo
        muted
        src={staticFile("features/lighthouse.mp4")}
        startFrom={startFrom}
        style={{
          width: "100%",
          height: "100%",
          objectFit: "cover",
          objectPosition: vertical ? "44% 50%" : "50% 50%",
          transform: `scale(${1.02 + frame * 0.0008})`,
        }}
      />
      <AbsoluteFill
        style={{
          background: vertical
            ? "linear-gradient(180deg, rgba(8,6,32,0.75) 0%, rgba(8,6,32,0.45) 28%, transparent 45%)"
            : "linear-gradient(0deg, rgba(8,6,32,0.85) 0%, rgba(8,6,32,0.4) 25%, transparent 42%)",
        }}
      />
    </AbsoluteFill>
  );
};

/** Moving bars that stand for the narrator's voice. */
const Waveform: React.FC<{ width: number; height: number }> = ({ width, height }) => {
  const frame = useCurrentFrame();
  const bars = 41;
  return (
    <div style={{ display: "flex", alignItems: "center", justifyContent: "space-between", width, height }}>
      {Array.from({ length: bars }, (_, i) => {
        const wave = Math.abs(Math.sin(i * 0.9 + frame * 0.28) * Math.cos(i * 0.37 - frame * 0.17));
        const envelope = Math.sin((Math.PI * (i + 1)) / (bars + 1));
        return (
          <div
            key={i}
            style={{
              width: (width / bars) * 0.55,
              height: Math.max(8, height * envelope * (0.15 + 0.85 * wave)),
              borderRadius: 99,
              background: "linear-gradient(180deg, #67e8f9, #818cf8)",
            }}
          />
        );
      })}
    </div>
  );
};

const Domain: React.FC<{ vertical: boolean; from: number }> = ({ vertical, from }) => {
  const frame = useCurrentFrame();
  const { fps, durationInFrames } = useVideoConfig();
  const logo = spring({ frame, fps, config: { damping: 14 }, durationInFrames: 24 });
  const name = spring({ frame: frame - (at(14.72) - from), fps, config: { damping: 15 }, durationInFrames: 22 });
  // The closing clip starts on near-white, so fade to it.
  const white = interpolate(frame, [durationInFrames - 8, durationInFrames], [0, 1], clamp);
  return (
    <AbsoluteFill>
      <Background />
      <AbsoluteFill style={{ alignItems: "center", justifyContent: "center", gap: 36 }}>
        <Img
          src={staticFile("images/logo.png")}
          style={{ width: 330, height: 330, objectFit: "contain", opacity: logo, transform: `scale(${0.6 + 0.4 * logo})` }}
        />
        <Headline from={from} size={72} words={[["Start", 13.92], ["today", 14.4], ["at", 14.72]]} />
        <div
          style={{
            fontFamily: FONT,
            fontWeight: 800,
            fontSize: vertical ? 88 : 140,
            letterSpacing: -2,
            color: "#12102e",
            background: "white",
            borderRadius: 999,
            padding: vertical ? "20px 50px 28px" : "20px 80px 34px",
            boxShadow: "0 0 90px rgba(129,140,248,0.75)",
            opacity: Math.min(1, name * 1.5),
            transform: `scale(${0.7 + 0.3 * name})`,
          }}
        >
          AIStoryBuilders.com
        </div>
      </AbsoluteFill>
      <AbsoluteFill style={{ background: "#f7f6fb", opacity: white }} />
    </AbsoluteFill>
  );
};

const Features: React.FC<{ vertical: boolean }> = ({ vertical }) => {
  const size = vertical ? 96 : 84;
  const text = vertical
    ? { left: 60, right: 60, top: 270, height: 330 }
    : { left: 60, right: 60, top: 880, height: 160 };
  const box = vertical
    ? { left: 50, top: 640, width: 980, height: 800 }
    : { left: 160, top: 50, width: 1600, height: 800 };
  const framed = (words: Word[], from: number, body: React.ReactNode, plain = true) => (
    <AbsoluteFill>
      {plain ? <Background /> : null}
      {body}
      <div style={{ position: "absolute", ...text, display: "flex", alignItems: "center", justifyContent: "center" }}>
        <Headline words={words} from={from} size={size} />
      </div>
    </AbsoluteFill>
  );
  // Scenes start just before the words that describe them.
  const starts = [0, at(2.42), at(5.0), at(7.05), at(8.38), at(10.36), at(11.82), at(13.88), FEATURES].map(Math.round);
  const wave = vertical ? { left: 140, top: 1290, width: 800, height: 170 } : { left: 460, top: 660, width: 1000, height: 170 };
  const scenes: React.ReactNode[] = [
    framed([["Turn", 0], ["your", 0.32], ["story", 0.48], ["into", 0.96], ["a", 1.36], ["movie", 1.52, true]], starts[0],
      <Movie startFrom={0} vertical={vertical} />, false),
    framed([["AI", 2.48], ["draws", 3.6], ["your", 4], ["storyboard", 4.16, true]], starts[1],
      <Crop src="03-storyboard.png" imgW={1920} box={box} crop={vertical ? [1285, 128, 422, 386] : [545, 128, 1175, 690]} />),
    framed([["Every", 5.44], ["character", 5.76], ["consistent", 6.16, true]], starts[2],
      <Crop src="04-character-sheet.png" imgW={1920} box={box} crop={[504, 238, 912, 605]} />),
    framed([["A", 7.44], ["voice", 7.6, true], ["for", 7.7], ["each", 7.8], ["one", 7.84]], starts[3],
      <Crop src="02-create-movie.png" imgW={1920} box={box} crop={[1097, 237, 528, 318]} />),
    framed([["Brought", 8.4], ["to", 9.36], ["life", 9.52, true]], starts[4],
      <Movie startFrom={150} vertical={vertical} />, false),
    framed([["Make", 10.4], ["audiobooks", 10.64, true], ["too", 11.4]], starts[5],
      <>
        <Crop src="02-create-movie.png" imgW={1920} box={{ ...box, height: vertical ? 600 : 570 }} crop={[290, 247, 774, 372]}>
          <div style={{ position: "absolute", left: 124, top: 122, width: 138, height: 42, borderRadius: 10, border: "4px solid #06b6d4", boxShadow: "0 0 18px #06b6d4" }} />
        </Crop>
        <div style={{ position: "absolute", left: wave.left, top: wave.top }}>
          <Waveform width={wave.width} height={wave.height} />
        </div>
      </>),
    framed([["Let", 12.16], ["your", 12.32], ["AI", 12.52, true], ["agent", 12.8, true], ["help", 13.2]], starts[6],
      <Crop src="65-settings-mcp-server-windows.png" imgW={622} box={box} crop={[10, 4, 604, 336]} />),
    <Domain vertical={vertical} from={starts[7]} />,
  ];
  return (
    <AbsoluteFill style={{ background: "#12102e" }}>
      {scenes.map((body, i) => (
        <Sequence key={i} from={starts[i]} durationInFrames={starts[i + 1] - starts[i]}>
          {body}
        </Sequence>
      ))}
      <Audio src={staticFile("features/music.mp3")} volume={(f) => interpolate(f, [0, 10, FEATURES - 20, FEATURES], [0, 0.14, 0.14, 0], { ...clamp, easing: Easing.linear })} />
      <Sequence from={VOICE_START}>
        <Audio src={staticFile("features/valerie.wav")} />
      </Sequence>
    </AbsoluteFill>
  );
};

/** The opener or closing. The vertical layout shows it 1.5 times as wide as the frame, so its logo and
 *  web address stay whole, over its own plain top-left corner, enlarged to fill the rest. */
const BrandClip: React.FC<{ src: string; vertical: boolean; volume: number }> = ({ src, vertical, volume }) => {
  const fill: React.CSSProperties = { width: "100%", height: "100%", objectFit: "cover" };
  if (!vertical) return <AbsoluteFill><OffthreadVideo volume={volume} src={staticFile(src)} style={fill} /></AbsoluteFill>;
  const mask = "linear-gradient(180deg, transparent 0%, black 14%, black 86%, transparent 100%)";
  return (
    <AbsoluteFill style={{ background: "black", overflow: "hidden" }}>
      <AbsoluteFill style={{ transform: "scale(12)", transformOrigin: "0 0" }}>
        <OffthreadVideo muted src={staticFile(src)} style={fill} />
      </AbsoluteFill>
      <div style={{ position: "absolute", left: -270, top: 504, width: 1620, height: 911, WebkitMaskImage: mask, maskImage: mask }}>
        <OffthreadVideo volume={volume} src={staticFile(src)} style={fill} />
      </div>
    </AbsoluteFill>
  );
};

export const MovieFeatures: React.FC<MovieFeaturesProps> = ({ vertical = false }) => (
  <AbsoluteFill style={{ background: "black" }}>
    <Sequence durationInFrames={OPENER}>
      <BrandClip src="opener.mp4" volume={0.8} vertical={vertical} />
    </Sequence>
    <Sequence from={OPENER} durationInFrames={FEATURES}>
      <Features vertical={vertical} />
    </Sequence>
    <Sequence from={OPENER + FEATURES} durationInFrames={CLOSING}>
      <BrandClip src="logo-reveal.mp4" volume={1.5} vertical={vertical} />
    </Sequence>
  </AbsoluteFill>
);
