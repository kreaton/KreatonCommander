import {createContext, type ReactNode, useContext} from 'react';
import {AbsoluteFill, Img, interpolate, Sequence, spring, staticFile, useCurrentFrame, useVideoConfig} from 'remotion';
import {ACCENT, Caption, Combo, Files, Flip, fontFamily, Key, KeyRow, PressKey, Shot, SilentTrack, Stage, useAccent, useIsPhone, WHOLE, Words} from '../parts';
import {Careful, Guide, SourceTarget, Tour} from '../tour';

// The beta video: silent (no music, no voice), timed in seconds. src/beta/narration.json holds the lines a narrator
// can read over it; `node scripts/make-srt.mjs` turns them into narration.srt and narration.txt.

export const FPS = 30;
const NAME = 'Kreaton Commander';
const REPO = 'github.com/kreaton/KreatonCommander';
const VERSION = '0.0.21-beta';

/** Frames for a number of seconds. */
const sec = (s: number) => Math.round(s * FPS);

/** The Short plays the same scenes faster: 0.5 = in half the time. */
const Pace = createContext(1);
/** Frames from the start of a scene to its second `s`, at the scene's pace. */
const useAt = () => {
	const pace = useContext(Pace);
	return (s: number) => sec(s * pace);
};

/** A scene placed in seconds of the whole video. */
const At = ({from, to, children}: {from: number; to: number; children: ReactNode}) => (
	<Sequence from={sec(from)} durationInFrames={sec(to) - sec(from)}>
		{children}
	</Sequence>
);

// ---------------------------------------------------------------- opening

const BetaBadge = ({delay = 0, size = 34}: {delay?: number; size?: number}) => {
	const frame = useCurrentFrame();
	const {fps} = useVideoConfig();
	const s = spring({frame: frame - delay, fps, config: {damping: 12, stiffness: 160}});
	return (
		<span
			style={{
				display: 'inline-block',
				padding: `${size * 0.25}px ${size * 0.8}px`,
				borderRadius: 999,
				background: ACCENT.amber,
				color: '#1b1405',
				fontFamily,
				fontWeight: 800,
				fontSize: size,
				letterSpacing: size * 0.18,
				transform: `scale(${s}) rotate(${(1 - s) * -12}deg)`,
				boxShadow: `0 0 40px ${ACCENT.amber}`,
			}}
		>
			BETA
		</span>
	);
};

const Opening = () => {
	const frame = useCurrentFrame();
	const {fps} = useVideoConfig();
	const phone = useIsPhone();
	const icon = spring({frame, fps, config: {damping: 11, stiffness: 120}});
	return (
		<AbsoluteFill style={{alignItems: 'center', justifyContent: 'center', fontFamily, textAlign: 'center', paddingBottom: phone ? 260 : 60}}>
			<Img src={staticFile('icon.png')} style={{width: phone ? 240 : 250, height: phone ? 240 : 250, transform: `scale(${icon})`, filter: 'drop-shadow(0 30px 60px rgba(0,0,0,0.55))'}} />
			<div style={{fontSize: phone ? 100 : 136, fontWeight: 800, color: '#fff', letterSpacing: -3, marginTop: 26, lineHeight: 1.05}}>
				<Words text={NAME} delay={12} step={7} />
			</div>
			<div style={{marginTop: 34, display: 'flex', alignItems: 'center', gap: 28, justifyContent: 'center', flexWrap: 'wrap'}}>
				<BetaBadge delay={40} size={phone ? 40 : 34} />
				<span style={{fontSize: phone ? 44 : 40, fontWeight: 600, color: '#d8dae6'}}>
					<Words text="A two-panel file manager for Windows" delay={46} step={3} />
				</span>
			</div>
		</AbsoluteFill>
	);
};

const Hook = () => {
	const phone = useIsPhone();
	return (
		<AbsoluteFill style={{alignItems: 'center', justifyContent: 'center', fontFamily, paddingBottom: phone ? 240 : 90, textAlign: 'center'}}>
			<div style={{fontSize: phone ? 112 : 128, fontWeight: 800, lineHeight: 1.06, color: '#fff', letterSpacing: -3, width: phone ? 960 : 1600}}>
				<Words text="Two folders, side by side." step={4} />
				<br />
				<span style={{color: '#d8dae6'}}>
					<Words text="Every file one key away." delay={sec(1.6)} step={4} />
				</span>
			</div>
		</AbsoluteFill>
	);
};

const THREE: [string, string][] = [
	['Find.', ACCENT.amber],
	['Copy.', '#8fb0ff'],
	['Done.', '#7fd6a0'],
];

const ThreeWords = () => {
	const phone = useIsPhone();
	return (
		<AbsoluteFill style={{justifyContent: 'center', paddingLeft: phone ? 80 : 190, paddingBottom: phone ? 240 : 90, fontFamily}}>
			{THREE.map(([text, color], i) => (
				<div key={text} style={{fontSize: phone ? 170 : 160, fontWeight: 800, lineHeight: 1.1, letterSpacing: -3, color}}>
					<Words text={text} delay={sec(i * 0.9)} step={1} />
				</div>
			))}
		</AbsoluteFill>
	);
};

// ---------------------------------------------------------------- the everyday things

const Copy = () => {
	const at = useAt();
	return (
		<>
			<Caption kicker="Copy and move" title="Mark them, then F5" sub="Insert marks files in red. F5 copies them to the other panel, F6 moves them. A copy into the same folder becomes “name - copy 01”." subDelay={14}>
				<KeyRow>
					<PressKey at={[at(1), at(2.5)]}>Insert</PressKey>
					<PressKey at={[at(4.5)]}>F5</PressKey>
				</KeyRow>
			</Caption>
			<Flip
				shots={[
					{at: 0, node: <Shot name="overview" from={WHOLE} to={{x: 0.25, y: 0.5, z: 1.5}} moveFrames={at(3)} phone={{from: {x: 0.25, y: 0.5, z: 1.4}, to: {x: 0.25, y: 0.52, z: 1.7}}} />},
					{at: at(4.5), node: <Shot name="copy-dialog" from={{x: 0.4, y: 0.5, z: 1.5}} to={{x: 0.5, y: 0.5, z: 1.7}} moveFrames={at(1)} enter={false} phone={{from: {x: 0.5, y: 0.5, z: 2}}} />},
					{at: at(8), node: <Shot name="copy-done" from={{x: 0.5, y: 0.5, z: 1.7}} to={{x: 0.76, y: 0.22, z: 1.6}} moveFrames={at(1.2)} enter={false} phone={{from: {x: 0.5, y: 0.5, z: 2}, to: {x: 0.68, y: 0.2, z: 1.7}}} />},
				]}
			/>
		</>
	);
};

const Viewer = () => {
	const at = useAt();
	return (
		<>
			<Caption kicker="Quick view" title="Look before you open" sub="F3 shows text, hex and pictures. A Markdown file opens rendered – headings, tables and links – like a page." subDelay={14}>
				<KeyRow>
					<PressKey at={[at(1), at(7)]}>F3</PressKey>
				</KeyRow>
			</Caption>
			<Flip
				shots={[
					{at: 0, node: <Shot name="viewer-md" from={WHOLE} to={{x: 0.3, y: 0.4, z: 1.3}} moveFrames={at(6)} phone={{from: {x: 0.3, y: 0.3, z: 1.1}, to: {x: 0.3, y: 0.45, z: 1.3}}} />},
					{at: at(7), node: <Shot name="viewer-image" from={{x: 0.5, y: 0.5, z: 1.15}} to={WHOLE} moveFrames={at(3)} enter={false} phone={{from: {x: 0.5, y: 0.5, z: 1.2}, to: {x: 0.5, y: 0.5, z: 1}}} />},
				]}
			/>
		</>
	);
};

const Filter = () => {
	const at = useAt();
	return (
		<>
			<Caption kicker="Filter" title="Too many files? Type." sub="Ctrl+F shows only the names that contain what you type. Esc brings the rest back." subDelay={14}>
				<KeyRow>
					<Combo keys={['Ctrl', 'F']} at={[at(1)]} />
				</KeyRow>
			</Caption>
			<Shot name="filter" from={{x: 0.25, y: 0.2, z: 1.2}} to={{x: 0.22, y: 0.14, z: 1.9}} moveFrames={at(2)} phone={{from: {x: 0.25, y: 0.15, z: 1.6}, to: {x: 0.22, y: 0.14, z: 2.1}}} />
		</>
	);
};

const Hotlist = () => {
	const at = useAt();
	return (
		<>
			<Caption kicker="Most used folders" title="It learns where you go" sub="Ctrl+D lists the folders you use most – no setting up. Pick one by its number, and pin the ones you always want." subDelay={14}>
				<KeyRow>
					<Combo keys={['Ctrl', 'D']} at={[at(1)]} />
					<PressKey at={[at(7)]}>3</PressKey>
				</KeyRow>
			</Caption>
			<Shot name="hotlist" from={WHOLE} to={{x: 0.22, y: 0.34, z: 1.75}} moveFrames={at(2)} phone={{from: {x: 0.22, y: 0.34, z: 1.6}, to: {x: 0.22, y: 0.34, z: 2}}} />
		</>
	);
};

// ---------------------------------------------------------------- the ideas of its own

const Commands = () => {
	const at = useAt();
	return (
		<>
			<Caption kicker="Your commands" title="Find any command. Make it a button." sub="F12 lists everything in the menus. Type part of a name or a key – Enter runs it, Alt and a number puts it on one of eight buttons." subDelay={14}>
				<KeyRow>
					<PressKey at={[at(1)]}>F12</PressKey>
					<Combo keys={['Alt', '7']} at={[at(7)]} />
				</KeyRow>
			</Caption>
			<Flip
				shots={[
					{at: 0, node: <Shot name="f12" from={WHOLE} to={{x: 0.5, y: 0.42, z: 1.45}} moveFrames={at(2)} phone={{from: {x: 0.5, y: 0.45, z: 1.5}}} />},
					{at: at(7), node: <Shot name="f12-assigned" from={{x: 0.5, y: 0.3, z: 1.2}} to={{x: 0.72, y: 0.24, z: 1.7}} moveFrames={at(1.2)} enter={false} phone={{from: {x: 0.85, y: 0.24, z: 1.6}}} />},
					{at: at(12), node: <Shot name="buttons" from={{x: 0.5, y: 0.8, z: 1.2}} to={{x: 0.75, y: 0.97, z: 1.9}} moveFrames={at(1.6)} enter={false} phone={{from: {x: 0.8, y: 0.97, z: 2.6}}} />},
				]}
			/>
		</>
	);
};

const CommandLine = () => {
	const at = useAt();
	return (
		<>
			<Caption kicker="Command line" title="It knows your files" sub="Ctrl+L jumps to it. Ctrl+Enter adds the file name, Ctrl+Shift+Enter the full path – or drop files on it." subDelay={14}>
				<KeyRow>
					<Combo keys={['Ctrl', 'L']} at={[at(1)]} />
					<Combo keys={['Ctrl', 'Shift', 'Enter']} at={[at(6.5)]} size={30} />
				</KeyRow>
			</Caption>
			<Flip
				shots={[
					{at: 0, node: <Shot name="cmdline" from={{x: 0.5, y: 0.6, z: 1.1}} to={{x: 0.2, y: 0.95, z: 1.9}} moveFrames={at(1.5)} phone={{from: {x: 0.2, y: 0.95, z: 1.9}}} />},
					{at: at(6.5), node: <Shot name="cmd-paths" from={{x: 0.3, y: 0.7, z: 1.3}} to={{x: 0.3, y: 0.92, z: 1.9}} moveFrames={at(1.5)} enter={false} phone={{from: {x: 0.3, y: 0.92, z: 1.9}}} />},
				]}
			/>
		</>
	);
};

// Where the window and the dropped link's row are, for the link animation: the Shot's own frame maths for a
// 1440 × 960 screenshot, landscape (fitted into 1240 × 900) and portrait (covering 1000 × 860, centred). The new
// row is at (830, 206) in the screenshot.
const dropPoint = (phone: boolean) => (phone ? {x: 40 - 145 + 830 * 0.896, y: 700 + 206 * 0.896} : {x: 630 + 830 * 0.861, y: 107 + 206 * 0.861});

/** A browser's address bar, and a link chip that is dragged from it into the right-hand panel. */
const BrowserDrag = ({dragFrom, dropAt}: {dragFrom: number; dropAt: number}) => {
	const frame = useCurrentFrame();
	const {fps} = useVideoConfig();
	const phone = useIsPhone();
	const bar = phone ? {left: 90, top: 1610, width: 900} : {left: 700, top: 18, width: 760};
	const appear = spring({frame, fps, config: {damping: 15, stiffness: 140}});
	const start = {x: bar.left + 140, y: bar.top + 44};
	const end = dropPoint(phone);
	const k = interpolate(frame, [dragFrom, dropAt], [0, 1], {extrapolateLeft: 'clamp', extrapolateRight: 'clamp'});
	const e = k < 0.5 ? 2 * k * k : 1 - Math.pow(-2 * k + 2, 2) / 2;
	const x = start.x + (end.x - start.x) * e;
	const y = start.y + (end.y - start.y) * e - Math.sin(e * Math.PI) * 140;
	const dropped = frame >= dropAt;
	const ring = interpolate(frame, [dropAt, dropAt + 18], [0, 1], {extrapolateLeft: 'clamp', extrapolateRight: 'clamp'});
	const barFade = interpolate(frame, [dropAt + 10, dropAt + 30], [1, 0], {extrapolateLeft: 'clamp', extrapolateRight: 'clamp'});
	return (
		<>
			<div
				style={{
					position: 'absolute',
					...bar,
					height: 88,
					borderRadius: 18,
					background: '#f3f4f8',
					boxShadow: '0 24px 60px rgba(0,0,0,0.55)',
					display: 'flex',
					alignItems: 'center',
					gap: 18,
					padding: '0 26px',
					boxSizing: 'border-box',
					fontFamily,
					opacity: Math.min(appear * 1.4, 1) * barFade,
					transform: `translateY(${(1 - appear) * -40}px)`,
				}}
			>
				<span style={{fontSize: 30}}>🔒</span>
				<span style={{fontSize: 32, color: '#1f2430', fontWeight: 600}}>example.org/events</span>
				<span style={{marginLeft: 'auto', fontSize: 24, color: '#6a7080', whiteSpace: 'nowrap'}}>Club events – Our club</span>
			</div>
			{frame >= dragFrom && !dropped ? (
				<div style={{position: 'absolute', left: x - 30, top: y - 30, display: 'flex', alignItems: 'center', gap: 12, fontFamily, pointerEvents: 'none'}}>
					<div style={{padding: '10px 18px', borderRadius: 12, background: '#fff', boxShadow: '0 16px 40px rgba(0,0,0,0.5)', fontSize: 26, fontWeight: 600, color: '#1f2430', whiteSpace: 'nowrap'}}>
						🌐 Club events – Our club
					</div>
				</div>
			) : null}
			{frame >= dragFrom && !dropped ? (
				<svg width={40} height={52} viewBox="0 0 20 26" style={{position: 'absolute', left: x - 6, top: y - 4, filter: 'drop-shadow(0 4px 6px rgba(0,0,0,0.5))'}}>
					<path d="M1 1 L1 21 L6 16 L10 25 L13 24 L9 15 L16 15 Z" fill="#fff" stroke="#111" strokeWidth={1.4} />
				</svg>
			) : null}
			{dropped && ring < 1 ? (
				<div
					style={{
						position: 'absolute',
						left: end.x - 40 - ring * 120,
						top: end.y - 40 - ring * 120,
						width: 80 + ring * 240,
						height: 80 + ring * 240,
						borderRadius: '50%',
						border: `6px solid ${ACCENT.green}`,
						opacity: 1 - ring,
					}}
				/>
			) : null}
		</>
	);
};

const LinkDrop = () => {
	const at = useAt();
	const dropAt = at(5);
	return (
		<>
			<Caption kicker="New in the beta" title="Drop a link, keep the page" sub="Drag a link, the address bar or a tab from your browser onto a folder. It becomes a shortcut, named after the page." subDelay={14} />
			<Flip
				shots={[
					{at: 0, node: <Shot name="link-before" from={WHOLE} phone={{from: WHOLE}} />},
					{at: dropAt, node: <Shot name="link-drop" from={WHOLE} enter={false} phone={{from: WHOLE}} />},
					{at: dropAt + at(1.4), node: <Shot name="link-drop" from={WHOLE} to={{x: 0.78, y: 0.2, z: 2}} moveFrames={at(1.6)} enter={false} phone={{from: WHOLE, to: {x: 0.78, y: 0.2, z: 2.2}}} />},
				]}
			/>
			<BrowserDrag dragFrom={at(2.2)} dropAt={dropAt} />
		</>
	);
};

const Zip = () => {
	const at = useAt();
	return (
		<>
			<Caption kicker="Zip files" title="Zips open like folders" sub="Enter goes inside, to look and copy out. Alt+F5 packs the marked files into a new zip." subDelay={14}>
				<KeyRow>
					<PressKey at={[at(1)]}>Enter</PressKey>
					<Combo keys={['Alt', 'F5']} at={[at(7)]} />
				</KeyRow>
			</Caption>
			<Flip
				shots={[
					{at: 0, node: <Shot name="zip-inside" from={WHOLE} to={{x: 0.22, y: 0.15, z: 1.7}} moveFrames={at(1.6)} phone={{from: {x: 0.25, y: 0.2, z: 1.4}, to: {x: 0.22, y: 0.15, z: 2}}} />},
					{at: at(7), node: <Shot name="pack" from={{x: 0.3, y: 0.45, z: 1.2}} to={{x: 0.5, y: 0.5, z: 1.6}} moveFrames={at(1.2)} enter={false} phone={{from: {x: 0.5, y: 0.5, z: 1.9}}} />},
				]}
			/>
		</>
	);
};

const Search = () => {
	const at = useAt();
	return (
		<>
			<Caption kicker="Search" title="Find it, then go there" sub="Alt+F7 searches names and the text inside files, by date, age and size. Double-click a result to jump straight to it." subDelay={14}>
				<KeyRow>
					<Combo keys={['Alt', 'F7']} at={[at(1)]} />
				</KeyRow>
			</Caption>
			<Flip
				shots={[
					{at: 0, node: <Shot name="search-setup" from={WHOLE} to={{x: 0.35, y: 0.33, z: 1.45}} moveFrames={at(1.6)} phone={{from: {x: 0.35, y: 0.3, z: 1.3}, to: {x: 0.35, y: 0.35, z: 1.5}}} />},
					{at: at(6.5), node: <Shot name="search" from={{x: 0.35, y: 0.33, z: 1.45}} to={{x: 0.3, y: 0.6, z: 1.3}} moveFrames={at(1.4)} enter={false} phone={{from: {x: 0.35, y: 0.35, z: 1.5}, to: {x: 0.2, y: 0.57, z: 1.5}}} />},
				]}
			/>
		</>
	);
};

const Compare = () => {
	const at = useAt();
	return (
		<>
			<Caption kicker="Compare" title="What changed?" sub="Ctrl+Shift+C puts two files side by side and colours every changed, removed and added line." subDelay={14}>
				<KeyRow>
					<Combo keys={['Ctrl', 'Shift', 'C']} at={[at(3)]} size={36} />
				</KeyRow>
			</Caption>
			<Flip
				shots={[
					{at: 0, node: <Shot name="compare-setup" from={WHOLE} to={{x: 0.5, y: 0.2, z: 1.4}} moveFrames={at(1.5)} phone={{from: {x: 0.5, y: 0.2, z: 1.3}}} />},
					{at: at(3), node: <Shot name="compare" from={{x: 0.5, y: 0.3, z: 1.05}} to={{x: 0.5, y: 0.33, z: 1.15}} moveFrames={at(6)} enter={false} phone={{from: {x: 0.3, y: 0.36, z: 1.4}, to: {x: 0.75, y: 0.36, z: 1.4}}} />},
				]}
			/>
		</>
	);
};

const Sync = () => {
	const at = useAt();
	return (
		<>
			<Caption kicker="Synchronize" title="Make the backup match" sub="Ctrl+Shift+S makes the other panel a copy of this one. You see every copy, update and delete before anything happens." subDelay={14}>
				<KeyRow>
					<Combo keys={['Ctrl', 'Shift', 'S']} at={[at(1)]} size={36} />
				</KeyRow>
			</Caption>
			<Flip
				shots={[
					{at: 0, node: <Shot name="sync-scope" from={WHOLE} to={{x: 0.5, y: 0.5, z: 1.5}} moveFrames={at(1.5)} phone={{from: {x: 0.5, y: 0.5, z: 1.5}}} />},
					{at: at(5), node: <Shot name="sync" from={{x: 0.3, y: 0.3, z: 1.2}} to={{x: 0.3, y: 0.65, z: 1.05}} moveFrames={at(5)} enter={false} phone={{from: {x: 0.3, y: 0.3, z: 1}, to: {x: 0.3, y: 0.6, z: 1.1}}} />},
				]}
			/>
		</>
	);
};

const AtHome = () => {
	const at = useAt();
	return (
		<>
			<Caption kicker="Windows" title="At home in Windows" sub="The real Windows icons and right-click menu, drag and drop with Explorer, and network drives from the Network menu." subDelay={14} />
			<Flip
				shots={[
					{at: 0, node: <Shot name="context" from={{x: 0.3, y: 0.5, z: 1.1}} to={{x: 0.13, y: 0.68, z: 1.7}} moveFrames={at(1.6)} phone={{from: {x: 0.15, y: 0.66, z: 1.7}}} />},
					{at: at(6), node: <Shot name="network-menu" from={{x: 0.24, y: 0.1, z: 2.1}} to={{x: 0.3, y: 0.2, z: 1.6}} moveFrames={at(1.6)} enter={false} phone={{from: {x: 0.24, y: 0.1, z: 2.2}}} />},
				]}
			/>
		</>
	);
};

const Settings = () => {
	const at = useAt();
	return (
		<>
			<Caption kicker="Settings" title="Make it yours" sub="Choose the shell, the editor, the font and the line spacing, with a live preview – and start it with Windows if you like." subDelay={14} />
			<Shot name="settings" from={{x: 0.5, y: 0.5, z: 1.1}} to={{x: 0.6, y: 0.55, z: 1.6}} moveFrames={at(5)} phone={{from: {x: 0.6, y: 0.55, z: 1.6}}} />
		</>
	);
};

const KEYS: [string[], string][] = [
	[['Tab'], 'Switch panel'],
	[['F3', 'F4'], 'View, edit'],
	[['Ins'], 'Mark'],
	[['F5', 'F6'], 'Copy, move'],
	[['F2'], 'Rename'],
	[['F7'], 'New folder'],
	[['F8'], 'Delete'],
	[['Ctrl', 'F'], 'Filter'],
	[['Ctrl', 'D'], 'Most used folders'],
	[['Alt', 'F7'], 'Search'],
	[['Ctrl', 'L'], 'Command line'],
	[['Alt', '1–8'], 'Your eight buttons'],
	[['F1'], 'Every shortcut'],
	[['F12'], 'Find any command'],
];

const Shortcut = ({keys, label, delay}: {keys: string[]; label: string; delay: number}) => {
	const frame = useCurrentFrame();
	const {fps} = useVideoConfig();
	const s = spring({frame: frame - delay, fps, config: {damping: 15, stiffness: 150}});
	return (
		<div style={{display: 'flex', alignItems: 'center', gap: 30, opacity: Math.min(1, s * 1.4), transform: `translateY(${(1 - s) * 30}px)`, height: 80}}>
			<div style={{display: 'flex', gap: 12, width: 300, justifyContent: 'flex-end'}}>
				{keys.map((k, i) => (
					<Key key={i} size={32}>
						{k}
					</Key>
				))}
			</div>
			<div style={{fontFamily, color: '#fff', fontSize: 38, fontWeight: 600}}>{label}</div>
		</div>
	);
};

const Keyboard = () => {
	const at = useAt();
	return (
		<>
			<Shot name="shortcuts" from={{x: 0.5, y: 0.4, z: 1.1}} to={{x: 0.5, y: 0.6, z: 1.1}} maxWidth={1300} style={{opacity: 0.16, filter: 'blur(4px)', left: 310}} enter={false} />
			<AbsoluteFill style={{alignItems: 'center', justifyContent: 'center', paddingBottom: 120, fontFamily}}>
				<div style={{fontSize: 100, fontWeight: 800, color: '#fff', letterSpacing: -2, marginBottom: 40}}>
					<Words text="Everything has a key" />
				</div>
				<div style={{display: 'grid', gridTemplateColumns: 'auto auto', columnGap: 40, rowGap: 14}}>
					{KEYS.map(([keys, label], i) => (
						<Shortcut key={label} keys={keys} label={label} delay={at(1) + i * at(0.6)} />
					))}
				</div>
			</AbsoluteFill>
		</>
	);
};

const Booklet = () => (
	<Guide gap={sec(1)}>
		<Caption kicker="Help" title="An illustrated guide" sub="A free user guide in pictures, from the first start to the last shortcut. F1 lists every key, and the menus show them too." subDelay={14} />
	</Guide>
);

// ---------------------------------------------------------------- ending

const OpenSource = () => {
	const frame = useCurrentFrame();
	const {fps} = useVideoConfig();
	const accent = useAccent();
	const phone = useIsPhone();
	const url = spring({frame: frame - 20, fps, config: {damping: 15, stiffness: 140}});
	return (
		<AbsoluteFill style={{alignItems: 'center', justifyContent: 'center', fontFamily, textAlign: 'center', paddingBottom: phone ? 240 : 110}}>
			<div style={{fontSize: 30, fontWeight: 800, letterSpacing: 6, textTransform: 'uppercase', color: '#d8dae6', marginBottom: 18}}>
				<Words text="Free, and open source" step={3} />
			</div>
			<div style={{fontSize: phone ? 110 : 120, fontWeight: 800, color: '#fff', letterSpacing: -3, lineHeight: 1.05}}>
				<Words text="MIT licensed" delay={6} step={4} />
			</div>
			<div
				style={{
					marginTop: 54,
					padding: '22px 46px',
					borderRadius: 999,
					background: 'rgba(255,255,255,0.08)',
					border: `2px solid ${accent}`,
					boxShadow: `0 0 50px ${accent}`,
					fontSize: phone ? 40 : 60,
					fontWeight: 600,
					color: '#fff',
					opacity: Math.min(1, url * 1.4),
					transform: `translateY(${(1 - url) * 30}px) scale(${0.9 + url * 0.1})`,
				}}
			>
				{REPO}
			</div>
			<div style={{fontSize: phone ? 40 : 36, fontWeight: 400, color: '#d8dae6', marginTop: 34, width: phone ? 900 : undefined, opacity: interpolate(frame, [36, 50], [0, 1], {extrapolateLeft: 'clamp', extrapolateRight: 'clamp'})}}>
				No account, no ads, no reminders to pay. Updates come when you say yes.
			</div>
		</AbsoluteFill>
	);
};

const Finale = () => {
	const frame = useCurrentFrame();
	const {fps} = useVideoConfig();
	const phone = useIsPhone();
	const icon = spring({frame, fps, config: {damping: 11, stiffness: 120}});
	return (
		<AbsoluteFill style={{alignItems: 'center', justifyContent: 'center', fontFamily, textAlign: 'center', paddingBottom: phone ? 240 : 80}}>
			<Img src={staticFile('icon.png')} style={{width: 210, height: 210, transform: `scale(${icon})`, filter: 'drop-shadow(0 30px 60px rgba(0,0,0,0.55))'}} />
			<div style={{fontSize: phone ? 96 : 124, fontWeight: 800, color: '#fff', letterSpacing: -3, marginTop: 20}}>
				<Words text={NAME} delay={6} step={5} />
			</div>
			<div style={{fontSize: 62, fontWeight: 600, color: '#fff', marginTop: 16}}>
				<Words text="Find. Copy. Done." delay={sec(1)} step={sec(0.5)} />
			</div>
			<div style={{marginTop: 30, display: 'flex', gap: 24, alignItems: 'center', justifyContent: 'center'}}>
				<BetaBadge delay={sec(2.6)} size={30} />
				<span style={{fontSize: 36, color: '#d8dae6'}}>
					<Words text={`Version ${VERSION} for Windows`} delay={sec(2.8)} step={2} />
				</span>
			</div>
		</AbsoluteFill>
	);
};

const CREDIT_ROWS: [string, string][] = [
	['Made by', 'Per Hejndorf, with Claude (Anthropic)'],
	['Built with', '.NET and WPF · Markdig · WebView2 · Velopack'],
	['Files shown', 'Demo folders made for this video'],
	['Download and source (MIT)', REPO],
];

const Credit = ({label, value, delay}: {label: string; value: string; delay: number}) => {
	const frame = useCurrentFrame();
	const {fps} = useVideoConfig();
	const phone = useIsPhone();
	const s = spring({frame: frame - delay, fps, config: {damping: 200}});
	return (
		<div style={{opacity: s, transform: `translateY(${(1 - s) * 16}px)`, marginBottom: phone ? 30 : 22}}>
			<div style={{fontSize: phone ? 26 : 22, fontWeight: 800, letterSpacing: 3, textTransform: 'uppercase', color: '#c9cbd8'}}>{label}</div>
			<div style={{fontSize: phone ? 42 : 36, fontWeight: 600, color: '#fff', lineHeight: 1.2}}>{value}</div>
		</div>
	);
};

const Credits = () => {
	const frame = useCurrentFrame();
	const accent = useAccent();
	const phone = useIsPhone();
	const {durationInFrames} = useVideoConfig();
	const fade = interpolate(frame, [durationInFrames - 30, durationInFrames - 2], [0, 1], {extrapolateLeft: 'clamp', extrapolateRight: 'clamp'});
	const rows = (
		<>
			<div style={{fontSize: phone ? 84 : 74, fontWeight: 800, color: '#fff', letterSpacing: -1.5, marginBottom: 30, textShadow: `0 0 34px ${accent}`}}>
				<Words text="Credits" />
			</div>
			{CREDIT_ROWS.map(([label, value], i) => (
				<Credit key={label} label={label} value={value} delay={6 + i * 6} />
			))}
			<div style={{fontSize: phone ? 32 : 28, color: '#d8dae6', marginTop: 8, opacity: interpolate(frame, [40, 60], [0, 1], {extrapolateRight: 'clamp'})}}>
				© 2026 Per Hejndorf · Version {VERSION}
			</div>
		</>
	);
	return phone ? (
		<>
			<div style={{position: 'absolute', left: 70, top: 300, width: 940, fontFamily}}>{rows}</div>
			<AbsoluteFill style={{background: '#000', opacity: fade}} />
		</>
	) : (
		<>
			<Shot name="about" from={WHOLE} maxWidth={760} maxHeight={740} style={{left: 110}} />
			<div style={{position: 'absolute', left: 1000, top: 0, bottom: 110, width: 860, display: 'flex', flexDirection: 'column', justifyContent: 'center', fontFamily}}>{rows}</div>
			<AbsoluteFill style={{background: '#000', opacity: fade}} />
		</>
	);
};

// ---------------------------------------------------------------- the landscape video, in seconds

type Scene = [from: number, to: number, node: ReactNode, color: string];

const SCENES: Scene[] = [
	[0, 5, <Opening key="o" />, ACCENT.blue],
	[5, 10, <Hook key="h" />, ACCENT.blue],
	[10, 14, <ThreeWords key="t" />, ACCENT.amber],
	// The whole window first: nine parts, 5.5 s each, after a 5 s introduction.
	[14, 68.5, <Tour key="tour" intro={sec(5)} step={sec(5.5)} />, ACCENT.blue],
	[68.5, 86.5, <SourceTarget key="st" second={sec(6)} third={sec(12)} />, ACCENT.amber],
	[86.5, 99.5, <Copy key="c" />, ACCENT.red],
	[99.5, 112.5, <Viewer key="v" />, ACCENT.sky],
	[112.5, 123.5, <Filter key="f" />, ACCENT.green],
	[123.5, 136.5, <Hotlist key="hl" />, ACCENT.violet],
	[136.5, 154.5, <Commands key="cm" />, ACCENT.blue],
	[154.5, 167.5, <CommandLine key="cl" />, ACCENT.sky],
	[167.5, 181.5, <LinkDrop key="l" />, ACCENT.green],
	[181.5, 194.5, <Zip key="z" />, ACCENT.amber],
	[194.5, 209.5, <Search key="s" />, ACCENT.sky],
	[209.5, 221.5, <Compare key="cp" />, ACCENT.orange],
	[221.5, 235.5, <Sync key="sy" />, ACCENT.green],
	[235.5, 247.5, <AtHome key="w" />, ACCENT.blue],
	[247.5, 265.5, <Careful key="ca" start={sec(2)} gap={sec(1.6)} />, ACCENT.red],
	[265.5, 275.5, <Settings key="se" />, ACCENT.violet],
	[275.5, 289.5, <Keyboard key="k" />, ACCENT.blue],
	[289.5, 301.5, <Booklet key="b" />, ACCENT.amber],
	[301.5, 311.5, <OpenSource key="os" />, ACCENT.violet],
	[311.5, 320.5, <Finale key="fi" />, ACCENT.blue],
	[320.5, 332, <Credits key="cr" />, ACCENT.blue],
];

export const BETA_FRAMES = sec(332);

const track = (scenes: Scene[]): [number, string][] => scenes.map(([from, , , color]) => [sec(from), color]);

export const Beta = () => (
	<SilentTrack.Provider value={track(SCENES)}>
		<AbsoluteFill style={{background: '#0a0c14'}}>
			<Stage />
			<At from={0} to={14}>
				<Files count={16} clearCaption={false} />
			</At>
			<At from={86.5} to={247.5}>
				<Files />
			</At>
			<At from={265.5} to={332}>
				<Files count={16} />
			</At>
			{SCENES.map(([from, to, node]) => (
				<At key={from} from={from} to={to}>
					{node}
				</At>
			))}
		</AbsoluteFill>
	</SilentTrack.Provider>
);

// ---------------------------------------------------------------- the Short: portrait, under a minute

const SHORT: Scene[] = [
	[0, 4.5, <Opening key="o" />, ACCENT.blue],
	[4.5, 8, <ThreeWords key="t" />, ACCENT.amber],
	[8, 15, <Copy key="c" />, ACCENT.red],
	[15, 24, <Commands key="cm" />, ACCENT.blue],
	[24, 32, <LinkDrop key="l" />, ACCENT.green],
	[32, 39, <Zip key="z" />, ACCENT.amber],
	[39, 46.5, <Search key="s" />, ACCENT.sky],
	[46.5, 53, <Sync key="sy" />, ACCENT.green],
	[53, 58, <Finale key="fi" />, ACCENT.blue],
];

export const BETA_SHORT_FRAMES = sec(58);

export const BetaShort = () => (
	<SilentTrack.Provider value={track(SHORT)}>
		<AbsoluteFill style={{background: '#0a0c14'}}>
			<Stage />
			<At from={0} to={8}>
				<Files count={16} clearCaption={false} />
			</At>
			<At from={8} to={53}>
				<Files />
			</At>
			<Pace.Provider value={0.55}>
				{SHORT.map(([from, to, node]) => (
					<At key={from} from={from} to={to}>
						{node}
					</At>
				))}
			</Pace.Provider>
		</AbsoluteFill>
	</SilentTrack.Provider>
);
