using System.Security.Cryptography;

namespace KreatonCommander.Services;

/// <summary>Content hashes for finding identical files.</summary>
public static class FileHash
{
    /// <summary>SHA-256 of the first <paramref name="limit"/> bytes of a file, or null if it can't be read.</summary>
    public static string? Sha256(string path, CancellationToken ct, long limit = long.MaxValue)
    {
        try
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete,
                1 << 16, FileOptions.SequentialScan);
            using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            var buffer = new byte[1 << 16];
            long left = limit;
            while (left > 0)
            {
                ct.ThrowIfCancellationRequested();
                int n = fs.Read(buffer, 0, (int)Math.Min(buffer.Length, left));
                if (n == 0) break;
                sha.AppendData(buffer, 0, n);
                left -= n;
            }
            return Convert.ToHexString(sha.GetHashAndReset());
        }
        catch (OperationCanceledException) { throw; }
        catch { return null; }   // locked or unreadable
    }
}
