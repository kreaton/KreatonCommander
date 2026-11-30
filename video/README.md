# Kreaton Commander promo video

Two introductions to Kreaton Commander, made with [Remotion](https://www.remotion.dev/) the same way as the Image Lightbox and Audiofile Player promos. Both are 4K for YouTube:

| Composition | Format | Length | File |
|---|---|---|---|
| `Promo` | Landscape, 3840×2160 | 127 s | `out/kreatoncommander-promo-4k.mp4`, on YouTube at https://youtu.be/u2ouOSCWL3I |
| `PromoShort` | Portrait, 2160×3840, for YouTube Shorts | 58 s | `out/kreatoncommander-short-4k.mp4` |

The landscape video is cut to the music: every cut lands on a beat of the song (117.5 BPM), and most scenes are 12 or 16 beats long. It opens with the name and *Find. Copy. Done.*, then shows:

1. the two panels and their tabs;
2. marking and copying with F5;
3. the F3 viewer (Markdown and pictures);
4. the Ctrl+F filter;
5. the most used folders (Ctrl+D);
6. zip files and Pack;
7. Search with the advanced options;
8. Compare;
9. Synchronize;
10. the Windows right-click menu and the Network menu;
11. the command line and Settings;
12. the main keys.

It ends with the open-source note, the title and the credits.

The Short stays under 60 seconds, because YouTube blocks a Short of over a minute if the music gets a copyright claim. To give its scenes time to be read, it keeps only copying, the viewer, zip files, Search, Compare and Synchronize.

`youtube-description.txt` and `youtube-short-description.txt` hold a title and a description for each video, ready to paste into YouTube. The chapter times in the long one match the scenes. `youtube-thumbnail.jpg` (1920×1080) is the thumbnail, cut to 16:9 from `StartImage.png`, a frame of the opening title.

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
| `src/timing.ts` | Converts beats of the song to frames. |
| `src/beat.json` | Tempo and first beat, written by `scripts/analyze-beat.mjs`. Run that script again if you change the music. |
| `src/shots.json` | The pixel size of each screenshot. |
| `public/app/` | Screenshots of the real app, version 0.0.11-alfa. |
| `scripts/` | The scripts that made the demo folders and the screenshots. |

## About the screenshots

They show a debug build of the app, version 0.0.11-alfa, in a 1440×960 window with the file lists at 11 pt. It is browsing demo folders at `P:\` (a `subst` drive). Dialogs and separate windows such as Search, the viewer, Compare and Synchronize are captured at their own size.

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
   dotnet build ..\KreatonCommander.slnx -p:BuildNumber=11
   ```

4. Start it with the demo layout. Run this with PowerShell 7.

   ```powershell
   pwsh scripts/restart.ps1
   ```

5. Drive it and capture it. Run this with Windows PowerShell 5.1.

   ```powershell
   powershell -File scripts/shot.ps1 -Keys "{F5}" -Out copy-dialog.png
   ```

   For dialog fields, use `scripts/ui.ps1`.
6. Convert the PNGs in `shots/` to `public/app/*.jpg`, and update `src/shots.json`.
7. Restore your settings and run `subst P: /D`.

The drive list was left out on purpose, because it shows the real drives of the PC it runs on.

## Credits

- Music: Organized Flow, made with ElevenLabs
- Font: Bricolage Grotesque (SIL Open Font License), through `@remotion/google-fonts`
- App credits are the ones on the app's About card
