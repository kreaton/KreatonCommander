import {getAudioDurationInSeconds} from '@remotion/media-utils';
import {getStaticFiles, staticFile} from 'remotion';
import lines from './narration.json';

/**
 * The spoken lines of the landscape video, each starting on a beat of the song.
 * scripts/make-srt.mjs turns them into narration.srt. A voice clip saved as public/voice/01.mp3, 02.mp3 …
 * (one per line, in this order) is played from its line's beat, with the music turned down under the voice.
 */
export const NARRATION: {beat: number; text: string}[] = lines;

export const voiceFile = (index: number) => `voice/${String(index + 1).padStart(2, '0')}.mp3`;

export type VoiceLine = {beat: number; file: string; seconds: number};

/** The lines that have a clip in public/voice, with the clip's length; none until the clips are made. */
export const loadVoice = async (): Promise<VoiceLine[]> => {
	const files = new Set(getStaticFiles().map((f) => f.name));
	const found = NARRATION.map((line, i) => ({beat: line.beat, file: voiceFile(i)})).filter((line) => files.has(line.file));
	return Promise.all(found.map(async (line) => ({...line, seconds: await getAudioDurationInSeconds(staticFile(line.file))})));
};
