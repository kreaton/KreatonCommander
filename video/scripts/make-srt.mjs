// Writes narration.srt (the spoken lines with their times) and narration.txt (one line per clip, numbered like
// the voice files) from src/narration.json and the beat of the song.  Usage: node scripts/make-srt.mjs
import {readFileSync, writeFileSync} from 'node:fs';
import {dirname, join} from 'node:path';
import {fileURLToPath} from 'node:url';

const root = join(dirname(fileURLToPath(import.meta.url)), '..');
const beat = JSON.parse(readFileSync(join(root, 'src', 'beat.json'), 'utf8'));
const lines = JSON.parse(readFileSync(join(root, 'src', 'narration.json'), 'utf8'));
const at = (n) => beat.firstBeat + (n * 60) / beat.bpm;

// About 2.6 words a second, the pace of a calm narrator, and never into the next line.
const WORDS_PER_SECOND = 2.6;
const stamp = (s) => {
	const ms = Math.round(s * 1000);
	const p = (n, w = 2) => String(n).padStart(w, '0');
	return `${p(Math.floor(ms / 3600000))}:${p(Math.floor(ms / 60000) % 60)}:${p(Math.floor(ms / 1000) % 60)},${p(ms % 1000, 3)}`;
};

const srt = [];
const txt = [];
lines.forEach((line, i) => {
	const start = at(line.beat);
	const words = line.text.split(/\s+/).length;
	const next = i + 1 < lines.length ? at(lines[i + 1].beat) - 0.15 : start + 10;
	const end = Math.min(start + words / WORDS_PER_SECOND + 0.5, next);
	if (start + words / WORDS_PER_SECOND > next) console.warn(`Line ${i + 1} may be too long for its ${(next - start).toFixed(1)} s: ${line.text}`);
	srt.push(`${i + 1}\n${stamp(start)} --> ${stamp(end)}\n${line.text}\n`);
	txt.push(`${String(i + 1).padStart(2, '0')}\t${stamp(start).slice(3, 8)}\t${line.text}`);
});
writeFileSync(join(root, 'narration.srt'), srt.join('\n'), 'utf8');
writeFileSync(join(root, 'narration.txt'), txt.join('\n') + '\n', 'utf8');
console.log(`${lines.length} lines written to narration.srt and narration.txt`);
