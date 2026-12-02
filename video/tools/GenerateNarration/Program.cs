// Makes one ElevenLabs voice clip per narration line, saved as public/voice/01.mp3, 02.mp3 ... for the video.
// It reads narration.txt or narration.srt (both written by scripts/make-srt.mjs).
// The API key comes from --key or, without it, the ELEVENLABS_API_KEY environment variable – never from a file in the repository.
//
//   dotnet run -- [--key <api key>] [--voice lily|sarah|rachel|<voice id>] [--in ../../narration.txt] [--out ../../public/voice]
//                 [--only 3,7-9] [--force] [--context previous|both|none] [--model eleven_multilingual_v2] [--dry-run]
//
// Clips that are already there are skipped, unless --force is given or --only names them.
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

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

Console.WriteLine($"{lines.Count} lines in {Path.GetFileName(options.Input)}, {todo.Count} to make, voice {options.Voice} ({voiceId}), model {options.Model}, context {options.Context}");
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
    // The line before this one helps the voice keep one tone through the whole video. The line after is
    // only sent with --context both: the model sometimes reads the start of next_text aloud at the end of the clip.
    var index = lines.IndexOf(line);
    var payload = new
    {
        text = line.Text,
        model_id = options.Model,
        previous_text = options.Context != "none" && index > 0 ? lines[index - 1].Text : null,
        next_text = options.Context == "both" && index + 1 < lines.Count ? lines[index + 1].Text : null,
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
