import {loadFont} from '@remotion/google-fonts/BricolageGrotesque';
import {useAudioData, visualizeAudio} from '@remotion/media-utils';
import {createContext, type CSSProperties, type ReactNode, useContext} from 'react';
import {AbsoluteFill, Img, Internals, interpolate, interpolateColors, random, spring, staticFile, useCurrentFrame, useVideoConfig} from 'remotion';
import shots from './shots.json';
import {b, beatPulse} from './timing';

export const {fontFamily} = loadFont('normal', {weights: ['400', '600', '800'], subsets: ['latin']});

/** The app's own colours: the blue of the active path bar, the amber of a zip's path bar, the red of marked files. */
export const ACCENT = {
	blue: '#3560e8',
	amber: '#e0a020',
	sky: '#2fa7c9',
	red: '#e5484d',
	green: '#3fae6a',
	violet: '#8b5cf6',
	orange: '#e0703a',
};

// When the background colour changes, in beats.
const COLOR_TRACK: [number, string][] = [
	[0, ACCENT.blue],
	[16, ACCENT.amber],
	[24, ACCENT.blue],
	[88, ACCENT.amber],
	[120, ACCENT.blue],
	[148, ACCENT.red],
	[180, ACCENT.sky],
	[212, ACCENT.green],
	[236, ACCENT.violet],
	[264, ACCENT.amber],
	[296, ACCENT.sky],
	[328, ACCENT.orange],
	[360, ACCENT.green],
	[392, ACCENT.violet],
	[436, ACCENT.blue],
	[468, ACCENT.sky],
	[496, ACCENT.green],
	[520, ACCENT.red],
	[552, ACCENT.blue],
	[584, ACCENT.amber],
	[616, ACCENT.violet],
	[640, ACCENT.blue],
];

// The Short has the same story with fewer scenes.
const PHONE_COLOR_TRACK: [number, string][] = [
	[0, ACCENT.blue],
	[8, ACCENT.amber],
	[14, ACCENT.red],
	[28, ACCENT.sky],
	[40, ACCENT.amber],
	[54, ACCENT.sky],
	[68, ACCENT.orange],
	[82, ACCENT.green],
	[96, ACCENT.blue],
];

/** True in the portrait composition. */
export const useIsPhone = () => {
	const {width, height} = useVideoConfig();
	return height > width;
};

/**
 * A video without music gives its own colour track, in frames, and the background then doesn't pulse on a beat.
 * Without it, the colour track of the music video is used, in beats of the song.
 */
export const SilentTrack = createContext<[number, string][] | null>(null);

export const useAccent = () => {
	// The colour track is for the whole video, so it needs the frame of the whole video, not of the current scene.
	const sequence = useContext(Internals.SequenceContext);
	const frame = useCurrentFrame() + (sequence ? sequence.cumulatedFrom + sequence.relativeFrom : 0);
	const silent = useContext(SilentTrack);
	const phone = useIsPhone();
	const track: [number, string][] = silent ?? (phone ? PHONE_COLOR_TRACK : COLOR_TRACK).map(([beat, color]) => [b(beat), color]);
	return interpolateColors(
		frame,
		track.flatMap(([at], i) => (i === 0 ? [at] : [at - 8, at])),
		track.flatMap(([, color], i) => (i === 0 ? [color] : [track[i - 1][1], color])),
	);
};

/** The dark stage: two slow glows in the current accent colour that swell on the beat. */
export const Stage = () => {
	const frame = useCurrentFrame();
	const accent = useAccent();
	const pulse = useContext(SilentTrack) ? 0 : beatPulse(frame);
	return (
		<AbsoluteFill style={{background: '#0a0c14', overflow: 'hidden'}}>
			<div
				style={{
					position: 'absolute',
					width: 1500,
					height: 1500,
					left: -520 + Math.sin(frame / 90) * 80,
					top: -760 + Math.cos(frame / 110) * 60,
					borderRadius: '50%',
					background: `radial-gradient(closest-side, ${accent}, transparent)`,
					opacity: 0.46 + pulse * 0.1,
				}}
			/>
			<div
				style={{
					position: 'absolute',
					width: 1300,
					height: 1300,
					right: -420 + Math.cos(frame / 80) * 70,
					bottom: -760 + Math.sin(frame / 100) * 50,
					borderRadius: '50%',
					background: `radial-gradient(closest-side, ${accent}, transparent)`,
					opacity: 0.24 + pulse * 0.07,
				}}
			/>
		</AbsoluteFill>
	);
};

/** Bars along the bottom, driven by the actual music. */
export const Visualizer = () => {
	const frame = useCurrentFrame();
	const {fps} = useVideoConfig();
	const audioData = useAudioData(staticFile('music.mp3'));
	const accent = useAccent();
	if (!audioData) return null;

	const spectrum = visualizeAudio({fps, frame, audioData, numberOfSamples: 128});
	// Mirrored around the centre. Higher bins are much quieter, so they get more gain and the whole width moves.
	const half = spectrum.slice(0, 40).map((v, i) => Math.min(1, Math.pow(v, 0.8) * (1 + i * 0.3)));
	const bars = [...[...half].reverse(), ...half];
	return (
		<div style={{position: 'absolute', left: 0, right: 0, bottom: 0, height: 130, display: 'flex', alignItems: 'flex-end', gap: 6, padding: '0 6px', opacity: 0.6}}>
			{bars.map((v, i) => (
				<div key={i} style={{flex: 1, height: 5 + v * 120, background: accent, borderRadius: '4px 4px 0 0'}} />
			))}
		</div>
	);
};

/** A small folder outline: a body with a tab on top. */
const FolderIcon = ({size, color}: {size: number; color: string}) => (
	<div style={{position: 'relative', width: size, height: size * 0.78}}>
		<div style={{position: 'absolute', left: 0, top: 0, width: size * 0.42, height: size * 0.2, background: color, borderRadius: `${size * 0.06}px ${size * 0.06}px 0 0`}} />
		<div style={{position: 'absolute', left: 0, top: size * 0.14, width: size, height: size * 0.64, background: color, borderRadius: size * 0.07}} />
	</div>
);

/** A small document outline with a folded corner. */
const DocIcon = ({size, color}: {size: number; color: string}) => (
	<div
		style={{
			width: size * 0.74,
			height: size * 0.92,
			boxSizing: 'border-box',
			border: `${Math.max(3, size * 0.08)}px solid ${color}`,
			borderRadius: size * 0.06,
			clipPath: `polygon(0 0, 68% 0, 100% 26%, 100% 100%, 0 100%)`,
		}}
	/>
);

/** Slowly rising folders and files in the accent colour, deterministic per seed. Behind everything else. */
export const Files = ({count = 22, clearCaption = true}: {count?: number; clearCaption?: boolean}) => {
	const frame = useCurrentFrame();
	const accent = useAccent();
	const {width, height} = useVideoConfig();
	const phone = height > width;
	const [clearFrom, clearTo] = phone ? [90, 700] : [90, 900];
	return (
		<AbsoluteFill style={{overflow: 'hidden'}}>
			{Array.from({length: count}, (_, i) => {
				const speed = 0.7 + random(`s${i}`) * 1.3;
				const size = 26 + random(`z${i}`) * 46;
				const y = height + 80 - ((random(`y${i}`) * (height + 200) + frame * speed) % (height + 200));
				const x = random(`x${i}`) * width + Math.sin(frame / 50 + i) * 22;
				// Icons fade out over the column where the captions are.
				const overCaption =
					clearCaption && (phone || x < 640)
						? Math.min(
								interpolate(y, [clearFrom, clearFrom + 80], [1, 0], {extrapolateLeft: 'clamp', extrapolateRight: 'clamp'}) +
									interpolate(y, [clearTo - 80, clearTo], [0, 1], {extrapolateLeft: 'clamp', extrapolateRight: 'clamp'}),
								1,
							)
						: 1;
				if (overCaption === 0) return null;
				const white = i % 4 === 0;
				const color = white ? '#ffffff' : accent;
				return (
					<div
						key={i}
						style={{
							position: 'absolute',
							left: x,
							top: y,
							opacity: (white ? 0.28 : 0.45) * overCaption,
							transform: `rotate(${(random(`r${i}`) - 0.5) * 40 + Math.sin(frame / 40 + i) * 8}deg)`,
						}}
					>
						{i % 3 === 0 ? <DocIcon size={size} color={color} /> : <FolderIcon size={size} color={color} />}
					</div>
				);
			})}
		</AbsoluteFill>
	);
};

export type ShotName = keyof typeof shots;
export type Focus = {x: number; y: number; z: number};
export const WHOLE: Focus = {x: 0.5, y: 0.5, z: 1};

type ShotProps = {
	name: ShotName;
	/** Camera at the start and end of this shot; x and y are fractions of the screenshot. */
	from?: Focus;
	to?: Focus;
	/** Frames the camera takes; defaults to the whole sequence. */
	moveFrames?: number;
	/** The largest box the window may fill in the landscape composition; it keeps the screenshot's shape. */
	maxWidth?: number;
	maxHeight?: number;
	style?: CSSProperties;
	enter?: boolean;
	/** Camera in the portrait composition, where the window is cropped instead of shrunk. */
	phone?: {from?: Focus; to?: Focus};
};

// Where the app window sits in the portrait composition: under the caption, above YouTube's own buttons.
const PHONE_FRAME = {left: 40, top: 700, width: 1000, height: 860};

/** A screenshot of the real app in a window frame, with a camera that can move inside it. */
export const Shot = ({name, from: landscapeFrom = WHOLE, to: landscapeTo = landscapeFrom, moveFrames, maxWidth = 1240, maxHeight = 900, style, enter = true, phone}: ShotProps) => {
	const frame = useCurrentFrame();
	const {fps, durationInFrames} = useVideoConfig();
	const isPhone = useIsPhone();
	const [shotW, shotH] = shots[name];
	const from = (isPhone && phone?.from) || landscapeFrom;
	const to = (isPhone && (phone?.to ?? phone?.from)) || landscapeTo;

	// The window's frame, and the screenshot's size inside it before any zoom: shrunk to fit in landscape, covering the frame in portrait.
	const fit = Math.min(maxWidth / shotW, maxHeight / shotH);
	const frameW = isPhone ? PHONE_FRAME.width : shotW * fit;
	const frameH = isPhone ? PHONE_FRAME.height : shotH * fit;
	const base = isPhone ? Math.max(frameW / shotW, frameH / shotH) : fit;
	const width = shotW * base;
	const height = shotH * base;

	const t = spring({frame, fps, durationInFrames: moveFrames ?? 26, config: {damping: 200}});
	const linear = interpolate(frame, [0, moveFrames ?? durationInFrames], [0, 1], {extrapolateRight: 'clamp'});
	const k = moveFrames === undefined ? linear : t;
	// After the move, a slow push in, so a long-held picture still lives while the narrator speaks.
	const drift = moveFrames === undefined ? 0 : interpolate(frame, [moveFrames, moveFrames + 600], [0, 0.06], {extrapolateLeft: 'clamp', extrapolateRight: 'clamp'});
	const z = (from.z + (to.z - from.z) * k) * (1 + drift);
	const fx = from.x + (to.x - from.x) * k;
	const fy = from.y + (to.y - from.y) * k;

	// Keep the picture covering the frame near its edges.
	const tx = Math.min(0, Math.max(frameW - width * z, frameW / 2 - fx * width * z));
	const ty = Math.min(0, Math.max(frameH - height * z, frameH / 2 - fy * height * z));

	const pop = enter ? spring({frame, fps, config: {damping: 16, stiffness: 170}}) : 1;
	return (
		<div
			style={{
				position: 'absolute',
				left: isPhone ? PHONE_FRAME.left : 1920 - 50 - (maxWidth + frameW) / 2,
				top: isPhone ? PHONE_FRAME.top : (1080 - 40 - frameH) / 2,
				width: frameW,
				height: frameH,
				borderRadius: 12,
				overflow: 'hidden',
				boxShadow: '0 40px 110px rgba(0,0,0,0.65), 0 0 0 1px rgba(255,255,255,0.14)',
				transform: `translateY(${(1 - pop) * 60}px) scale(${0.96 + pop * 0.04})`,
				opacity: Math.min(1, pop * 1.4),
				background: '#ffffff',
				...style,
			}}
		>
			<Img
				src={staticFile(`app/${name}.jpg`)}
				style={{
					position: 'absolute',
					width,
					height,
					transformOrigin: '0 0',
					transform: `translate(${tx}px, ${ty}px) scale(${z})`,
				}}
			/>
		</div>
	);
};

/** Shots of one scene shown one after the other; `at` is each one's start in frames of the scene. */
export const Flip = ({shots: list}: {shots: {at: number; node: ReactNode}[]}) => {
	const frame = useCurrentFrame();
	let current = list[0];
	for (const s of list) if (frame >= s.at) current = s;
	return <>{current.node}</>;
};

const Word = ({children, delay}: {children: string; delay: number}) => {
	const frame = useCurrentFrame();
	const {fps} = useVideoConfig();
	const s = spring({frame: frame - delay, fps, config: {damping: 15, stiffness: 190}});
	return (
		<span style={{display: 'inline-block', marginRight: '0.26em', opacity: Math.min(1, s * 1.5), transform: `translateY(${(1 - s) * 34}px)`}}>
			{children}
		</span>
	);
};

export const Words = ({text, delay = 0, step = 2}: {text: string; delay?: number; step?: number}) => (
	<>
		{text.split(' ').map((w, i) => (
			<Word key={i} delay={delay + i * step}>
				{w}
			</Word>
		))}
	</>
);

/** The left column next to a Shot: a chapter label, a headline and one supporting line. */
export const Caption = ({kicker, title, sub, subDelay = 12, children}: {kicker?: string; title: string; sub?: string; subDelay?: number; children?: ReactNode}) => {
	const accent = useAccent();
	const phone = useIsPhone();
	const place: CSSProperties = phone
		? {left: 60, top: 150, height: 520, width: 900, justifyContent: 'flex-end'}
		: {left: 56, top: 0, bottom: 90, width: 540, justifyContent: 'center'};
	return (
		<div style={{position: 'absolute', ...place, display: 'flex', flexDirection: 'column', fontFamily}}>
			{kicker ? (
				<div style={{fontSize: phone ? 32 : 28, fontWeight: 800, letterSpacing: 5, color: '#fff', marginBottom: 18, textTransform: 'uppercase', textShadow: `0 0 26px ${accent}`}}>
					<Words text={kicker} />
				</div>
			) : null}
			<div style={{fontSize: phone ? 84 : 72, fontWeight: 800, lineHeight: 1.04, color: '#fff', letterSpacing: -1.5}}>
				<Words text={title} delay={3} />
			</div>
			{sub ? (
				<div style={{fontSize: phone ? 40 : 33, fontWeight: 400, lineHeight: 1.3, color: '#d8dae6', marginTop: phone ? 18 : 24}}>
					<Words text={sub} delay={subDelay} step={1} />
				</div>
			) : null}
			{children}
		</div>
	);
};

export const Key = ({children, size = 44, pressed = false}: {children: ReactNode; size?: number; pressed?: boolean}) => (
	<span
		style={{
			display: 'inline-flex',
			alignItems: 'center',
			justifyContent: 'center',
			minWidth: size * 1.7,
			height: size * 1.7,
			padding: `0 ${size * 0.45}px`,
			boxSizing: 'border-box',
			borderRadius: size * 0.3,
			background: 'linear-gradient(#f7f7fb, #d5d5e0)',
			boxShadow: pressed ? `0 ${size * 0.04}px 0 #8e8ea0, 0 ${size * 0.1}px ${size * 0.3}px rgba(0,0,0,0.5)` : `0 ${size * 0.14}px 0 #8e8ea0, 0 ${size * 0.3}px ${size * 0.5}px rgba(0,0,0,0.5)`,
			transform: pressed ? `translateY(${size * 0.1}px)` : undefined,
			color: '#16161f',
			fontFamily,
			fontWeight: 800,
			fontSize: size,
			lineHeight: 1,
			whiteSpace: 'nowrap',
		}}
	>
		{children}
	</span>
);

/** A key that goes down on the given frames of the scene. */
export const PressKey = ({children, at, size}: {children: ReactNode; at: number[]; size?: number}) => {
	const frame = useCurrentFrame();
	const pressed = at.some((f) => frame >= f && frame < f + 5);
	return (
		<Key size={size} pressed={pressed}>
			{children}
		</Key>
	);
};

/** A row of keys held together, like Ctrl + Shift + C, pressed on the given frames. */
export const Combo = ({keys, at, size = 40}: {keys: string[]; at: number[]; size?: number}) => (
	<span style={{display: 'inline-flex', alignItems: 'center', gap: size * 0.3}}>
		{keys.map((k, i) => (
			<span key={i} style={{display: 'inline-flex', alignItems: 'center', gap: size * 0.3}}>
				{i > 0 ? <span style={{fontFamily, color: '#d8dae6', fontSize: size * 0.8, fontWeight: 600}}>+</span> : null}
				<PressKey at={at} size={size}>
					{k}
				</PressKey>
			</span>
		))}
	</span>
);

/** The keys under a caption. */
export const KeyRow = ({children}: {children: ReactNode}) => {
	const phone = useIsPhone();
	return <div style={{marginTop: phone ? 30 : 44, display: 'flex', alignItems: 'center', flexWrap: 'wrap', gap: 26, minHeight: 90}}>{children}</div>;
};
