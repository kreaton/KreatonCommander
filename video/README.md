# Kreaton Commander promo video

Two introductions to Kreaton Commander, made with [Remotion](https://www.remotion.dev/) the same way as the Image Lightbox and Audiofile Player promos. Both are 4K for YouTube:

| Composition | Format | Length | File |
|---|---|---|---|
| `Promo` | Landscape, 3840×2160 | 358 s | `out/kreatoncommander-promo-4k.mp4` (the 127 s first version is on YouTube at https://youtu.be/u2ouOSCWL3I) |
| `PromoShort` | Portrait, 2160×3840, for YouTube Shorts | 58 s | `out/kreatoncommander-short-4k.mp4` |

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

`youtube-description.txt` and `youtube-short-description.txt` hold a title and a description for each video, ready to paste into YouTube. The chapter times in the long one match the scenes. `youtube-thumbnail.jpg` (1920×1080) is the thumbnail, cut to 16:9 from `StartImage.png`, a frame of the opening title.

## Narration and subtitles

`src/narration.json` holds the spoken lines, each starting on a beat of the song. Run this after changing it:

```bash
node scripts/make-srt.mjs
```

It writes `narration.srt`, which is ready to upload to YouTube as subtitles, and `narration.txt`, which has one numbered line per clip, for a text-to-speech tool. It warns about a line that is too long for the time before the next one.

To add a voice, make one clip per line and save them as `public/voice/01.mp3`, `02.mp3` and so on, in the order of `narration.txt`, then render again. `tools/NarrationVoice` makes them with the ElevenLabs API. It takes your API key from `--key <key>` or, without that, from the `ELEVENLABS_API_KEY` environment variable, so the key never goes into the repository. `--key` wins when both are there.

```powershell
$env:ELEVENLABS_API_KEY = '<your key>'
```

```powershell
dotnet run --project tools/NarrationVoice -- --voice lily
```

Or give the key on the command line:

```powershell
dotnet run --project tools/NarrationVoice -- --key <your key> --voice lily
```

The voice is `lily` (the default), `sarah` or `rachel`, or any ElevenLabs voice ID. `--in narration.srt` reads the SRT file instead. Clips that are already there are skipped. `--only 4,7-9` remakes just those lines, and `--force` remakes all of them. `--dry-run` lists what it would send, without calling the API. Each request includes the lines before and after, so the tone stays the same from clip to clip. Each clip starts on its line's beat. The voice is raised (`VOICE_VOLUME` in `src/Promo.tsx`) and the music is turned down to an eighth for as long as the clip plays (its length is read when the render starts, in `calculateMetadata` in `src/Root.tsx`). Without clips, the video is music only. The clips stay out of the repository, like the music; after changing a line's wording, make that clip again with `--only`.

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

That renders both videos. `npm run render:landscape` and `npm run render:short` render one each. `remotion.config.ts` has Chrome draw the frames on the GPU (ANGLE). Without a usable GPU, remove that line.

To check a render without watching it, `python scripts/frames.py <video> <folder> <beat> …` saves one frame per beat and puts them on contact sheets.

Remotion is 4.0.547. Remotion has its own license: it's free for individuals and for companies of up to three people.

## Files

| Path | Contents |
|---|---|
| `src/Promo.tsx` | The scenes and the timeline, which is the place to change wording or timing. |
| `src/parts.tsx` | Background, music visualizer, rising file and folder icons, app window with camera, captions and key caps. |
| `src/tour.tsx` | The tour of the whole window, source and target, *careful with your files*, and the user-guide pages. |
| `src/narration.json`, `src/narration.ts` | The spoken lines and their beats, and the voice clips' file names. |
| `src/timing.ts` | Converts beats of the song to frames. |
| `src/beat.json` | Tempo and first beat, written by `scripts/analyze-beat.mjs`. Run that script again if you change the music. |
| `src/shots.json` | The pixel size of each screenshot. |
| `public/app/` | Screenshots of the real app, version 0.0.15-alfa, and three pages of the user guide. |
| `scripts/` | The scripts that made the demo folders and the screenshots. |

## About the screenshots

They show a debug build of the app, version 0.0.15-alfa, in a 1440×960 window with the file lists at 11 pt. It is browsing demo folders at `P:\` (a `subst` drive). Dialogs and separate windows such as Search, the viewer, Compare and Synchronize are captured at their own size.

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
   dotnet build ..\KreatonCommander.slnx -p:BuildNumber=15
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
6. Convert the PNGs in `shots/` to `public/app/*.jpg`, and update `src/shots.json`.
7. Restore your settings and run `subst P: /D`.

The drive list was left out on purpose, because it shows the real drives of the PC it runs on.

## Credits

- Music: Organized Flow, made with ElevenLabs
- Font: Bricolage Grotesque (SIL Open Font License), through `@remotion/google-fonts`
- App credits are the ones on the app's About card
