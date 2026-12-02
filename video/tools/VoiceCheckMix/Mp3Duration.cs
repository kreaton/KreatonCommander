// Reads the playing time of an MP3 file by walking its MPEG audio frames, so no audio library is needed.
static class Mp3Duration
{
    static readonly int[] BitratesV1L3 = [0, 32, 40, 48, 56, 64, 80, 96, 112, 128, 160, 192, 224, 256, 320];
    static readonly int[] BitratesV2L3 = [0, 8, 16, 24, 32, 40, 48, 56, 64, 80, 96, 112, 128, 144, 160];
    static readonly int[] SampleRatesV1 = [44100, 48000, 32000];

    public static TimeSpan Read(string path)
    {
        var data = File.ReadAllBytes(path);
        var pos = SkipId3v2(data);
        double seconds = 0;
        var first = true;

        while (pos + 4 <= data.Length)
        {
            if (data[pos] != 0xFF || (data[pos + 1] & 0xE0) != 0xE0) { pos++; continue; }

            var versionBits = (data[pos + 1] >> 3) & 0x03; // 0 = MPEG 2.5, 2 = MPEG 2, 3 = MPEG 1
            var layerBits = (data[pos + 1] >> 1) & 0x03;   // 1 = Layer III
            var bitrateIndex = (data[pos + 2] >> 4) & 0x0F;
            var sampleRateIndex = (data[pos + 2] >> 2) & 0x03;
            var padding = (data[pos + 2] >> 1) & 0x01;

            if (versionBits == 1 || layerBits != 1 || bitrateIndex is 0 or 15 || sampleRateIndex == 3) { pos++; continue; }

            var mpeg1 = versionBits == 3;
            var bitrate = (mpeg1 ? BitratesV1L3 : BitratesV2L3)[bitrateIndex] * 1000;
            var sampleRate = SampleRatesV1[sampleRateIndex] / (versionBits switch { 3 => 1, 2 => 2, _ => 4 });
            var samples = mpeg1 ? 1152 : 576;
            var length = (mpeg1 ? 144 : 72) * bitrate / sampleRate + padding;

            // The first frame may be a Xing/Info header that holds no audio.
            if (first && IsInfoFrame(data, pos, length)) { first = false; pos += length; continue; }
            first = false;

            seconds += (double)samples / sampleRate;
            pos += length;
        }

        return TimeSpan.FromSeconds(seconds);
    }

    static int SkipId3v2(byte[] d)
    {
        if (d.Length < 10 || d[0] != 'I' || d[1] != 'D' || d[2] != '3') return 0;
        var size = (d[6] & 0x7F) << 21 | (d[7] & 0x7F) << 14 | (d[8] & 0x7F) << 7 | (d[9] & 0x7F);
        var footer = (d[5] & 0x10) != 0 ? 10 : 0;
        return 10 + size + footer;
    }

    static bool IsInfoFrame(byte[] d, int pos, int length)
    {
        var end = Math.Min(d.Length - 4, pos + Math.Min(length, 64));
        for (var i = pos + 4; i < end; i++)
            if ((d[i] == 'X' && d[i + 1] == 'i' && d[i + 2] == 'n' && d[i + 3] == 'g') ||
                (d[i] == 'I' && d[i + 1] == 'n' && d[i + 2] == 'f' && d[i + 3] == 'o'))
                return true;
        return false;
    }
}
