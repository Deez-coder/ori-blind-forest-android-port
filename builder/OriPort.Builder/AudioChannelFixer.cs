// OriPort Builder. GPL-3.0-or-later.
//
// fix-audio-channels: AssetRipper 2.0.0 writes 4-channel (quad) Vorbis clips out as Ogg files whose identification
// header says 1 channel. The audio packets are still 4-channel, so the clip plays as garbled, "underwater"-sounding
// noise (confirmed by ear on mainMenuAmbience, 2026-12-08). Ori has 227 such clips: ambiences, cutscenes and most
// of the Spirit Tree narration.
//
// The fix is one byte: the channel count in the Vorbis identification header, plus the CRC of the Ogg page that
// holds it. The true channel count comes from the clip's original metadata (m_Channels in AssetRipper's "Yaml"
// audio export of the same install). Verified: the patched file decodes with no errors as 4 channels, length
// unchanged, levels pairing like front/rear stereo.
using System.Text.RegularExpressions;

namespace OriPort.Builder;

public static class AudioChannelFixer
{
    public static int Run(string yamlAudioDir, string assetsDir, bool dryRun)
    {
        if (!Directory.Exists(yamlAudioDir)) throw new DirectoryNotFoundException(yamlAudioDir);
        var channels = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var f in Directory.EnumerateFiles(yamlAudioDir, "*.audioclip", SearchOption.AllDirectories))
        {
            string t = File.ReadAllText(f);
            var n = Regex.Match(t, @"^  m_Name: (.+)$", RegexOptions.Multiline);
            var c = Regex.Match(t, @"^  m_Channels: (\d+)$", RegexOptions.Multiline);
            if (n.Success && c.Success) channels[n.Groups[1].Value.Trim()] = int.Parse(c.Groups[1].Value);
        }
        Console.WriteLine($"clip metadata found: {channels.Count}");

        int fixedCount = 0, ok = 0, unknown = 0;
        foreach (var ogg in Directory.EnumerateFiles(assetsDir, "*.ogg", SearchOption.AllDirectories))
        {
            string name = Path.GetFileNameWithoutExtension(ogg);
            if (!channels.TryGetValue(name, out int want)) { unknown++; continue; }
            byte[] data = File.ReadAllBytes(ogg);
            int have = VorbisChannels(data, out int at);
            if (have < 0) { Console.Error.WriteLine($"warning: no Vorbis header in {name}"); continue; }
            if (have == want) { ok++; continue; }
            Console.WriteLine($"{(dryRun ? "would fix" : "fixed")}  {name}: header {have} channel(s), clip has {want}");
            if (!dryRun)
            {
                data[at] = (byte)want;
                FixFirstPageCrc(data);
                File.WriteAllBytes(ogg, data);
            }
            fixedCount++;
        }
        Console.WriteLine($"{(dryRun ? "would fix" : "fixed")} {fixedCount}, already right {ok}, no metadata {unknown}");
        return 0;
    }

    // Channel byte of the identification header ("\x01vorbis", version u32, channels u8, ...) in the first page.
    static int VorbisChannels(byte[] d, out int at)
    {
        at = -1;
        for (int i = 0; i + 12 < Math.Min(d.Length, 4096); i++)
            if (d[i] == 1 && d[i + 1] == 'v' && d[i + 2] == 'o' && d[i + 3] == 'r' && d[i + 4] == 'b' && d[i + 5] == 'i' && d[i + 6] == 's')
            {
                at = i + 11;
                return d[at];
            }
        return -1;
    }

    static void FixFirstPageCrc(byte[] d)
    {
        if (d[0] != 'O' || d[1] != 'g' || d[2] != 'g' || d[3] != 'S') throw new InvalidDataException("not an Ogg file");
        int segs = d[26], len = 27 + segs;
        for (int i = 0; i < segs; i++) len += d[27 + i];
        d[22] = d[23] = d[24] = d[25] = 0;
        uint crc = OggCrc(d, len);
        d[22] = (byte)crc; d[23] = (byte)(crc >> 8); d[24] = (byte)(crc >> 16); d[25] = (byte)(crc >> 24);
    }

    static readonly uint[] Table = MakeTable();
    static uint[] MakeTable()
    {
        var t = new uint[256];
        for (uint i = 0; i < 256; i++)
        {
            uint r = i << 24;
            for (int k = 0; k < 8; k++) r = (r & 0x80000000) != 0 ? (r << 1) ^ 0x04c11db7 : r << 1;
            t[i] = r;
        }
        return t;
    }

    // Ogg's CRC-32: polynomial 0x04c11db7, no reflection, initial value 0, computed with the CRC field zeroed.
    static uint OggCrc(byte[] d, int len)
    {
        uint c = 0;
        for (int i = 0; i < len; i++) c = (c << 8) ^ Table[((c >> 24) & 0xff) ^ d[i]];
        return c;
    }
}
