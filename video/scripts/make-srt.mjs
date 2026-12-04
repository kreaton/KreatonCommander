// Writes narration.srt (the spoken lines with their times) and narration.txt (one line per clip, numbered like
// the voice files) from a narration file.
//   node scripts/make-srt.mjs                      the silent beta video: src/beta/narration.json, times in seconds ("at")
//   node scripts/make-srt.mjs src/narration.json   the music video: times in beats of the song ("beat")
import {readFileSync, writeFileSync} from 'node:fs';
import {dirname, join, resolve} from 'node:path';
import {fileURLToPath} from 'node:url';

const root = join(dirname(fileURLToPath(import.meta.url)), '..');
const source = resolve(root, process.argv[2] ?? join('src', 'beta', 'narration.json'));
const beat = JSON.parse(readFileSync(join(root, 'src', 'beat.json'), 'utf8'));
const lines = JSON.parse(readFileSync(source, 'utf8'));
const at = (line) => (line.at ?? beat.firstBeat + (line.beat * 60) / beat.bpm);

// About 2.6 words a second, the pace of a calm narrator, and never into the next line.
const WORDS_PER_SECOND = 2.6;
const AI_NOTE = '[Text generated with AI]';
const stamp = (s) => {
	const ms = Math.round(s * 1000);
	const p = (n, w = 2) => String(n).padStart(w, '0');
	return `${p(Math.floor(ms / 3600000))}:${p(Math.floor(ms / 60000) % 60)}:${p(Math.floor(ms / 1000) % 60)},${p(ms % 1000, 3)}`;
};

const srt = [];
const txt = [];
lines.forEach((line, i) => {
	const start = at(line);
	const words = line.text.split(/\s+/).length;
	const next = i + 1 < lines.length ? at(lines[i + 1]) - 0.15 : start + 10;
	const end = Math.min(start + words / WORDS_PER_SECOND + 0.5, next);
	if (start + words / WORDS_PER_SECOND > next) console.warn(`Line ${i + 1} may be too long for its ${(next - start).toFixed(1)} s: ${line.text}`);
	// The first subtitle says the text is AI-generated. It goes in the .srt only, never in the .txt the voice reads.
	srt.push(`${i + 1}\n${stamp(start)} --> ${stamp(end)}\n${line.text}${i === 0 ? `\n${AI_NOTE}` : ''}\n`);
	txt.push(`${String(i + 1).padStart(2, '0')}\t${stamp(start).slice(3, 8)}\t${line.text}`);
});
writeFileSync(join(root, 'narration.srt'), srt.join('\n'), 'utf8');
writeFileSync(join(root, 'narration.txt'), txt.join('\n') + '\n', 'utf8');
console.log(`${lines.length} lines from ${source} written to narration.srt and narration.txt`);
