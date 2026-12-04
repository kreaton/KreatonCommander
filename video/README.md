# Kreaton Commander promo videos

Introductions to Kreaton Commander, made with [Remotion](https://www.remotion.dev/) the same way as the Image Lightbox and Audiofile Player promos. All are 4K for YouTube:

| Composition | Format | Length | Sound | File |
|---|---|---|---|---|
| `Beta` | Landscape, 3840×2160 | 5:32 | None | `out/kreatoncommander-beta-4k.mp4` |
| `BetaShort` | Portrait, 2160×3840, for YouTube Shorts | 58 s | None | `out/kreatoncommander-beta-short-4k.mp4` |
| `Promo` | Landscape, 3840×2160 | 358 s | Music, voice | `out/kreatoncommander-promo-4k.mp4`, on YouTube at https://youtu.be/DjgbKSL25FI |
| `PromoShort` | Portrait, 2160×3840 | 58 s | Music | `out/kreatoncommander-short-4k.mp4` |

## The beta video

`Beta` and `BetaShort` (`src/beta/Beta.tsx`) show version 0.0.21-beta. They are silent: no music, no voice, and no audio track (`--muted`), so sound can be added later in any editor. They are timed in seconds, not in beats.

`Beta` opens with the name, a *beta* badge and *Find. Copy. Done.*, then explains the whole window part by part, and source and target. Then come copying, the viewer, the filter, the most used folders, F12 and the eight buttons, the command line, dropping a link from a web browser (new in the beta), zip files, Search, Compare, Synchronize, Windows integration, *careful with your files*, Settings, the keys and the user guide. It ends with the open-source note, the title and the credits.

`BetaShort` stays under a minute: copying, F12, the link drop, zip files, Search and Synchronize, at about twice the pace (the `Pace` context in `Beta.tsx`).

```bash
npm run render:beta
```

```bash
npm run render:beta-short
```

`src/beta/narration.json` holds lines a narrator can read over the beta video, each with its time in seconds (`at`). `node scripts/make-srt.mjs` turns them into `narration.srt` and `narration.txt` (see below).

## The music video

The landscape video is cut to the music: every cut lands on a beat of the song (117.5 BPM), and it ends with the song, just under six minutes in. Most scenes are 24 to 32 beats long. It opens with the name and *Find. Copy. Done.*, then shows:

1. a tour of the whole window: a spotlight moves over each part (menu, tabs, drives, path bar, files, status line, command line, the eight buttons, version) and explains it;
2. source and target: which panel copies to which;
3. the two panels and their tabs;
4. marking and copying with F5;
5. the F3 viewer (Markdown and pictures);
6. the Ctrl+F filter;
7. the most used folders (Ctrl+D);
8. zip files and Pack;
9. Search with the advanced options;
10. Compare;
11. Synchronize;
12. F12, the command finder, and the eight numbered buttons;
13. the command line, with file names and paths;
14. the Windows right-click menu and the Network menu;
15. Settings;
16. how it is careful with your files;
17. the main keys;
18. the illustrated user guide.

It ends with the open-source note, the title and the credits.

The Short stays under 60 seconds, because YouTube blocks a Short of over a minute if the music gets a copyright claim. To give its scenes time to be read, it keeps only copying, the viewer, zip files, Search, Compare and Synchronize. It plays those scenes at twice the pace of the long video (the `Pace` context in `Promo.tsx`).

`youtube-description.txt` and `youtube-short-description.txt` hold a title and a description for each music video, ready to paste into YouTube. The chapter times in the long one match the scenes. `youtube-thumbnail.jpg` (1920×1080) is the thumbnail, cut to 16:9 from `StartImage.png`, a frame of the opening title.

## Narration and subtitles

`src/beta/narration.json` holds the lines for the beta video, with times in seconds. `src/narration.json` holds the music video's lines, each starting on a beat of the song. Run this after changing one of them:

```bash
node scripts/make-srt.mjs
```

```bash
node scripts/make-srt.mjs src/narration.json
```

Without an argument it reads the beta lines.

It writes `narration.srt`, which is ready to upload to YouTube as subtitles, and `narration.txt`, which has one numbered line per clip, for a text-to-speech tool. It warns about a line that is too long for the time before the next one. The first subtitle gets a second line, `[Text generated with AI]`, in the `.srt` only; GenerateNarration skips a line in square brackets, so it is never spoken.

`narration-da.srt`, `-de`, `-fr`, `-pl`, `-es`, `-pt`, `-ja` and `-id` are the beta narration in Danish, German, French, Polish, Spanish, Brazilian Portuguese, Japanese and Indonesian, translated by hand on the same timings as `narration.srt`, each with the AI note in its own language. The script does not write them, so a change to the English lines or times has to be made in them too.

To add a voice, make one clip per line and save them as `public/voice/01.mp3`, `02.mp3` and so on, in the order of `narration.txt`, then render again. GenerateNarration makes them with the ElevenLabs API. It is its own app now, in `WindowsCLI\GenerateNarration` next to this repository ([kreaton/GenerateNarration](https://github.com/kreaton/GenerateNarration), with its README); the commands below run it from this folder. It takes your API key from `--key <key>` or, without that, from the `ELEVENLABS_API_KEY` environment variable, so the key never goes into the repository. `--key` wins when both are there.

```powershell
$env:ELEVENLABS_API_KEY = '<your key>'
```

```powershell
dotnet run --project ..\..\..\WindowsCLI\GenerateNarration -- --voice lily
```

Or give the key on the command line:

```powershell
dotnet run --project ..\..\..\WindowsCLI\GenerateNarration -- --key <your key> --voice lily
```

The voice is `lily` (the default), `sarah` or `rachel`, or any ElevenLabs voice ID. `--in narration.srt` reads the SRT file instead. Clips that are already there are skipped. `--only 4,7-9` remakes just those lines, and `--overwrite` remakes all of them. `--dry-run` lists what it would send, without calling the API. Each request includes the lines before and after, so the tone stays the same from clip to clip. Each clip starts on its line's beat. The voice is raised (`VOICE_VOLUME` in `src/Promo.tsx`) and the music is turned down to an eighth for as long as the clip plays (its length is read when the render starts, in `calculateMetadata` in `src/Root.tsx`). Without clips, the video is music only. The clips stay out of the repository, like the music; after changing a line's wording, make that clip again with `--only`.

VoiceCheckMix ([kreaton/VoiceCheckMix](https://github.com/kreaton/VoiceCheckMix), in `WindowsCLI\VoiceCheckMix`) checks that no clip runs into the next line, and with `--mix` writes all the clips as one track to `public/narration-mix.mp3`, on silence or, with `--mix public/music.mp3`, over the music turned down under the voice like in the video; see its README.

```powershell
dotnet run --project ..\..\..\WindowsCLI\VoiceCheckMix
```

The beta video is rendered without sound (`npm run render:beta`). This mixes the narration over the music and puts it into the video as `out/kreatoncommander-beta-4k-narrated.mp4`:

```powershell
dotnet run --project ..\..\..\WindowsCLI\VoiceCheckMix -- --mix public/music.mp3 --video out/kreatoncommander-beta-4k.mp4
```

## Setup

The music isn't in the repository. Copy `Organized_Flow_1.mp3` (made with ElevenLabs) to `public/music.mp3`.

```bash
npm install
```

## Preview and render

```bash
npm run studio
```

```bash
npm run render
```

That renders both music videos. `npm run render:landscape` and `npm run render:short` render one each, and `npm run render:beta` and `npm run render:beta-short` the silent beta videos. `remotion.config.ts` has Chrome draw the frames on the GPU (ANGLE). Without a usable GPU, remove that line.

To check a render without watching it, `python scripts/frames.py <video> <folder> <beat> …` saves one frame per beat and puts them on contact sheets.

Remotion is 4.0.547. Remotion has its own license: it's free for individuals and for companies of up to three people.

## Files

| Path | Contents |
|---|---|
| `src/beta/Beta.tsx` | The beta video's scenes and timeline, in seconds. |
| `src/beta/narration.json` | Lines to read over the beta video, with their times. |
| `src/Promo.tsx` | The music video's scenes and timeline, which is the place to change wording or timing. |
| `src/parts.tsx` | Background, music visualizer, rising file and folder icons, app window with camera, captions and key caps. |
| `src/tour.tsx` | The tour of the whole window, source and target, *careful with your files*, and the user-guide pages. |
| `src/narration.json`, `src/narration.ts` | The spoken lines and their beats, and the voice clips' file names. |
| `src/timing.ts` | Converts beats of the song to frames. |
| `src/beat.json` | Tempo and first beat, written by `scripts/analyze-beat.mjs`. Run that script again if you change the music. |
| `src/shots.json` | The pixel size of each screenshot. |
| `public/app/` | Screenshots of the real app, version 0.0.21-beta, and three pages of the user guide (pages 1, 15 and 37 of the PDF). |
| `scripts/` | The scripts that made the demo folders and the screenshots. |

## About the screenshots

They show a debug build of the app, version 0.0.21-beta, in a 1440×960 window with the file lists at 11 pt. It is browsing demo folders at `P:\` (a `subst` drive). Dialogs and separate windows such as Search, the viewer, Compare and Synchronize are captured at their own size.

To retake them:

1. Back up `%AppData%\KreatonCommander\settings.json`.
2. Build the demo folders and map them to P:.

   ```powershell
   python scripts/make-demo.py <root> <repository>
   ```

   ```powershell
   subst P: <root>
   ```

3. Build the app with the version you want to show.

   ```powershell
   dotnet build ..\KreatonCommander.slnx -p:BuildNumber=21
   ```

4. Start it with the demo layout. Run this with PowerShell 7.

   ```powershell
   pwsh scripts/restart.ps1
   ```

5. Take all the shots. Run this with Windows PowerShell 5.1. It takes about three minutes; leave the mouse and keyboard alone meanwhile.

   ```powershell
   powershell -File scripts/take-shots.ps1
   ```

   For one shot, drive the app with `scripts/shot.ps1` (keys) and `scripts/ui.ps1` (dialog fields).
6. Convert the PNGs in `shots/` to `public/app/*.jpg`, and update `src/shots.json`. The three guide pages come from `../booklet/Guide to Kreaton Commander.pdf`, 991×1406.
7. Restore your settings and run `subst P: /D`.

The drive list was left out on purpose, because it shows the real drives of the PC it runs on.

## Credits

- Music (music video only): Organized Flow, made with ElevenLabs
- Font: Bricolage Grotesque (SIL Open Font License), through `@remotion/google-fonts`
- App credits are the ones on the app's About card
