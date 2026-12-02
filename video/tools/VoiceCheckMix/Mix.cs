// Builds one narration track: every clip placed at its start time, a clip that runs into the next line cut off
// where that line starts, and in between either silence or a background track that is turned down under each clip.
// It can then put the track into a (muted) video as its sound.
using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

record Placed(int Number, string File, TimeSpan Start, TimeSpan Length, bool Cut);

/// <summary>How the background is turned down: the same curve as duck() in src/Promo.tsx.</summary>
record Ducking(double Level, double VoiceVolume, double Down = 8 / 30.0, double Up = 15 / 30.0, double FadeOut = 2.0);

static class Mix
{
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public static int Run(IReadOnlyList<Placed> clips, string output, string? music, Ducking ducking, TimeSpan? end, string ffmpeg,
        string? videoIn = null, string? videoOut = null)
    {
        if (music != null && !File.Exists(music)) { Console.Error.WriteLine($"Can't find the background track {music}"); return 1; }

        var args = new List<string> { "-hide_banner", "-loglevel", "error", "-y" };
        var first = 0;
        if (music != null) { args.AddRange(["-i", music]); first = 1; }
        foreach (var c in clips) { args.Add("-i"); args.Add(c.File); }

        const string format = "aformat=sample_fmts=fltp:sample_rates=44100:channel_layouts=stereo";
        var voiceVolume = music != null ? ducking.VoiceVolume : 1.0;
        var filter = new StringBuilder();
        for (var i = 0; i < clips.Count; i++)
        {
            var c = clips[i];
            filter.Append($"[{first + i}:a]{format},atrim=end={S(c.Length.TotalSeconds)},asetpts=PTS-STARTPTS,");
            if (voiceVolume != 1.0) filter.Append($"volume={S(voiceVolume)},");
            filter.Append($"adelay={(long)Math.Round(c.Start.TotalMilliseconds)}:all=1[v{i}];");
        }

        var inputs = clips.Count;
        if (music != null)
        {
            var volume = DuckExpression(clips, ducking);
            // When the track is cut at --end, the music fades out over the last seconds instead of stopping dead.
            if (end is { } stop && ducking.FadeOut > 0)
                volume = $"({volume})*clip(({S(stop.TotalSeconds)}-t)/{S(ducking.FadeOut)}\\,0\\,1)";
            filter.Append($"[0:a]{format},volume={volume}:eval=frame[bg];[bg]");
            inputs++;
        }
        for (var i = 0; i < clips.Count; i++) filter.Append($"[v{i}]");
        // With a background, the track is as long as the background; without, it ends with the last clip.
        filter.Append($"amix=inputs={inputs}:normalize=0:duration={(music != null ? "first" : "longest")}");
        if (end is { } e) filter.Append($",apad,atrim=end={S(e.TotalSeconds)}");
        filter.Append("[out]");

        args.AddRange(["-filter_complex", filter.ToString(), "-map", "[out]"]);
        args.AddRange(Path.GetExtension(output).ToLowerInvariant() switch
        {
            ".wav" => ["-c:a", "pcm_s16le"],
            ".m4a" or ".aac" => ["-c:a", "aac", "-b:a", "192k"],
            _ => new[] { "-c:a", "libmp3lame", "-b:a", "192k" },
        });
        args.Add(output);

        // Then the track goes into the video: the picture is copied as it is, the sound is encoded as AAC.
        List<string>? mux = null;
        if (videoIn != null && videoOut != null)
            mux = ["-hide_banner", "-loglevel", "error", "-y", "-i", videoIn, "-i", output,
                   "-map", "0:v:0", "-map", "1:a:0", "-c:v", "copy", "-c:a", "aac", "-b:a", "192k",
                   "-shortest", "-movflags", "+faststart", videoOut];

        Directory.CreateDirectory(Path.GetDirectoryName(output)!);
        var script = Path.ChangeExtension(output, ".ps1");
        var text = new StringBuilder("# Made by VoiceCheckMix --mix: places every narration clip at its start time in one track.\r\n");
        text.Append(Command(ffmpeg, args));
        if (mux != null) text.Append("\r\n# Puts the track into the video as its sound.\r\n").Append(Command(ffmpeg, mux));
        File.WriteAllText(script, text.ToString(), Encoding.UTF8);

        Console.WriteLine();
        Console.WriteLine(music != null
            ? $"Mixing {clips.Count} clips over {Path.GetFileName(music)} (background down to {S(ducking.Level)} under the voice, voice x{S(voiceVolume)})"
            : $"Mixing {clips.Count} clips with silence between them");
        Console.WriteLine($"ffmpeg: {ffmpeg}");
        if (!RunFfmpeg(ffmpeg, args)) return 1;
        Console.WriteLine($"Wrote {output}");
        if (mux != null)
        {
            Console.WriteLine($"Putting it into {Path.GetFileName(videoIn)}");
            if (!RunFfmpeg(ffmpeg, mux)) return 1;
            Console.WriteLine($"Wrote {videoOut}");
        }

        var cut = clips.Where(c => c.Cut).Select(c => c.Number.ToString("D2")).ToList();
        Console.WriteLine($"The ffmpeg commands are saved in {script}");
        if (cut.Count > 0) Console.WriteLine($"Cut short where the next line starts: {string.Join(", ", cut)}");
        return 0;
    }

    /// <summary>
    /// The background's volume over time t: 1 between clips, ducking.Level while a clip plays, ramping down over
    /// ducking.Down seconds before the clip and back up over ducking.Up seconds after it. Where ramps meet, the lower wins.
    /// </summary>
    static string DuckExpression(IReadOnlyList<Placed> clips, Ducking d)
    {
        if (clips.Count == 0) return "1";
        // How far each clip pulls the background down, 0..1: a trapezoid around the clip.
        var terms = clips.Select(c =>
        {
            var s = c.Start.TotalSeconds;
            var e = s + c.Length.TotalSeconds;
            return $"clip(min((t-{S(s - d.Down)})/{S(d.Down)}\\,({S(e + d.Up)}-t)/{S(d.Up)})\\,0\\,1)";
        }).ToList();
        var deepest = terms.Aggregate((a, b) => $"max({a}\\,{b})");
        return $"1-{S(1 - d.Level)}*{deepest}";
    }

    /// <summary>The length of a media file, read from what ffmpeg prints about it.</summary>
    public static TimeSpan? Duration(string ffmpeg, string file)
    {
        var psi = new ProcessStartInfo(ffmpeg) { UseShellExecute = false, RedirectStandardError = true };
        foreach (var a in new[] { "-hide_banner", "-i", file }) psi.ArgumentList.Add(a);
        using var p = Process.Start(psi)!;
        var info = p.StandardError.ReadToEnd();
        p.WaitForExit();
        var m = Regex.Match(info, @"Duration: (\d+):(\d+):(\d+(?:\.\d+)?)");
        if (!m.Success) return null;
        return TimeSpan.FromSeconds(int.Parse(m.Groups[1].Value, Inv) * 3600 + int.Parse(m.Groups[2].Value, Inv) * 60
            + double.Parse(m.Groups[3].Value, Inv));
    }

    public static string? FindFfmpeg(string? option, string video)
    {
        if (option != null) return File.Exists(option) ? Path.GetFullPath(option) : null;
        foreach (var dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator))
        {
            var candidate = Path.Combine(dir.Trim('"'), "ffmpeg.exe");
            if (dir.Length > 0 && File.Exists(candidate)) return candidate;
        }
        var remotion = Path.Combine(video, "node_modules", "@remotion", "compositor-win32-x64-msvc", "ffmpeg.exe");
        return File.Exists(remotion) ? remotion : null;
    }

    static bool RunFfmpeg(string ffmpeg, IEnumerable<string> args)
    {
        var psi = new ProcessStartInfo(ffmpeg) { UseShellExecute = false };
        foreach (var a in args) psi.ArgumentList.Add(a);
        using var p = Process.Start(psi)!;
        p.WaitForExit();
        if (p.ExitCode != 0) Console.Error.WriteLine($"ffmpeg failed (exit code {p.ExitCode}).");
        return p.ExitCode == 0;
    }

    static string Command(string ffmpeg, IEnumerable<string> args) =>
        "& " + Quote(ffmpeg) + " " + string.Join(" `\r\n    ", args.Select(Quote)) + "\r\n";

    static string S(double v) => v.ToString("0.###", Inv);
    static string Quote(string s) => "'" + s.Replace("'", "''") + "'";
}
