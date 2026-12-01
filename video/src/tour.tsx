import type {ReactNode} from 'react';
import {AbsoluteFill, Img, interpolate, Sequence, spring, staticFile, useCurrentFrame, useVideoConfig} from 'remotion';
import {ACCENT, fontFamily, Key, useAccent, Words} from './parts';
import shots from './shots.json';
import {b} from './timing';

/** A rectangle in the screenshot's own pixels. */
type Rect = {x: number; y: number; w: number; h: number};

// The whole window, 1440 × 960, placed large on the left; the explanation goes in the column on the right.
const SHOT = 'overview' as const;
const [SHOT_W, SHOT_H] = shots[SHOT];
const BOX = {left: 60, top: 64, width: 1250};
const SCALE = BOX.width / SHOT_W;
const BOX_H = SHOT_H * SCALE;

const toStage = (r: Rect) => ({left: r.x * SCALE, top: r.y * SCALE, width: r.w * SCALE, height: r.h * SCALE});

/** Frames from the start of a scene to its beat `n`. */
const beat = (n: number) => b(n) - b(0);

const ease = (frame: number, fps: number, delay = 0) => spring({frame: frame - delay, fps, config: {damping: 200}, durationInFrames: 14});

/** The whole app window, still and uncropped, in the left part of the stage. */
const Window = ({children}: {children?: ReactNode}) => {
	const frame = useCurrentFrame();
	const {fps} = useVideoConfig();
	const pop = spring({frame, fps, config: {damping: 16, stiffness: 170}});
	return (
		<div
			style={{
				position: 'absolute',
				left: BOX.left,
				top: BOX.top,
				width: BOX.width,
				height: BOX_H,
				borderRadius: 12,
				overflow: 'hidden',
				background: '#fff',
				boxShadow: '0 40px 110px rgba(0,0,0,0.65), 0 0 0 1px rgba(255,255,255,0.14)',
				transform: `translateY(${(1 - pop) * 60}px) scale(${0.96 + pop * 0.04})`,
				opacity: Math.min(1, pop * 1.4),
			}}
		>
			<Img src={staticFile(`app/${SHOT}.jpg`)} style={{position: 'absolute', width: BOX.width, height: BOX_H}} />
			{children}
		</div>
	);
};

/** Darkens the window except one rectangle, which gets a glowing frame. The rectangle glides from one part to the next. */
const Spotlight = ({from, to, at, color}: {from?: Rect; to: Rect; at: number; color: string}) => {
	const frame = useCurrentFrame();
	const {fps} = useVideoConfig();
	const k = from ? ease(frame, fps, at) : 1;
	const a = toStage(from ?? to);
	const z = toStage(to);
	const mix = (p: number, q: number) => p + (q - p) * k;
	const pad = 6;
	return (
		<div
			style={{
				position: 'absolute',
				left: mix(a.left, z.left) - pad,
				top: mix(a.top, z.top) - pad,
				width: mix(a.width, z.width) + pad * 2,
				height: mix(a.height, z.height) + pad * 2,
				borderRadius: 10,
				border: `4px solid ${color}`,
				boxShadow: `0 0 0 4000px rgba(6, 8, 18, 0.58), 0 0 34px ${color}`,
			}}
		/>
	);
};

/** A numbered gold dot, like the callouts in the user guide. */
const Badge = ({n, x, y, size = 46, delay = 0}: {n: number; x: number; y: number; size?: number; delay?: number}) => {
	const frame = useCurrentFrame();
	const {fps} = useVideoConfig();
	const s = spring({frame: frame - delay, fps, config: {damping: 11, stiffness: 160}});
	return (
		<div
			style={{
				position: 'absolute',
				left: x * SCALE - size / 2,
				top: y * SCALE - size / 2,
				width: size,
				height: size,
				borderRadius: '50%',
				background: '#F2B21B',
				border: `${size * 0.09}px solid #1E2A78`,
				boxSizing: 'border-box',
				display: 'flex',
				alignItems: 'center',
				justifyContent: 'center',
				fontFamily,
				fontWeight: 800,
				fontSize: size * 0.5,
				color: '#1E2A78',
				transform: `scale(${s})`,
				boxShadow: '0 4px 12px rgba(0,0,0,0.45)',
			}}
		>
			{n}
		</div>
	);
};

/** The explanation column to the right of the window. */
const Side = ({kicker, title, children, number}: {kicker?: string; title: string; children?: ReactNode; number?: number}) => {
	const accent = useAccent();
	return (
		<div style={{position: 'absolute', left: 1360, top: 0, bottom: 110, width: 510, display: 'flex', flexDirection: 'column', justifyContent: 'center', fontFamily}}>
			{kicker ? (
				<div style={{fontSize: 26, fontWeight: 800, letterSpacing: 5, color: '#fff', marginBottom: 16, textTransform: 'uppercase', textShadow: `0 0 26px ${accent}`}}>
					<Words text={kicker} />
				</div>
			) : null}
			{number ? (
				<div
					style={{
						width: 84,
						height: 84,
						borderRadius: '50%',
						background: '#F2B21B',
						border: '7px solid #1E2A78',
						boxSizing: 'border-box',
						display: 'flex',
						alignItems: 'center',
						justifyContent: 'center',
						fontSize: 44,
						fontWeight: 800,
						color: '#1E2A78',
						marginBottom: 20,
					}}
				>
					{number}
				</div>
			) : null}
			<div style={{fontSize: 60, fontWeight: 800, lineHeight: 1.04, color: '#fff', letterSpacing: -1.2}}>
				<Words text={title} delay={2} />
			</div>
			{children ? <div style={{fontSize: 31, fontWeight: 400, lineHeight: 1.32, color: '#d8dae6', marginTop: 22}}>{children}</div> : null}
		</div>
	);
};

// ---------------------------------------------------------------- the whole window, part by part

type Part = {title: string; text: string; rect: Rect; dot: [number, number]};

export const PARTS: Part[] = [
	{title: 'Menu bar', text: 'Every command is here, with its key next to it.', rect: {x: 0, y: 31, w: 300, h: 22}, dot: [318, 42]},
	{title: 'Tabs', text: 'Several folders on each side. Ctrl+T opens a new tab, and the tabs are there again next time.', rect: {x: 2, y: 55, w: 170, h: 25}, dot: [190, 67]},
	{title: 'Drive list', text: 'Disks, USB sticks and network drives, with the free space next to them.', rect: {x: 2, y: 80, w: 715, h: 24}, dot: [380, 92]},
	{title: 'Path bar', text: 'The folder this panel shows. Blue means it is the panel you are working in.', rect: {x: 2, y: 105, w: 715, h: 25}, dot: [680, 118]},
	{title: 'File list', text: 'Folders first, then files. Marked files turn red, and the light blue row is the cursor.', rect: {x: 2, y: 132, w: 715, h: 732}, dot: [560, 700]},
	{title: 'Status line', text: 'How much is marked, out of how much is in the folder.', rect: {x: 2, y: 867, w: 715, h: 21}, dot: [600, 878]},
	{title: 'Command line', text: 'Commands for Windows, run in the folder you are in.', rect: {x: 0, y: 892, w: 1440, h: 24}, dot: [700, 904]},
	{title: 'Your eight buttons', text: 'Numbered 1 to 8. Click them, press their keys, or Alt and the number – and choose which commands they hold.', rect: {x: 0, y: 916, w: 1440, h: 44}, dot: [1210, 938]},
	{title: 'About and updates', text: 'The ⓘ shows the version and checks for updates.', rect: {x: 1402, y: 30, w: 34, h: 24}, dot: [1380, 42]},
];

/** Beats per part of the window, after the opening beats. */
export const TOUR_INTRO = 6;
export const TOUR_STEP = 6;

/** `intro` and `step` are in frames; the music video uses its beats. */
export const Tour = ({intro = beat(TOUR_INTRO), step = beat(TOUR_STEP)}: {intro?: number; step?: number}) => {
	return (
		<>
			<Window>
				{PARTS.map((p, i) => (
					<Sequence key={p.title} from={intro + i * step} durationInFrames={i === PARTS.length - 1 ? undefined : step} layout="none">
						<Spotlight from={i > 0 ? PARTS[i - 1].rect : undefined} to={p.rect} at={0} color={ACCENT.amber} />
					</Sequence>
				))}
				{PARTS.map((p, i) => (
					<Badge key={p.title} n={i + 1} x={p.dot[0]} y={p.dot[1]} delay={intro + i * step} />
				))}
			</Window>
			<Sequence durationInFrames={intro} layout="none">
				<Side kicker="The whole window" title="Everything on one screen">
					<Words text="Two panels, and around them nine parts. Here they are, one at a time." delay={12} step={1} />
				</Side>
			</Sequence>
			{PARTS.map((p, i) => (
				<Sequence key={p.title} from={intro + i * step} durationInFrames={step} layout="none">
					<Side number={i + 1} title={p.title}>
						<Words text={p.text} delay={6} step={1} />
					</Side>
				</Sequence>
			))}
		</>
	);
};

// ---------------------------------------------------------------- source and target

const LEFT: Rect = {x: 2, y: 55, w: 716, h: 834};
const RIGHT: Rect = {x: 722, y: 55, w: 716, h: 834};

const Label = ({rect, text, color, delay}: {rect: Rect; text: string; color: string; delay: number}) => {
	const frame = useCurrentFrame();
	const {fps} = useVideoConfig();
	const s = spring({frame: frame - delay, fps, config: {damping: 14, stiffness: 150}});
	const r = toStage(rect);
	return (
		<div
			style={{
				position: 'absolute',
				left: r.left + r.width / 2,
				top: r.top + r.height * 0.72,
				transform: `translate(-50%, -50%) scale(${s})`,
				padding: '14px 34px',
				borderRadius: 999,
				background: color,
				color: '#fff',
				fontFamily,
				fontWeight: 800,
				fontSize: 40,
				letterSpacing: 4,
				boxShadow: '0 10px 30px rgba(0,0,0,0.4)',
			}}
		>
			{text}
		</div>
	);
};

/** An arrow from the source panel to the target panel that draws itself. */
const Arrow = ({delay}: {delay: number}) => {
	const frame = useCurrentFrame();
	const {fps} = useVideoConfig();
	const k = spring({frame: frame - delay, fps, config: {damping: 200}, durationInFrames: 20});
	const x1 = toStage(LEFT).left + toStage(LEFT).width * 0.62;
	const x2 = toStage(RIGHT).left + toStage(RIGHT).width * 0.38;
	const y = toStage(LEFT).top + toStage(LEFT).height * 0.5;
	const len = x2 - x1;
	return (
		<svg style={{position: 'absolute', left: 0, top: 0, width: BOX.width, height: BOX_H, overflow: 'visible'}}>
			<defs>
				<marker id="head" markerWidth="5" markerHeight="5" refX="2.5" refY="2.5" orient="auto">
					<path d="M0,0 L5,2.5 L0,5 z" fill="#F2B21B" />
				</marker>
			</defs>
			<path
				d={`M${x1},${y} C${x1 + len * 0.3},${y - 120} ${x2 - len * 0.3},${y - 120} ${x2},${y}`}
				stroke="#F2B21B"
				strokeWidth={14}
				fill="none"
				strokeLinecap="round"
				pathLength={1}
				strokeDasharray={1}
				strokeDashoffset={1 - k}
				markerEnd={k > 0.95 ? 'url(#head)' : undefined}
				style={{filter: 'drop-shadow(0 6px 14px rgba(0,0,0,0.5))'}}
			/>
		</svg>
	);
};

/** `second` and `third` are the frames where the target and then the arrow come in. */
export const SourceTarget = ({second = beat(10), third = beat(20)}: {second?: number; third?: number}) => {
	const frame = useCurrentFrame();
	const {fps} = useVideoConfig();
	const both = frame >= third;
	return (
		<>
			<Window>
				{both ? (
					<div style={{position: 'absolute', inset: 0, background: 'rgba(6,8,18,0.25)'}} />
				) : (
					<Spotlight from={frame >= second ? LEFT : undefined} to={frame >= second ? RIGHT : LEFT} at={second} color={frame >= second ? ACCENT.green : ACCENT.blue} />
				)}
				<Label rect={LEFT} text="SOURCE" color={ACCENT.blue} delay={8} />
				<Label rect={RIGHT} text="TARGET" color={ACCENT.green} delay={second + 6} />
				{both ? <Arrow delay={third + 4} /> : null}
			</Window>
			<Sequence durationInFrames={second} layout="none">
				<Side kicker="The idea" title="The source is where you are">
					<Words text="The panel with the blue bar. Mark the files you want – they turn red." delay={12} step={1} />
				</Side>
			</Sequence>
			<Sequence from={second} durationInFrames={third - second} layout="none">
				<Side kicker="The idea" title="The target is the other side">
					<Words text="Open the folder the files should go to. No dragging, no guessing." delay={8} step={1} />
				</Side>
			</Sequence>
			<Sequence from={third} layout="none">
				<Side kicker="The idea" title="One key moves them across">
					<div style={{display: 'flex', gap: 22, alignItems: 'center', marginBottom: 24, opacity: ease(frame - third, fps, 6)}}>
						<Key size={40}>F5</Key>
						<span style={{color: '#fff', fontSize: 34, fontWeight: 600}}>copy</span>
						<Key size={40}>F6</Key>
						<span style={{color: '#fff', fontSize: 34, fontWeight: 600}}>move</span>
					</div>
					<Words text="Tab swaps the sides, so the target becomes the source." delay={14} step={1} />
				</Side>
			</Sequence>
		</>
	);
};

// ---------------------------------------------------------------- careful with your files

const SAFE: [string, string][] = [
	['🗑️', 'Delete goes to the Recycle Bin'],
	['👀', 'Synchronize shows every change before it happens'],
	['📑', 'A copy into the same folder becomes “name - copy 01”'],
	['🔒', 'Zip files open read-only'],
	['📄', 'Markdown is shown, never run'],
	['✅', 'Updates install only when you say yes'],
];

const SafeRow = ({icon, text, delay}: {icon: string; text: string; delay: number}) => {
	const frame = useCurrentFrame();
	const {fps} = useVideoConfig();
	const accent = useAccent();
	const s = spring({frame: frame - delay, fps, config: {damping: 15, stiffness: 150}});
	return (
		<div style={{display: 'flex', alignItems: 'center', gap: 30, opacity: Math.min(1, s * 1.4), transform: `translateX(${(1 - s) * -40}px)`, height: 96}}>
			<div
				style={{
					width: 74,
					height: 74,
					borderRadius: 20,
					background: 'rgba(255,255,255,0.1)',
					border: `2px solid ${accent}`,
					display: 'flex',
					alignItems: 'center',
					justifyContent: 'center',
					fontSize: 38,
					color: '#fff',
				}}
			>
				{icon}
			</div>
			<div style={{fontFamily, color: '#fff', fontSize: 44, fontWeight: 600}}>{text}</div>
		</div>
	);
};

/** `start` and `gap` (frames) place the rows. */
export const Careful = ({start = beat(3), gap = beat(2.6)}: {start?: number; gap?: number}) => (
	<AbsoluteFill style={{justifyContent: 'center', paddingLeft: 200, paddingBottom: 110, fontFamily}}>
		<div style={{fontSize: 30, fontWeight: 800, letterSpacing: 6, textTransform: 'uppercase', color: '#d8dae6', marginBottom: 14}}>
			<Words text="Built to be careful" step={3} />
		</div>
		<div style={{fontSize: 96, fontWeight: 800, color: '#fff', letterSpacing: -2, marginBottom: 36}}>
			<Words text="Your files are safe here" delay={4} step={3} />
		</div>
		{SAFE.map(([icon, text], i) => (
			<SafeRow key={text} icon={icon} text={text} delay={start + i * gap} />
		))}
	</AbsoluteFill>
);

// ---------------------------------------------------------------- the user guide

const Page = ({name, x, y, rotate, delay, width = 440}: {name: 'booklet-cover' | 'booklet-overview' | 'booklet-f12'; x: number; y: number; rotate: number; delay: number; width?: number}) => {
	const frame = useCurrentFrame();
	const {fps} = useVideoConfig();
	const [w, h] = shots[name];
	const s = spring({frame: frame - delay, fps, config: {damping: 15, stiffness: 120}});
	const drift = interpolate(frame, [0, 600], [0, -18]);
	return (
		<Img
			src={staticFile(`app/${name}.jpg`)}
			style={{
				position: 'absolute',
				left: x,
				top: y + drift,
				width,
				height: (width * h) / w,
				borderRadius: 6,
				boxShadow: '0 40px 90px rgba(0,0,0,0.6)',
				transform: `translateY(${(1 - s) * 120}px) rotate(${rotate * s}deg)`,
				opacity: Math.min(1, s * 1.5),
			}}
		/>
	);
};

export const Guide = ({children, gap = beat(2)}: {children?: ReactNode; gap?: number}) => (
	<>
		{children}
		<Page name="booklet-overview" x={1300} y={150} rotate={7} delay={gap * 2} />
		<Page name="booklet-f12" x={1080} y={180} rotate={-3} delay={gap} />
		<Page name="booklet-cover" x={820} y={130} rotate={-9} delay={0} width={470} />
	</>
);
