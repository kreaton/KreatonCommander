# VoiceCheckMix

Checks that the narration clips fit the timings in `narration.txt`, and can mix them into one narration track, on silence or over a background track.

Each line in `narration.txt` has a start time, and its clip is `public/voice/NN.mp3` (made by [GenerateNarration](../GenerateNarration/README.md)). A clip that plays longer than the time until the next line starts runs into that line. VoiceCheckMix reads the playing time of every clip and shows where that happens.

## Check

From the `video` folder:

```powershell
dotnet run --project tools/VoiceCheckMix
```

It prints one row per line:

```
 #  Start     Clip  Ends     Next       Room    Spare           Text
--  -------  ------  -------  -------  ------  -------  -------  ------------------------------
08  00:25.0    3.06  00:28.0  00:28.0    3.00    -0.06  OVERLAP  The path bar. Blue means acti…
```

- **Clip** is the playing time of the clip in seconds, and **Ends** is when it stops.
- **Next** is when the next line starts, and **Room** is the time the clip has.
- **Spare** is the silence left before the next line. When it is negative, the row says **OVERLAP** (in red), and a line under it says how far the clip runs into the next one.
- With `--gap`, a clip with less silence than that after it says **TIGHT** (in yellow).

The exit code is 1 when a clip overlaps or is missing, so it can be used in a script.

## Mix

```powershell
dotnet run --project tools/VoiceCheckMix -- --mix
```

This also writes `public/narration-mix.mp3`: every clip placed at its start time, with silence in the gaps. A clip that runs into the next line is cut off where that line starts. The cut is hard, with no fade, so it is better to fix an overlap by making the line shorter or moving the next one later.

### Over a background track

Give `--mix` a music file, and the clips are mixed over it instead of silence:

```powershell
dotnet run --project tools/VoiceCheckMix -- --mix public/music.mp3
```

The music is turned down under every clip and comes back up in the pauses, the same way the video does it (`duck()` in `src/Promo.tsx`):

- it goes down to 0.12 of its volume (`--duck`), starting 0.27 s before the clip starts,
- it stays down while the clip plays,
- and it comes back up over 0.5 s after the clip ends.

The voice is raised 1.8 times (`--boost`), because the ElevenLabs clips are about 10 dB quieter than the song. The track is as long as the music, or `--end` if that is given.

When the track is cut short at `--end`, the music fades out over the last 2 seconds (`--fade`) instead of stopping dead.

### Into the video

`npm run render:beta` renders the video without sound (`--muted`). `--video` puts the mixed track into it:

```powershell
dotnet run --project tools/VoiceCheckMix -- --mix public/music.mp3 --video out/kreatoncommander-beta-4k.mp4
```

This writes `out/kreatoncommander-beta-4k-narrated.mp4` (or `--video-out <file>`). The picture is copied as it is, without encoding it again, so this takes seconds. The sound is AAC, 192 kbit/s. The track is cut to the video's length, with the music fading out at the end, and the last narration clip is checked against that length too. The video file it reads is not changed.

The exact ffmpeg commands are saved next to the track as `.ps1` (by default `public/narration-mix.ps1`), to run again or change by hand.

ffmpeg does not have to be installed: the tool uses `--ffmpeg <path>` if given, then `ffmpeg.exe` on PATH, then the copy Remotion puts in `node_modules` (after `npm install`).

## Options

| Option | What it does |
| --- | --- |
| `--in <file>` | The narration to read. Default: `narration.txt` in the video folder. |
| `--voice <folder>` | Where the clips are. Default: `public/voice`. |
| `--gap <seconds>` | The least silence wanted between two clips. Less is marked TIGHT. Default: 0. |
| `--end <m:ss>` | When the video ends, so the last clip is checked too. With `--mix`, the track is padded or cut to this length; without it, the track ends with the last clip (or with the background track). |
| `--mix [background]` | Writes the mixed track. With a file, the clips are mixed over it with the music turned down under the voice; without, over silence. |
| `--out <file>` | Where the mixed track goes. Default: `public/narration-mix.mp3`. `.wav` and `.m4a` work too. |
| `--duck <0..1>` | How far the background goes down under the voice. Default: 0.12, as in the video. |
| `--boost <x>` | How much the voice is raised over a background. Default: 1.8, as in the video. |
| `--fade <seconds>` | How long the music fades out when the track is cut at `--end`. Default: 2. 0 turns it off. |
| `--video <file>` | Puts the mixed track into this video as its sound. Implies `--mix`; `--end` becomes the video's length unless given. |
| `--video-out <file>` | Where the video with sound goes. Default: the same name with `-narrated`. |
| `--ffmpeg <path>` | The ffmpeg to use for `--mix`. |

The clip lengths are read from the MP3 frames themselves, without any audio library. They can be about 0.03 s shorter than what Windows shows, because the header frame at the start of the file holds no sound and is not counted.
