// Makes one ElevenLabs voice clip per narration line, saved as public/voice/01.mp3, 02.mp3 ... for the video.
// It reads narration.txt or narration.srt (both written by scripts/make-srt.mjs).
// The API key comes from --key or, without it, the ELEVENLABS_API_KEY environment variable – never from a file in the repository.
//
//   dotnet run -- [--key <api key>] [--voice lily|sarah|rachel|<voice id>] [--in ../../narration.txt] [--out ../../public/voice]
//                 [--only 3,7-9] [--force] [--model eleven_multilingual_v2] [--dry-run]
//
// Clips that are already there are skipped, unless --force or --only names them.
using System.Globalization;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

var voices = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
{
    ["lily"] = "pFZP5JQG7iQjIQuC4Bku",   // warm, soft, British
    ["sarah"] = "EXAVITQu4vr4xnSDxMaL",  // young, clear, soft-spoken
    ["sara"] = "EXAVITQu4vr4xnSDxMaL",
    ["rachel"] = "21m00Tcm4TlvDq8ikWAM", // bright, clear, American
};

var video = FindVideoFolder();
var options = Options.Parse(args, video);
if (options == null) return 1;

var voiceId = voices.TryGetValue(options.Voice, out var id) ? id : options.Voice;
var lines = Narration.Read(options.Input);
if (lines.Count == 0)
{
    Console.Error.WriteLine($"No lines found in {options.Input}");
    return 1;
}

var todo = lines
    .Where(l => options.Only == null ? options.Force || !File.Exists(ClipPath(l)) : options.Only.Contains(l.Number))
    .ToList();

Console.WriteLine($"{lines.Count} lines in {Path.GetFileName(options.Input)}, {todo.Count} to make, voice {options.Voice} ({voiceId}), model {options.Model}");
Console.WriteLine($"Clips go to {options.Output}");
if (todo.Count == 0) { Console.WriteLine("Nothing to do. Use --force to make them all again."); return 0; }

if (options.DryRun)
{
    Console.WriteLine("DRY RUN (--dry-run): nothing is sent to ElevenLabs and no clips are made.");
    foreach (var l in todo) Console.WriteLine($"  {l.Number:D2}  {l.Text}");
    Console.WriteLine($"{todo.Sum(l => l.Text.Length)} characters would be sent. Leave out --dry-run to make the clips.");
    return 0;
}

var key = options.Key ?? Environment.GetEnvironmentVariable("ELEVENLABS_API_KEY");
if (string.IsNullOrWhiteSpace(key))
{
    Console.Error.WriteLine("Give your ElevenLabs API key with --key <key>, or set ELEVENLABS_API_KEY first, for example:");
    Console.Error.WriteLine("  $env:ELEVENLABS_API_KEY = '<your key>'");
    return 1;
}

Directory.CreateDirectory(options.Output);
using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(2) };
http.DefaultRequestHeaders.Add("xi-api-key", key);
http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("audio/mpeg"));

var failed = 0;
foreach (var line in todo)
{
    Console.Write($"  {line.Number:D2}  {line.Text} ... ");
    // The lines around this one help the voice keep one tone through the whole video.
    var index = lines.IndexOf(line);
    var payload = new
    {
        text = line.Text,
        model_id = options.Model,
        previous_text = index > 0 ? lines[index - 1].Text : null,
        next_text = index + 1 < lines.Count ? lines[index + 1].Text : null,
        voice_settings = new { stability = 0.5, similarity_boost = 0.75, style = 0.0, use_speaker_boost = true },
    };
    var json = JsonSerializer.Serialize(payload, new JsonSerializerOptions { DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull });
    try
    {
        using var content = new StringContent(json, Encoding.UTF8, "application/json");
        using var response = await http.PostAsync($"https://api.elevenlabs.io/v1/text-to-speech/{voiceId}?output_format=mp3_44100_128", content);
        if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            // A wrong key fails every line the same way, so stop at the first one.
            Console.WriteLine("failed");
            Console.Error.WriteLine($"ElevenLabs refused the API key: {await response.Content.ReadAsStringAsync()}");
            Console.Error.WriteLine(options.Key != null ? "Check the key given with --key." : "Check ELEVENLABS_API_KEY, or give the key with --key.");
            return 1;
        }
        if (!response.IsSuccessStatusCode)
            throw new Exception($"{(int)response.StatusCode} {response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
        var bytes = await response.Content.ReadAsByteArrayAsync();
        await File.WriteAllBytesAsync(ClipPath(line), bytes);
        Console.WriteLine($"{bytes.Length / 1024} KB");
    }
    catch (Exception ex)
    {
        failed++;
        Console.WriteLine("failed");
        Console.Error.WriteLine($"      {ex.Message}");
    }
    await Task.Delay(300);
}

Console.WriteLine(failed == 0
    ? "Done. Render the video again (npm run render:landscape) to hear the voice."
    : $"{failed} line(s) failed; run again to retry them, the finished ones are skipped.");
return failed == 0 ? 0 : 1;

string ClipPath(Line l) => Path.Combine(options.Output, $"{l.Number:D2}.mp3");

// The video folder: the one with narration.json under src, looking up from here and from the program.
static string FindVideoFolder()
{
    foreach (var start in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
        for (var d = new DirectoryInfo(start); d != null; d = d.Parent)
            if (File.Exists(Path.Combine(d.FullName, "src", "narration.json"))) return d.FullName;
    return Directory.GetCurrentDirectory();
}

record Line(int Number, string Text);

static class Narration
{
    /// <summary>Reads narration.txt (number, tab, time, tab, text) or an SRT file (number, times, one or more text lines).</summary>
    public static List<Line> Read(string path)
    {
        var text = File.ReadAllText(path, Encoding.UTF8).Replace("\r\n", "\n");
        if (path.EndsWith(".srt", StringComparison.OrdinalIgnoreCase))
            return Regex.Split(text.Trim(), @"\n\s*\n")
                .Select(block => block.Split('\n'))
                .Where(b => b.Length >= 3 && int.TryParse(b[0].Trim(), out _) && b[1].Contains("-->"))
                .Select(b => new Line(int.Parse(b[0].Trim(), CultureInfo.InvariantCulture), string.Join(' ', b.Skip(2).Select(s => s.Trim()))))
                .ToList();
        return text.Split('\n')
            .Select(row => row.Split('\t'))
            .Where(c => c.Length >= 3 && int.TryParse(c[0], out _))
            .Select(c => new Line(int.Parse(c[0], CultureInfo.InvariantCulture), c[^1].Trim()))
            .ToList();
    }
}

record Options(string? Key, string Voice, string Input, string Output, string Model, HashSet<int>? Only, bool Force, bool DryRun)
{
    public static Options? Parse(string[] args, string video)
    {
        string? key = null;
        string voice = "lily", input = Path.Combine(video, "narration.txt"), output = Path.Combine(video, "public", "voice"), model = "eleven_multilingual_v2";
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
                case "--dry-run": dry = true; break;
                default:
                    Console.Error.WriteLine($"Unknown option {args[i]}. Options: --key <api key>, --voice lily|sarah|rachel|<id>, --in, --out, --only 3,7-9, --force, --model, --dry-run");
                    return null;
            }
        }
        if (!File.Exists(input))
        {
            Console.Error.WriteLine($"Can't find {input}. Run node scripts/make-srt.mjs in the video folder first.");
            return null;
        }
        return new Options(key, voice, input, output, model, only, force, dry);
    }

    static bool Value(string option) => option.ToLowerInvariant() is "--key" or "--voice" or "--in" or "--out" or "--model" or "--only";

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
