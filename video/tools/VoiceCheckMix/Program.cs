// Checks the narration clips against the timings in narration.txt: a clip that plays longer than the time
// until the next line starts overlaps that line.
//
//   dotnet run -- [--in ../../narration.txt] [--voice ../../public/voice] [--gap 0.3] [--end 5:35]
//                 [--mix [background.mp3]] [--out public/narration-mix.mp3] [--duck 0.12] [--boost 1.8] [--fade 2]
//                 [--video out/video.mp4] [--video-out out/video-narrated.mp4] [--ffmpeg <path>]
//
// --gap  the least silence (seconds) wanted between two clips; a tighter fit is flagged as TIGHT.
// --end  when the video ends, so the last clip can be checked too.
// --mix  also writes one track (--out, .mp3, .wav or .m4a) with every clip at its start time; a clip that runs
//        into the next line is cut off there. Between clips there is silence, or, when --mix names a background
//        track, that track, turned down to --duck (0.12) under each clip with the voice raised by --boost (1.8),
//        like the video does; when the track is cut at --end, the music fades out over --fade seconds.
//        The ffmpeg commands are saved next to the output as .ps1.
// --video  puts the mixed track into this (muted) video as its sound, written to --video-out (default: the same
//        name with -narrated). Implies --mix, and --end is the video's length unless given.
//        ffmpeg comes from --ffmpeg, PATH, or Remotion's copy in node_modules.
//
// Exit code 1 when any clip overlaps or a clip is missing (with --mix: when the mix fails).
using System.Globalization;
using System.Text;

var video = FindVideoFolder();
string input = Path.Combine(video, "narration.txt");
string voiceDir = Path.Combine(video, "public", "voice");
double gap = 0;
TimeSpan? end = null;
bool mix = false;
string? music = null, ffmpeg = null;
string output = Path.Combine(video, "public", "narration-mix.mp3");
double duck = 0.12, boost = 1.8, fade = 2;
string? videoIn = null, videoOut = null;

for (var i = 0; i < args.Length; i++)
{
    string Next() => i + 1 < args.Length ? args[++i] : throw new ArgumentException($"{args[i]} needs a value");
    switch (args[i])
    {
        case "--in": input = Path.GetFullPath(Next()); break;
        case "--voice": voiceDir = Path.GetFullPath(Next()); break;
        case "--gap": gap = double.Parse(Next(), CultureInfo.InvariantCulture); break;
        case "--end": end = ParseTime(Next()); break;
        case "--mix":
            mix = true;
            if (i + 1 < args.Length && !args[i + 1].StartsWith("--")) music = Path.GetFullPath(Next());
            break;
        case "--out": output = Path.GetFullPath(Next()); break;
        case "--duck": duck = double.Parse(Next(), CultureInfo.InvariantCulture); break;
        case "--boost": boost = double.Parse(Next(), CultureInfo.InvariantCulture); break;
        case "--fade": fade = double.Parse(Next(), CultureInfo.InvariantCulture); break;
        case "--video": videoIn = Path.GetFullPath(Next()); mix = true; break;
        case "--video-out": videoOut = Path.GetFullPath(Next()); break;
        case "--ffmpeg": ffmpeg = Next(); break;
        default:
            Console.Error.WriteLine($"Unknown option {args[i]}. Use --in <narration.txt> --voice <folder> --gap <seconds> --end <m:ss> --mix [background.mp3] --out <file> --duck <0..1> --boost <x> --fade <seconds> --video <file> --video-out <file> --ffmpeg <path>");
            return 2;
    }
}

string? ffmpegPath = null;
if (mix)
{
    ffmpegPath = Mix.FindFfmpeg(ffmpeg, video);
    if (ffmpegPath == null)
    {
        Console.Error.WriteLine("ffmpeg not found. Give it with --ffmpeg <path>, put it on PATH, or run npm install in the video folder.");
        return 1;
    }
}
if (videoIn != null)
{
    if (!File.Exists(videoIn)) { Console.Error.WriteLine($"Can't find the video {videoIn}"); return 1; }
    videoOut ??= Path.Combine(Path.GetDirectoryName(videoIn)!, Path.GetFileNameWithoutExtension(videoIn) + "-narrated" + Path.GetExtension(videoIn));
    if (string.Equals(videoOut, videoIn, StringComparison.OrdinalIgnoreCase)) { Console.Error.WriteLine("--video-out must be another file than --video."); return 1; }
    end ??= Mix.Duration(ffmpegPath!, videoIn);
    Console.WriteLine($"Video {Path.GetFileName(videoIn)} is {end?.TotalSeconds.ToString("0.00", CultureInfo.InvariantCulture)} s long.");
}

var lines = File.ReadAllLines(input, Encoding.UTF8)
    .Select(row => row.Split('\t'))
    .Where(c => c.Length >= 3 && int.TryParse(c[0], out _))
    .Select(c => new Cue(int.Parse(c[0], CultureInfo.InvariantCulture), ParseTime(c[1]), c[^1].Trim()))
    .OrderBy(c => c.Start)
    .ToList();

if (lines.Count == 0) { Console.Error.WriteLine($"No lines found in {input}"); return 1; }

Console.WriteLine($"{lines.Count} lines in {input}");
Console.WriteLine($"Clips from {voiceDir}");
Console.WriteLine();
Console.WriteLine(" #  Start     Clip  Ends     Next       Room    Spare           Text");
Console.WriteLine("--  -------  ------  -------  -------  ------  -------  -------  ------------------------------");

int overlaps = 0, tight = 0, missing = 0;
var placed = new List<Placed>();
for (var i = 0; i < lines.Count; i++)
{
    var cue = lines[i];
    var file = Path.Combine(voiceDir, $"{cue.Number:D2}.mp3");
    TimeSpan? next = i + 1 < lines.Count ? lines[i + 1].Start : end;

    if (!File.Exists(file))
    {
        missing++;
        Console.WriteLine($"{cue.Number:D2}  {Fmt(cue.Start)}  MISSING {Path.GetFileName(file)}  {Snippet(cue.Text)}");
        continue;
    }

    var clip = Mp3Duration.Read(file);
    var ends = cue.Start + clip;
    var cut = next is { } limit && ends > limit;
    placed.Add(new Placed(cue.Number, file, cue.Start, cut ? next!.Value - cue.Start : clip, cut));
    string room = "", spare = "", verdict = "";
    if (next is { } n)
    {
        var available = n - cue.Start;
        var slack = available - clip;
        room = Sec(available);
        spare = (slack < TimeSpan.Zero ? "" : "+") + Sec(slack);
        if (slack < TimeSpan.Zero) { verdict = "OVERLAP"; overlaps++; }
        else if (slack.TotalSeconds < gap) { verdict = "TIGHT"; tight++; }
    }

    var row = $"{cue.Number:D2}  {Fmt(cue.Start)}  {Sec(clip),6}  {Fmt(ends)}  {(next is { } x ? Fmt(x) : "  -   ")}  {room,6}  {spare,7}  {verdict,-7}  {Snippet(cue.Text)}";
    if (verdict == "OVERLAP") Console.ForegroundColor = ConsoleColor.Red;
    else if (verdict == "TIGHT") Console.ForegroundColor = ConsoleColor.Yellow;
    Console.WriteLine(row);
    Console.ResetColor();
    if (verdict == "OVERLAP")
        Console.WriteLine($"      \"{cue.Text}\" runs {Sec(-(next!.Value - ends))} s into line {(i + 1 < lines.Count ? lines[i + 1].Number.ToString("D2") : "end")}");
}

Console.WriteLine();
Console.WriteLine($"{overlaps} overlapping, {tight} tight (under {gap.ToString(CultureInfo.InvariantCulture)} s spare), {missing} missing."
    + (end == null ? " The last clip is not checked; give --end <m:ss> to check it." : ""));
if (mix) return Mix.Run(placed, output, music, new Ducking(duck, boost, FadeOut: fade), end, ffmpegPath!, videoIn, videoOut);
return overlaps > 0 || missing > 0 ? 1 : 0;

static TimeSpan ParseTime(string s)
{
    var parts = s.Trim().Split(':');
    double seconds = 0;
    foreach (var p in parts) seconds = seconds * 60 + double.Parse(p, CultureInfo.InvariantCulture);
    return TimeSpan.FromSeconds(seconds);
}

static string Fmt(TimeSpan t) => $"{(int)t.TotalMinutes:D2}:{t.Seconds:D2}.{t.Milliseconds / 100}";
static string Snippet(string t) => t.Length <= 30 ? t : t[..29].TrimEnd() + "…";
static string Sec(TimeSpan t) => t.TotalSeconds.ToString("0.00", CultureInfo.InvariantCulture);

// Walks up from the current folder and the program folder to the folder that holds narration.txt.
static string FindVideoFolder()
{
    foreach (var start in new[] { Environment.CurrentDirectory, AppContext.BaseDirectory })
        for (var dir = new DirectoryInfo(start); dir != null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "narration.txt")) && Directory.Exists(Path.Combine(dir.FullName, "public")))
                return dir.FullName;
    return Environment.CurrentDirectory;
}

record Cue(int Number, TimeSpan Start, string Text);
