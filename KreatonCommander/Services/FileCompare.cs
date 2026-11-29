using System.Globalization;
using System.Text;

namespace KreatonCommander.Services;

public enum DiffKind { Same, Changed, Removed, Added }

/// <summary>One aligned row of a side-by-side line diff. A missing side is null (a gap).</summary>
public sealed record DiffLine(DiffKind Kind, int? LeftNo, string? Left, int? RightNo, string? Right);

/// <summary>Result of a byte-by-byte comparison.</summary>
public sealed record ContentResult(long LeftSize, long RightSize, long FirstDifference, long DifferentBytes,
    byte[] LeftBytes, byte[] RightBytes)
{
    public bool Identical => FirstDifference < 0;
}

/// <summary>Compares two files line by line (a diff) or byte by byte.</summary>
public static class FileCompare
{
    // ------------------------------------------------------------------ text

    /// <summary>True when the start of the file has no NUL bytes (or a UTF-16 byte order mark).</summary>
    public static bool LooksLikeText(string path)
    {
        var buf = new byte[8192];
        int n;
        using (var fs = File.OpenRead(path)) n = fs.Read(buf, 0, buf.Length);
        if (n >= 2 && (buf[0] == 0xFF && buf[1] == 0xFE || buf[0] == 0xFE && buf[1] == 0xFF)) return true;
        return Array.IndexOf(buf, (byte)0, 0, n) < 0;
    }

    /// <summary>Reads a text file as lines, guessing the encoding like the viewer does.</summary>
    public static string[] ReadLines(string path)
    {
        var bytes = File.ReadAllBytes(path);
        var (encoding, skip) = DetectEncoding(bytes);
        var text = encoding.GetString(bytes, skip, bytes.Length - skip);
        var lines = text.Split(["\r\n", "\n", "\r"], StringSplitOptions.None);
        // A final line break doesn't start another line
        return lines.Length > 0 && lines[^1].Length == 0 ? lines[..^1] : lines;
    }

    private static (Encoding, int) DetectEncoding(byte[] b)
    {
        if (b.Length >= 3 && b[0] == 0xEF && b[1] == 0xBB && b[2] == 0xBF) return (Encoding.UTF8, 3);
        if (b.Length >= 2 && b[0] == 0xFF && b[1] == 0xFE) return (Encoding.Unicode, 2);
        if (b.Length >= 2 && b[0] == 0xFE && b[1] == 0xFF) return (Encoding.BigEndianUnicode, 2);
        try
        {
            new UTF8Encoding(false, true).GetCharCount(b);
            return (Encoding.UTF8, 0);
        }
        catch (DecoderFallbackException)
        {
            return (Encoding.GetEncoding(CultureInfo.CurrentCulture.TextInfo.ANSICodePage), 0);
        }
    }

    /// <summary>
    /// Aligns two line lists (Myers' diff): equal lines side by side, a run of removed lines next to a run of
    /// added lines becomes "changed" rows, and the rest are gaps on one side.
    /// </summary>
    public static List<DiffLine> DiffLines(string[] left, string[] right, bool ignoreCase, bool ignoreWhitespace)
    {
        // Compare through numbers: each distinct (normalized) line gets one id
        var ids = new Dictionary<string, int>(ignoreCase ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
        int Id(string line)
        {
            if (ignoreWhitespace) line = string.Concat(line.Where(c => !char.IsWhiteSpace(c)));
            if (!ids.TryGetValue(line, out var id)) ids[line] = id = ids.Count;
            return id;
        }
        var a = left.Select(Id).ToArray();
        var b = right.Select(Id).ToArray();

        var ops = new List<char>(a.Length + b.Length); // '=' same, '-' only left, '+' only right
        Diff(a, 0, a.Length, b, 0, b.Length, ops);

        // Walk the edit script, pairing removed and added runs into changed rows
        var rows = new List<DiffLine>(ops.Count);
        int x = 0, y = 0, k = 0;
        while (k < ops.Count)
        {
            if (ops[k] == '=')
            {
                rows.Add(new DiffLine(DiffKind.Same, x + 1, left[x], y + 1, right[y]));
                x++; y++; k++;
                continue;
            }
            int removed = 0, added = 0;
            while (k < ops.Count && ops[k] != '=')
            {
                if (ops[k] == '-') removed++; else added++;
                k++;
            }
            for (int i = 0; i < Math.Max(removed, added); i++)
            {
                bool hasLeft = i < removed, hasRight = i < added;
                var kind = hasLeft && hasRight ? DiffKind.Changed : hasLeft ? DiffKind.Removed : DiffKind.Added;
                rows.Add(new DiffLine(kind,
                    hasLeft ? x + i + 1 : null, hasLeft ? left[x + i] : null,
                    hasRight ? y + i + 1 : null, hasRight ? right[y + i] : null));
            }
            x += removed;
            y += added;
        }
        return rows;
    }

    /// <summary>
    /// Appends the shortest edit script of a[aLo..aHi] to b[bLo..bHi] ('=', '-', '+'). Myers' algorithm in its
    /// linear-memory form: find the middle of the best path from both ends, then solve the two halves.
    /// </summary>
    private static void Diff(int[] a, int aLo, int aHi, int[] b, int bLo, int bHi, List<char> ops)
    {
        // Common start and end need no searching
        int prefix = 0;
        while (aLo + prefix < aHi && bLo + prefix < bHi && a[aLo + prefix] == b[bLo + prefix]) prefix++;
        for (int i = 0; i < prefix; i++) ops.Add('=');
        aLo += prefix;
        bLo += prefix;
        int suffix = 0;
        while (aHi - suffix > aLo && bHi - suffix > bLo && a[aHi - suffix - 1] == b[bHi - suffix - 1]) suffix++;
        aHi -= suffix;
        bHi -= suffix;

        if (aLo == aHi) for (int i = bLo; i < bHi; i++) ops.Add('+');
        else if (bLo == bHi) for (int i = aLo; i < aHi; i++) ops.Add('-');
        else Bisect(a, aLo, aHi, b, bLo, bHi, ops);

        for (int i = 0; i < suffix; i++) ops.Add('=');
    }

    /// <summary>Finds where the forward and backward searches meet, and diffs the halves on each side of it.</summary>
    private static void Bisect(int[] a, int aLo, int aHi, int[] b, int bLo, int bHi, List<char> ops)
    {
        int n = aHi - aLo, m = bHi - bLo;
        int maxD = (n + m + 1) / 2, vOffset = maxD, vLength = 2 * maxD + 2;
        var v1 = new int[vLength];
        var v2 = new int[vLength];
        Array.Fill(v1, -1);
        Array.Fill(v2, -1);
        v1[vOffset + 1] = 0;
        v2[vOffset + 1] = 0;
        int delta = n - m;
        bool front = (delta & 1) != 0;   // odd: the paths meet while searching forward
        int k1Start = 0, k1End = 0, k2Start = 0, k2End = 0;

        for (int d = 0; d < maxD; d++)
        {
            for (int k1 = -d + k1Start; k1 <= d - k1End; k1 += 2)
            {
                int k1Offset = vOffset + k1;
                int x1 = k1 == -d || (k1 != d && v1[k1Offset - 1] < v1[k1Offset + 1]) ? v1[k1Offset + 1] : v1[k1Offset - 1] + 1;
                int y1 = x1 - k1;
                while (x1 < n && y1 < m && a[aLo + x1] == b[bLo + y1]) { x1++; y1++; }
                v1[k1Offset] = x1;
                if (x1 > n) k1End += 2;
                else if (y1 > m) k1Start += 2;
                else if (front)
                {
                    int k2Offset = vOffset + delta - k1;
                    if (k2Offset >= 0 && k2Offset < vLength && v2[k2Offset] != -1 && x1 >= n - v2[k2Offset])
                    {
                        Split(a, aLo, aHi, b, bLo, bHi, x1, y1, ops);
                        return;
                    }
                }
            }
            for (int k2 = -d + k2Start; k2 <= d - k2End; k2 += 2)
            {
                int k2Offset = vOffset + k2;
                int x2 = k2 == -d || (k2 != d && v2[k2Offset - 1] < v2[k2Offset + 1]) ? v2[k2Offset + 1] : v2[k2Offset - 1] + 1;
                int y2 = x2 - k2;
                while (x2 < n && y2 < m && a[aHi - x2 - 1] == b[bHi - y2 - 1]) { x2++; y2++; }
                v2[k2Offset] = x2;
                if (x2 > n) k2End += 2;
                else if (y2 > m) k2Start += 2;
                else if (!front)
                {
                    int k1Offset = vOffset + delta - k2;
                    if (k1Offset >= 0 && k1Offset < vLength && v1[k1Offset] != -1)
                    {
                        int x1 = v1[k1Offset], y1 = vOffset + x1 - k1Offset;
                        if (x1 >= n - x2)
                        {
                            Split(a, aLo, aHi, b, bLo, bHi, x1, y1, ops);
                            return;
                        }
                    }
                }
            }
        }
        // Nothing in common
        for (int i = aLo; i < aHi; i++) ops.Add('-');
        for (int i = bLo; i < bHi; i++) ops.Add('+');
    }

    private static void Split(int[] a, int aLo, int aHi, int[] b, int bLo, int bHi, int x, int y, List<char> ops)
    {
        Diff(a, aLo, aLo + x, b, bLo, bLo + y, ops);
        Diff(a, aLo + x, aHi, b, bLo + y, bHi, ops);
    }

    // ------------------------------------------------------------------ bytes

    /// <summary>Compares two files byte by byte, with the 16 bytes from the first difference on each side.</summary>
    public static ContentResult CompareBytes(string left, string right, CancellationToken ct = default)
    {
        const int Buffer = 1 << 16;
        using var fa = new FileStream(left, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, Buffer);
        using var fb = new FileStream(right, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, Buffer);
        long sizeA = fa.Length, sizeB = fb.Length, first = -1, differing = 0, pos = 0;
        var ba = new byte[Buffer];
        var bb = new byte[Buffer];
        while (true)
        {
            ct.ThrowIfCancellationRequested();
            int na = ReadFull(fa, ba), nb = ReadFull(fb, bb);
            int n = Math.Min(na, nb);
            for (int i = 0; i < n; i++)
                if (ba[i] != bb[i])
                {
                    if (first < 0) first = pos + i;
                    differing++;
                }
            pos += n;
            if (n < Buffer) break;
        }
        if (first < 0 && sizeA != sizeB) first = Math.Min(sizeA, sizeB);   // one file is the other plus more
        differing += Math.Abs(sizeA - sizeB);
        return new ContentResult(sizeA, sizeB, first, differing,
            first < 0 ? [] : Snippet(left, first), first < 0 ? [] : Snippet(right, first));
    }

    private static int ReadFull(Stream s, byte[] buf)
    {
        int total = 0, n;
        while (total < buf.Length && (n = s.Read(buf, total, buf.Length - total)) > 0) total += n;
        return total;
    }

    private static byte[] Snippet(string path, long offset)
    {
        using var fs = File.OpenRead(path);
        if (offset >= fs.Length) return [];
        fs.Position = offset;
        var buf = new byte[16];
        int n = ReadFull(fs, buf);
        return buf[..n];
    }
}
