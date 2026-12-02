# GenerateNarration

Makes the narration clips for the promo video with ElevenLabs text to speech. It makes one clip per line of `narration.txt` and saves them as `public/voice/01.mp3`, `02.mp3` and so on. The video picks them up the next time it is rendered.

`narration.txt` is written by `node scripts/make-srt.mjs` from `src/narration.json`; see the video's [README](../../README.md).

## API key

The tool takes your ElevenLabs API key from `--key <key>` or, without that, from the `ELEVENLABS_API_KEY` environment variable. `--key` wins when both are there. Never put the key in a file in the repository.

```powershell
$env:ELEVENLABS_API_KEY = '<your key>'
```

## Run

From the `video` folder:

```powershell
dotnet run --project tools/GenerateNarration -- --voice lily
```

Or with the key on the command line:

```powershell
dotnet run --project tools/GenerateNarration -- --key <your key> --voice lily
```

Clips that are already there are skipped, so a run that stopped part way can be run again to finish it.

## Options

| Option | What it does |
| --- | --- |
| `--key <key>` | The ElevenLabs API key. Without it, `ELEVENLABS_API_KEY` is used. |
| `--voice <name or id>` | `lily` (the default, warm and British), `sarah` (clear, soft-spoken) or `rachel` (bright, American), or any ElevenLabs voice ID. |
| `--in <file>` | The narration to read. Default: `narration.txt` in the video folder. An `.srt` file works too. |
| `--out <folder>` | Where the clips go. Default: `public/voice`. |
| `--only 4,7-9` | Makes just these lines, whether their clips exist or not. |
| `--force` | Makes every clip again, replacing the ones that are there. Without it, existing clips are never overwritten. |
| `--context <mode>` | Which neighbouring lines are sent with each line to keep the tone even: `previous` (the default), `both`, or `none`. |
| `--model <id>` | The ElevenLabs model. Default: `eleven_multilingual_v2`. |
| `--dry-run` | Lists what would be sent, and how many characters, without calling the API. |

Each request includes the line before it, so the tone stays the same from clip to clip. The line after it is left out by default, because ElevenLabs sometimes reads the first words of `next_text` aloud at the end of the clip; `--context both` sends it anyway. If a clip still runs on, make it again with `--only <number>` (or `--context none`), and check that the line ends with a full stop or other punctuation. After changing the wording of a line, make that clip again with `--only <number>`.

The clips stay out of the repository. Check that they fit their time slots with [VoiceCheckMix](../VoiceCheckMix/README.md).
