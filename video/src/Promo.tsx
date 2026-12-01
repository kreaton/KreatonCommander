import {createContext, useContext, type ReactNode} from 'react';
import {AbsoluteFill, getStaticFiles, Html5Audio, Img, interpolate, Sequence, spring, staticFile, useCurrentFrame, useVideoConfig} from 'remotion';
import {ACCENT, Caption, Combo, Files, Flip, fontFamily, Key, KeyRow, PressKey, Shot, Stage, useAccent, useIsPhone, Visualizer, WHOLE, Words} from './parts';
import {NARRATION, voiceFile} from './narration';
import {b, beatPulse, SHORT_FRAMES, TOTAL_FRAMES} from './timing';
import {Careful, Guide, SourceTarget, Tour} from './tour';

/** A sequence placed in beats of the song. */
const Beats = ({from, to, children}: {from: number; to: number; children: ReactNode}) => {
	const start = from === 0 ? 0 : b(from);
	return (
		<Sequence from={start} durationInFrames={b(to) - start}>
			{children}
		</Sequence>
	);
};

/** Frames from the start of a scene to its beat `n`. */
const beat = (n: number) => b(n) - b(0);

/**
 * The feature scenes are timed for the long video; the Short plays them at a faster pace (0.5 = half the beats),
 * so the same scene fits its shorter slot.
 */
const Pace = createContext(1);
const usePace = () => {
	const pace = useContext(Pace);
	return (n: number) => beat(n * pace);
};

const NAME = 'Kreaton Commander';
const REPO = 'github.com/kreaton/KreatonCommander';
const VERSION = '0.0.15-alfa';

// ---------------------------------------------------------------- opening

const Logo = () => {
	const frame = useCurrentFrame();
	const {fps} = useVideoConfig();
	const icon = spring({frame, fps, config: {damping: 11, stiffness: 120}});
	const pulse = beatPulse(frame);
	return (
		<AbsoluteFill style={{alignItems: 'center', justifyContent: 'center', fontFamily, paddingBottom: 60}}>
			<Img src={staticFile('icon.png')} style={{width: 260, height: 260, transform: `scale(${icon * (1 + pulse * 0.04)})`, filter: 'drop-shadow(0 30px 60px rgba(0,0,0,0.55))'}} />
			<div style={{fontSize: 140, fontWeight: 800, color: '#fff', letterSpacing: -3, marginTop: 26}}>
				<Words text={NAME} delay={14} step={8} />
			</div>
		</AbsoluteFill>
	);
};

const Hook = () => (
	<AbsoluteFill style={{alignItems: 'center', justifyContent: 'center', fontFamily, paddingBottom: 90, textAlign: 'center'}}>
		<div style={{fontSize: 130, fontWeight: 800, lineHeight: 1.06, color: '#fff', letterSpacing: -3, width: 1600}}>
			<Words text="Two folders, side by side." step={4} />
			<br />
			<span style={{color: '#d8dae6'}}>
				<Words text="Every file one key away." delay={beat(3)} step={4} />
			</span>
		</div>
	</AbsoluteFill>
);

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
					<Words text={text} delay={beat(i * 2)} step={1} />
				</div>
			))}
		</AbsoluteFill>
	);
};

// ---------------------------------------------------------------- the basics

const TwoPanels = () => {
	const beat = usePace();
	return (
		<>
			<Caption kicker="Start here" title="Two folders, side by side" sub="The panel you're in has the blue bar. Tab switches sides, and each side has its own tabs, remembered for next time." subDelay={16}>
				<KeyRow>
					<PressKey at={[beat(8), beat(12)]}>Tab</PressKey>
					<Combo keys={['Ctrl', 'T']} at={[beat(18)]} />
				</KeyRow>
			</Caption>
			<Flip
				shots={[
					{at: 0, node: <Shot name="main" from={WHOLE} to={{x: 0.3, y: 0.3, z: 1.35}} moveFrames={beat(14)} phone={{from: {x: 0.25, y: 0.3, z: 1.2}, to: {x: 0.25, y: 0.3, z: 1.5}}} />},
					{at: beat(16), node: <Shot name="photos" from={{x: 0.12, y: 0.06, z: 2}} to={{x: 0.3, y: 0.2, z: 1.4}} moveFrames={beat(8)} enter={false} phone={{from: {x: 0.15, y: 0.08, z: 2}, to: {x: 0.25, y: 0.2, z: 1.6}}} />},
				]}
			/>
		</>
	);
};

const Copy = () => {
	const beat = usePace();
	return (
		<>
			<Caption kicker="Files" title="Mark them, then F5" sub="Insert marks files in red. F5 copies them to the other panel and F6 moves them. F2 renames, F8 deletes." subDelay={14}>
				<KeyRow>
					<PressKey at={[beat(2), beat(6)]}>Insert</PressKey>
					<PressKey at={[beat(10)]}>F5</PressKey>
				</KeyRow>
			</Caption>
			<Flip
				shots={[
					{at: 0, node: <Shot name="overview" from={WHOLE} to={{x: 0.25, y: 0.5, z: 1.5}} moveFrames={30} phone={{from: {x: 0.25, y: 0.5, z: 1.4}, to: {x: 0.25, y: 0.52, z: 1.7}}} />},
					{at: beat(10), node: <Shot name="copy-dialog" from={{x: 0.4, y: 0.5, z: 1.5}} to={{x: 0.5, y: 0.5, z: 1.7}} moveFrames={24} enter={false} phone={{from: {x: 0.5, y: 0.5, z: 2}}} />},
					{at: beat(18), node: <Shot name="copy-done" from={{x: 0.5, y: 0.5, z: 1.7}} to={{x: 0.76, y: 0.22, z: 1.6}} moveFrames={30} enter={false} phone={{from: {x: 0.5, y: 0.5, z: 2}, to: {x: 0.68, y: 0.2, z: 1.7}}} />},
				]}
			/>
		</>
	);
};

const Viewer = () => {
	const beat = usePace();
	return (
		<>
			<Caption title="Look before you open" sub="F3 shows text, hex and pictures – and a Markdown file opens rendered, with headings, tables and links, like a page." subDelay={14}>
				<KeyRow>
					<PressKey at={[beat(2), beat(16)]}>F3</PressKey>
				</KeyRow>
			</Caption>
			<Flip
				shots={[
					{at: 0, node: <Shot name="viewer-md" from={WHOLE} to={{x: 0.3, y: 0.4, z: 1.3}} moveFrames={beat(14)} phone={{from: {x: 0.3, y: 0.3, z: 1.1}, to: {x: 0.3, y: 0.45, z: 1.3}}} />},
					{at: beat(16), node: <Shot name="viewer-image" from={{x: 0.5, y: 0.5, z: 1.15}} to={WHOLE} enter={false} phone={{from: {x: 0.5, y: 0.5, z: 1.2}, to: {x: 0.5, y: 0.5, z: 1}}} />},
				]}
			/>
		</>
	);
};

const Filter = () => {
	const beat = usePace();
	return (
		<>
			<Caption title="Too many files? Filter." sub="Ctrl+F shows only the names that contain what you type. Or type a letter to jump to the next file that starts with it." subDelay={14}>
				<KeyRow>
					<Combo keys={['Ctrl', 'F']} at={[beat(2)]} />
				</KeyRow>
			</Caption>
			<Shot name="filter" from={{x: 0.25, y: 0.2, z: 1.2}} to={{x: 0.22, y: 0.14, z: 1.9}} moveFrames={40} phone={{from: {x: 0.25, y: 0.15, z: 1.6}, to: {x: 0.22, y: 0.14, z: 2.1}}} />
		</>
	);
};

const Hotlist = () => {
	const beat = usePace();
	return (
		<>
			<Caption title="Your folders, one key away" sub="Ctrl+D lists the folders you use most, by itself – no setting up. Pick one with its number, and pin the ones you always want there." subDelay={14}>
				<KeyRow>
					<Combo keys={['Ctrl', 'D']} at={[beat(2)]} />
					<PressKey at={[beat(14)]}>3</PressKey>
				</KeyRow>
			</Caption>
			<Shot name="hotlist" from={WHOLE} to={{x: 0.22, y: 0.34, z: 1.75}} moveFrames={36} phone={{from: {x: 0.22, y: 0.34, z: 1.6}, to: {x: 0.22, y: 0.34, z: 2}}} />
		</>
	);
};

const Zip = () => {
	const beat = usePace();
	return (
		<>
			<Caption kicker="Zip files" title="Zips open like folders" sub="Enter goes inside, to look and copy out. Alt+F5 packs the marked files into a new zip." subDelay={14}>
				<KeyRow>
					<PressKey at={[beat(2)]}>Enter</PressKey>
					<Combo keys={['Alt', 'F5']} at={[beat(16)]} />
				</KeyRow>
			</Caption>
			<Flip
				shots={[
					{at: 0, node: <Shot name="zip-inside" from={WHOLE} to={{x: 0.22, y: 0.15, z: 1.7}} moveFrames={34} phone={{from: {x: 0.25, y: 0.2, z: 1.4}, to: {x: 0.22, y: 0.15, z: 2}}} />},
					{at: beat(16), node: <Shot name="pack" from={{x: 0.3, y: 0.45, z: 1.2}} to={{x: 0.5, y: 0.5, z: 1.6}} moveFrames={30} enter={false} phone={{from: {x: 0.5, y: 0.5, z: 1.9}}} />},
				]}
			/>
		</>
	);
};

const Search = () => {
	const beat = usePace();
	return (
		<>
			<Caption kicker="Search" title="Find it by name, text or age" sub="Alt+F7 searches names and the text inside files. Advanced search adds dates, age and size." subDelay={14}>
				<KeyRow>
					<Combo keys={['Alt', 'F7']} at={[beat(2)]} />
				</KeyRow>
			</Caption>
			<Flip
				shots={[
					{at: 0, node: <Shot name="search-setup" from={WHOLE} to={{x: 0.35, y: 0.33, z: 1.45}} moveFrames={34} phone={{from: {x: 0.35, y: 0.3, z: 1.3}, to: {x: 0.35, y: 0.35, z: 1.5}}} />},
					{at: beat(14), node: <Shot name="search" from={{x: 0.35, y: 0.33, z: 1.45}} to={{x: 0.3, y: 0.6, z: 1.3}} moveFrames={30} enter={false} phone={{from: {x: 0.35, y: 0.35, z: 1.5}, to: {x: 0.2, y: 0.57, z: 1.5}}} />},
				]}
			/>
		</>
	);
};

const Compare = () => {
	const beat = usePace();
	return (
		<>
			<Caption kicker="Compare" title="What changed?" sub="Ctrl+Shift+C puts the left and the right file side by side and colours every changed, removed and added line." subDelay={14}>
				<KeyRow>
					<Combo keys={['Ctrl', 'Shift', 'C']} at={[beat(8)]} size={36} />
				</KeyRow>
			</Caption>
			<Flip
				shots={[
					{at: 0, node: <Shot name="compare-setup" from={WHOLE} to={{x: 0.5, y: 0.2, z: 1.4}} moveFrames={30} phone={{from: {x: 0.5, y: 0.2, z: 1.3}}} />},
					{at: beat(8), node: <Shot name="compare" from={{x: 0.5, y: 0.3, z: 1.05}} to={{x: 0.5, y: 0.33, z: 1.2}} moveFrames={beat(20)} enter={false} phone={{from: {x: 0.3, y: 0.36, z: 1.4}, to: {x: 0.75, y: 0.36, z: 1.4}}} />},
				]}
			/>
		</>
	);
};

const Sync = () => {
	const beat = usePace();
	return (
		<>
			<Caption kicker="Synchronize" title="Make the backup match" sub="Ctrl+Shift+S makes the other panel a copy of this one. You see every copy, update and delete before anything happens." subDelay={14}>
				<KeyRow>
					<Combo keys={['Ctrl', 'Shift', 'S']} at={[beat(2)]} size={36} />
				</KeyRow>
			</Caption>
			<Flip
				shots={[
					{at: 0, node: <Shot name="sync-scope" from={WHOLE} to={{x: 0.5, y: 0.5, z: 1.5}} moveFrames={30} phone={{from: {x: 0.5, y: 0.5, z: 1.5}}} />},
					{at: beat(12), node: <Shot name="sync" from={{x: 0.3, y: 0.3, z: 1.2}} to={{x: 0.3, y: 0.65, z: 1.05}} enter={false} phone={{from: {x: 0.3, y: 0.3, z: 1}, to: {x: 0.3, y: 0.6, z: 1.1}}} />},
				]}
			/>
		</>
	);
};

const AtHome = () => {
	const beat = usePace();
	return (
		<>
			<Caption title="At home in Windows" sub="The real Windows icons and right-click menu, drag and drop with Explorer, and network drives from the Network menu." subDelay={14} />
			<Flip
				shots={[
					{at: 0, node: <Shot name="context" from={{x: 0.3, y: 0.5, z: 1.1}} to={{x: 0.13, y: 0.68, z: 1.7}} moveFrames={34} phone={{from: {x: 0.15, y: 0.66, z: 1.7}}} />},
					{at: beat(12), node: <Shot name="network-menu" from={{x: 0.24, y: 0.1, z: 2.1}} to={{x: 0.3, y: 0.2, z: 1.6}} moveFrames={40} enter={false} phone={{from: {x: 0.24, y: 0.1, z: 2.2}}} />},
				]}
			/>
		</>
	);
};

const Commands = () => (
	<>
		<Caption kicker="Your commands" title="Find any command. Make it a button." sub="F12 lists everything in the menus. Type part of a name or a key, Enter runs it – or Alt and a number puts it on one of the eight buttons." subDelay={14}>
			<KeyRow>
				<PressKey at={[beat(1)]}>F12</PressKey>
				<Combo keys={['Alt', '7']} at={[beat(10)]} />
			</KeyRow>
		</Caption>
		<Flip
			shots={[
				{at: 0, node: <Shot name="f12" from={WHOLE} to={{x: 0.5, y: 0.42, z: 1.45}} moveFrames={36} phone={{from: {x: 0.5, y: 0.45, z: 1.5}}} />},
				{at: beat(14), node: <Shot name="f12-assigned" from={{x: 0.5, y: 0.3, z: 1.2}} to={{x: 0.6, y: 0.18, z: 1.7}} moveFrames={30} enter={false} phone={{from: {x: 0.6, y: 0.2, z: 1.6}}} />},
				{at: beat(28), node: <Shot name="buttons" from={{x: 0.5, y: 0.8, z: 1.2}} to={{x: 0.6, y: 0.92, z: 1.6}} moveFrames={50} enter={false} phone={{from: {x: 0.8, y: 0.97, z: 2.6}}} />},
			]}
		/>
	</>
);

const CommandLine = () => (
	<>
		<Caption title="A command line that knows your files" sub="Ctrl+L jumps to it. Ctrl+Enter adds the file name, Ctrl+Shift+Enter the full path – or drop files on it. It runs in the folder you're in." subDelay={14}>
			<KeyRow>
				<Combo keys={['Ctrl', 'L']} at={[beat(1)]} />
				<Combo keys={['Ctrl', 'Shift', 'Enter']} at={[beat(16)]} size={30} />
			</KeyRow>
		</Caption>
		<Flip
			shots={[
				{at: 0, node: <Shot name="cmdline" from={{x: 0.5, y: 0.6, z: 1.1}} to={{x: 0.2, y: 0.95, z: 1.9}} moveFrames={34} phone={{from: {x: 0.2, y: 0.95, z: 1.9}}} />},
				{at: beat(16), node: <Shot name="cmd-paths" from={{x: 0.3, y: 0.7, z: 1.3}} to={{x: 0.3, y: 0.92, z: 1.9}} moveFrames={34} enter={false} phone={{from: {x: 0.3, y: 0.92, z: 1.9}}} />},
			]}
		/>
	</>
);

const Settings = () => (
	<>
		<Caption title="Make it yours" sub="Choose the shell, the editor, the font and the line spacing, with a live preview – and start it with Windows if you like." subDelay={14} />
		<Shot name="settings" from={{x: 0.5, y: 0.5, z: 1.1}} to={{x: 0.6, y: 0.55, z: 1.6}} moveFrames={beat(10)} phone={{from: {x: 0.6, y: 0.55, z: 1.6}}} />
	</>
);

const Booklet = () => (
	<Guide>
		<Caption kicker="Help" title="An illustrated guide" sub="A free user guide in pictures, from the first start to the advanced features. F1 lists every key, and the menus show them too." subDelay={14} />
	</Guide>
);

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

const KEYS: [string[], string][] = [
	[['Tab'], 'Switch panel'],
	[['F3', 'F4'], 'View, edit'],
	[['Enter'], 'Open folder or zip'],
	[['F5', 'F6'], 'Copy, move'],
	[['Ins'], 'Mark'],
	[['F2'], 'Rename'],
	[['Ctrl', 'F'], 'Filter'],
	[['F7'], 'New folder'],
	[['Ctrl', 'D'], 'Most used folders'],
	[['F8'], 'Delete'],
	[['Alt', 'F7'], 'Search'],
	[['F1'], 'Every shortcut'],
	[['F12'], 'Find any command'],
	[['Alt', '1–8'], 'Your eight buttons'],
];

const Keyboard = () => (
	<>
		<Shot name="shortcuts" from={{x: 0.5, y: 0.4, z: 1.1}} to={{x: 0.5, y: 0.6, z: 1.1}} maxWidth={1300} style={{opacity: 0.16, filter: 'blur(4px)', left: 310}} enter={false} />
		<AbsoluteFill style={{alignItems: 'center', justifyContent: 'center', paddingBottom: 120, fontFamily}}>
			<div style={{fontSize: 100, fontWeight: 800, color: '#fff', letterSpacing: -2, marginBottom: 40}}>
				<Words text="Everything has a key" />
			</div>
			<div style={{display: 'grid', gridTemplateColumns: 'auto auto', columnGap: 40, rowGap: 14}}>
				{KEYS.map(([keys, label], i) => (
					<Shortcut key={label} keys={keys} label={label} delay={6 + i * beat(1.5)} />
				))}
			</div>
		</AbsoluteFill>
	</>
);

// ---------------------------------------------------------------- ending

const OpenSource = () => {
	const frame = useCurrentFrame();
	const {fps} = useVideoConfig();
	const accent = useAccent();
	const url = spring({frame: frame - 20, fps, config: {damping: 15, stiffness: 140}});
	return (
		<AbsoluteFill style={{alignItems: 'center', justifyContent: 'center', fontFamily, textAlign: 'center', paddingBottom: 110}}>
			<div style={{fontSize: 30, fontWeight: 800, letterSpacing: 6, textTransform: 'uppercase', color: '#d8dae6', marginBottom: 18}}>
				<Words text="Free, and open source" step={3} />
			</div>
			<div style={{fontSize: 120, fontWeight: 800, color: '#fff', letterSpacing: -3, lineHeight: 1.05}}>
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
					fontSize: 60,
					fontWeight: 600,
					color: '#fff',
					opacity: Math.min(1, url * 1.4),
					transform: `translateY(${(1 - url) * 30}px) scale(${0.9 + url * 0.1})`,
				}}
			>
				{REPO}
			</div>
			<div style={{fontSize: 36, fontWeight: 400, color: '#d8dae6', marginTop: 34, opacity: interpolate(frame, [36, 50], [0, 1], {extrapolateLeft: 'clamp', extrapolateRight: 'clamp'})}}>
				No account, no ads, no reminders to pay. Updates come when you say yes.
			</div>
		</AbsoluteFill>
	);
};

const Finale = () => {
	const frame = useCurrentFrame();
	const {fps} = useVideoConfig();
	const icon = spring({frame, fps, config: {damping: 11, stiffness: 120}});
	const pulse = beatPulse(frame);
	return (
		<AbsoluteFill style={{alignItems: 'center', justifyContent: 'center', fontFamily, textAlign: 'center', paddingBottom: 80}}>
			<Img src={staticFile('icon.png')} style={{width: 210, height: 210, transform: `scale(${icon * (1 + pulse * 0.04)})`, filter: 'drop-shadow(0 30px 60px rgba(0,0,0,0.55))'}} />
			<div style={{fontSize: 124, fontWeight: 800, color: '#fff', letterSpacing: -3, marginTop: 20}}>
				<Words text={NAME} delay={6} step={5} />
			</div>
			<div style={{fontSize: 62, fontWeight: 600, color: '#fff', marginTop: 16}}>
				<Words text="Find. Copy. Done." delay={beat(2)} step={beat(1)} />
			</div>
			<div style={{fontSize: 36, fontWeight: 400, color: '#d8dae6', marginTop: 26}}>
				<Words text="A two-panel file manager for Windows" delay={beat(5)} step={2} />
			</div>
		</AbsoluteFill>
	);
};

const CREDIT_ROWS: [string, string][] = [
	['Music', 'Organized Flow, made with ElevenLabs'],
	['Made by', 'Per Hejndorf, with Claude (Anthropic)'],
	['Built with', '.NET and WPF · Markdig · WebView2 · Velopack'],
	['Files shown', 'Demo folders made for this video'],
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
	const {durationInFrames} = useVideoConfig();
	const fade = interpolate(frame, [durationInFrames - 30, durationInFrames - 2], [0, 1], {extrapolateLeft: 'clamp', extrapolateRight: 'clamp'});
	return (
		<>
			<Shot name="about" from={WHOLE} maxWidth={760} maxHeight={740} style={{left: 110}} />
			<div style={{position: 'absolute', left: 1000, top: 0, bottom: 110, width: 860, display: 'flex', flexDirection: 'column', justifyContent: 'center', fontFamily}}>
				<div style={{fontSize: 74, fontWeight: 800, color: '#fff', letterSpacing: -1.5, marginBottom: 30, textShadow: `0 0 34px ${accent}`}}>
					<Words text="Credits" />
				</div>
				{CREDIT_ROWS.map(([label, value], i) => (
					<Credit key={label} label={label} value={value} delay={6 + i * 6} />
				))}
				<Credit label="Source code (MIT)" value={REPO} delay={6 + CREDIT_ROWS.length * 6} />
				<div style={{fontSize: 28, fontWeight: 400, color: '#d8dae6', marginTop: 8, opacity: interpolate(frame, [40, 60], [0, 1], {extrapolateRight: 'clamp'})}}>
					© 2026 Per Hejndorf · Version {VERSION}, an early pre-release
				</div>
			</div>
			<AbsoluteFill style={{background: '#000', opacity: fade}} />
		</>
	);
};

// ---------------------------------------------------------------- timeline, in beats of the song (117.5 BPM)

const musicVolume = (end: number, fadeFrom: number) => (frame: number) =>
	Math.min(interpolate(frame, [0, 6], [0, 1], {extrapolateRight: 'clamp'}), interpolate(frame, [fadeFrom, end - 4], [1, 0], {extrapolateLeft: 'clamp', extrapolateRight: 'clamp'}));

/** The spoken lines whose clip is in public/voice; none until the clips are made. */
const voiced = () => {
	const files = new Set(getStaticFiles().map((f) => f.name));
	return NARRATION.map((line, i) => ({...line, file: voiceFile(i), words: line.text.split(/\s+/).length})).filter((line) => files.has(line.file));
};

/** The music under a voice: down to a third while a line is spoken (about 2.6 words a second). */
const duck = (lines: ReturnType<typeof voiced>) => (frame: number) => {
	let level = 1;
	for (const line of lines) {
		const start = b(line.beat);
		const end = start + Math.round((line.words / 2.6 + 0.6) * 30);
		level = Math.min(level, interpolate(frame, [start - 8, start, end, end + 12], [1, 0.32, 0.32, 1], {extrapolateLeft: 'clamp', extrapolateRight: 'clamp'}));
	}
	return level;
};

const Voice = ({lines}: {lines: ReturnType<typeof voiced>}) => (
	<>
		{lines.map((line) => (
			<Sequence key={line.file} from={b(line.beat)} layout="none">
				<Html5Audio src={staticFile(line.file)} />
			</Sequence>
		))}
	</>
);

export const Promo = () => {
	const lines = voiced();
	const music = musicVolume(TOTAL_FRAMES, b(688));
	const under = duck(lines);
	return (
		<AbsoluteFill style={{background: '#0a0c14'}}>
			<Html5Audio src={staticFile('music.mp3')} volume={(f) => music(f) * under(f)} />
			<Voice lines={lines} />
			<Stage />
			<Beats from={0} to={24}>
				<Files count={16} clearCaption={false} />
			</Beats>
			<Beats from={120} to={520}>
				<Files />
			</Beats>
			<Beats from={616} to={700}>
				<Files count={16} />
			</Beats>
			<Visualizer />

			<Beats from={0} to={8}><Logo /></Beats>
			<Beats from={8} to={16}><Hook /></Beats>
			<Beats from={16} to={24}><ThreeWords /></Beats>

			{/* The whole window first: what each part is, and which panel copies to which. */}
			<Beats from={24} to={88}><Tour /></Beats>
			<Beats from={88} to={120}><SourceTarget /></Beats>

			<Beats from={120} to={148}><TwoPanels /></Beats>
			<Beats from={148} to={180}><Copy /></Beats>
			<Beats from={180} to={212}><Viewer /></Beats>
			<Beats from={212} to={236}><Filter /></Beats>
			<Beats from={236} to={264}><Hotlist /></Beats>

			<Beats from={264} to={296}><Zip /></Beats>
			<Beats from={296} to={328}><Search /></Beats>
			<Beats from={328} to={360}><Compare /></Beats>
			<Beats from={360} to={392}><Sync /></Beats>

			<Beats from={392} to={436}><Commands /></Beats>
			<Beats from={436} to={468}><CommandLine /></Beats>
			<Beats from={468} to={496}><AtHome /></Beats>
			<Beats from={496} to={520}><Settings /></Beats>

			<Beats from={520} to={552}><Careful /></Beats>
			<Beats from={552} to={584}><Keyboard /></Beats>
			<Beats from={584} to={616}><Booklet /></Beats>

			<Beats from={616} to={640}><OpenSource /></Beats>
			<Beats from={640} to={664}><Finale /></Beats>
			<Beats from={664} to={700}><Credits /></Beats>
		</AbsoluteFill>
	);
};

// ---------------------------------------------------------------- the Short: portrait and under a minute

const PhoneHook = () => {
	const frame = useCurrentFrame();
	const {fps} = useVideoConfig();
	const icon = spring({frame, fps, config: {damping: 11, stiffness: 120}});
	const pulse = beatPulse(frame);
	return (
		<AbsoluteFill style={{alignItems: 'center', justifyContent: 'center', fontFamily, textAlign: 'center', paddingBottom: 240}}>
			<Img src={staticFile('icon.png')} style={{width: 230, height: 230, transform: `scale(${icon * (1 + pulse * 0.04)})`, filter: 'drop-shadow(0 30px 60px rgba(0,0,0,0.55))'}} />
			<div style={{fontSize: 96, fontWeight: 800, color: '#fff', letterSpacing: -2, marginTop: 30}}>
				<Words text={NAME} delay={6} step={5} />
			</div>
			<div style={{fontSize: 110, fontWeight: 800, lineHeight: 1.05, color: '#fff', letterSpacing: -3, width: 960, marginTop: 70}}>
				<Words text="Two folders, side by side." delay={beat(2)} step={3} />
				<br />
				<span style={{color: '#d8dae6'}}>
					<Words text="Every file one key away." delay={beat(4.5)} step={3} />
				</span>
			</div>
		</AbsoluteFill>
	);
};

/** The finale and the credits on one screen, because a Short has no time for both. */
const PhoneEnding = () => {
	const frame = useCurrentFrame();
	const {fps, durationInFrames} = useVideoConfig();
	const icon = spring({frame, fps, config: {damping: 11, stiffness: 120}});
	const pulse = beatPulse(frame);
	const fade = interpolate(frame, [durationInFrames - 16, durationInFrames - 2], [0, 1], {extrapolateLeft: 'clamp', extrapolateRight: 'clamp'});
	return (
		<>
			<div style={{position: 'absolute', left: 60, top: 170, width: 960, fontFamily}}>
				<div style={{display: 'flex', alignItems: 'center', gap: 30}}>
					<Img src={staticFile('icon.png')} style={{width: 130, height: 130, transform: `scale(${icon * (1 + pulse * 0.04)})`}} />
					<div style={{fontSize: 78, fontWeight: 800, color: '#fff', letterSpacing: -3, lineHeight: 1}}>
						<Words text={NAME} delay={3} step={3} />
					</div>
				</div>
				<div style={{fontSize: 64, fontWeight: 600, color: '#fff', margin: '26px 0 56px'}}>
					<Words text="Find. Copy. Done." delay={8} step={4} />
				</div>
				{CREDIT_ROWS.map(([label, value], i) => (
					<Credit key={label} label={label} value={value} delay={10 + i * 3} />
				))}
				<Credit label="Free and open source, MIT" value={REPO} delay={10 + CREDIT_ROWS.length * 3} />
				<div style={{fontSize: 32, fontWeight: 400, color: '#d8dae6', marginTop: 10, opacity: interpolate(frame, [24, 36], [0, 1], {extrapolateRight: 'clamp'})}}>
					© 2026 Per Hejndorf · {VERSION} · For Windows
				</div>
			</div>
			<AbsoluteFill style={{background: '#000', opacity: fade}} />
		</>
	);
};

export const PromoShort = () => (
	<AbsoluteFill style={{background: '#0a0c14'}}>
		<Html5Audio src={staticFile('music.mp3')} volume={musicVolume(SHORT_FRAMES, b(108))} />
		<Stage />
		<Beats from={0} to={14}>
			<Files count={16} clearCaption={false} />
		</Beats>
		<Beats from={14} to={96}>
			<Files />
		</Beats>
		<Visualizer />

		<Beats from={0} to={8}><PhoneHook /></Beats>
		<Beats from={8} to={14}><ThreeWords /></Beats>

		{/* A Short has to stay under a minute, so the panels, filter, most used folders, Windows, command line and keyboard scenes are left out. */}
		<Pace.Provider value={0.5}>
			<Beats from={14} to={28}><Copy /></Beats>
			<Beats from={28} to={40}><Viewer /></Beats>
			<Beats from={40} to={54}><Zip /></Beats>
			<Beats from={54} to={68}><Search /></Beats>
			<Beats from={68} to={82}><Compare /></Beats>
			<Beats from={82} to={96}><Sync /></Beats>
		</Pace.Provider>

		<Sequence from={b(96)} durationInFrames={SHORT_FRAMES - b(96)}><PhoneEnding /></Sequence>
	</AbsoluteFill>
);
