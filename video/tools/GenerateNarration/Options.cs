// Makes one ElevenLabs voice clip per narration line, saved as public/voice/01.mp3, 02.mp3 ... for the video.
// It reads narration.txt or narration.srt (both written by scripts/make-srt.mjs).
// The API key comes from --key or, without it, the ELEVENLABS_API_KEY environment variable – never from a file in the repository.
//
//   dotnet run -- [--key <api key>] [--voice lily|sarah|rachel|<voice id>] [--in ../../narration.txt] [--out ../../public/voice]
//                 [--only 3,7-9] [--force] [--context previous|both|none] [--model eleven_multilingual_v2] [--dry-run]
//
// Clips that are already there are skipped, unless --force is given or --only names them.
using System.Globalization;

record Options(string? Key, string Voice, string Input, string Output, string Model, HashSet<int>? Only, bool Force, string Context, bool DryRun)
{
    public static Options? Parse(string[] args, string video)
    {
        string? key = null;
        string voice = "lily", input = Path.Combine(video, "narration.txt"), output = Path.Combine(video, "public", "voice"), model = "eleven_multilingual_v2", context = "previous";
        HashSet<int>? only = null;
        bool force = false, dry = false;
        for (var i = 0; i < args.Length; i++)
        {
            if (Value(args[i]) && (i + 1 >= args.Length || args[i + 1].StartsWith("--")))
            {
                Console.Error.WriteLine($"{args[i]} needs a value.");
                return null;
            }
            string Next() => args[++i];
            switch (args[i].ToLowerInvariant())
            {
                case "--key": key = Next(); break;
                case "--voice": voice = Next(); break;
                case "--in": input = Path.GetFullPath(Next()); break;
                case "--out": output = Path.GetFullPath(Next()); break;
                case "--model": model = Next(); break;
                case "--only": only = ParseNumbers(Next()); break;
                case "--force": force = true; break;
                case "--context":
                    context = Next().ToLowerInvariant();
                    if (context is not ("previous" or "both" or "none"))
                    {
                        Console.Error.WriteLine("--context must be previous, both or none.");
                        return null;
                    }
                    break;
                case "--dry-run": dry = true; break;
                default:
                    Console.Error.WriteLine($"Unknown option {args[i]}. Options: --key <api key>, --voice lily|sarah|rachel|<id>, --in, --out, --only 3,7-9, --force, --context previous|both|none, --model, --dry-run");
                    return null;
            }
        }
        if (!File.Exists(input))
        {
            Console.Error.WriteLine($"Can't find {input}. Run node scripts/make-srt.mjs in the video folder first.");
            return null;
        }
        return new Options(key, voice, input, output, model, only, force, context, dry);
    }

    static bool Value(string option) => option.ToLowerInvariant() is "--key" or "--voice" or "--in" or "--out" or "--model" or "--only" or "--context";

    static HashSet<int> ParseNumbers(string list)
    {
        var set = new HashSet<int>();
        foreach (var part in list.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var ends = part.Split('-');
            int a = int.Parse(ends[0], CultureInfo.InvariantCulture), b = int.Parse(ends[^1], CultureInfo.InvariantCulture);
            for (var n = a; n <= b; n++) set.Add(n);
        }
        return set;
    }
}
