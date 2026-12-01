// Makes one ElevenLabs voice clip per narration line, saved as public/voice/01.mp3, 02.mp3 ... for the video.
// It reads narration.txt or narration.srt (both written by scripts/make-srt.mjs).
// The API key comes from --key or, without it, the ELEVENLABS_API_KEY environment variable – never from a file in the repository.
//
//   dotnet run -- [--key <api key>] [--voice lily|sarah|rachel|<voice id>] [--in ../../narration.txt] [--out ../../public/voice]
//                 [--only 3,7-9] [--force] [--model eleven_multilingual_v2] [--dry-run]
//
// Clips that are already there are skipped, unless --force or --only names them.
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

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
