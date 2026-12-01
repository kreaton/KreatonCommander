import lines from './narration.json';

/**
 * The spoken lines of the landscape video, each starting on a beat of the song.
 * scripts/make-srt.mjs turns them into narration.srt. A voice clip saved as public/voice/01.mp3, 02.mp3 …
 * (one per line, in this order) is played from its line's beat, with the music turned down under the voice.
 */
export const NARRATION: {beat: number; text: string}[] = lines;

export const voiceFile = (index: number) => `voice/${String(index + 1).padStart(2, '0')}.mp3`;
