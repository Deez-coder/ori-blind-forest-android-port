// OriPort converter. GPL-3.0-or-later. Development tool: how a packed bundle's blocks are stored.
using AssetsTools.NET;

static partial class Program
{
    // usage: spike blocks <bundle> [entry suffix] [offset in entry]
    static int Blocks(string path, string? suffix, long at)
    {
        var f = new AssetBundleFile(); f.Read(new AssetsFileReader(File.OpenRead(path)));
        var bl = f.BlockAndDirInfo.BlockInfos;
        Console.WriteLine($"{Path.GetFileName(path)}: {bl.Length} blocks; flags {string.Join(", ", bl.GroupBy(b => b.Flags).Select(g => $"{g.Key:x}: {g.Count()}"))}; compressed bigger than plain {bl.Count(b => b.CompressedSize > b.DecompressedSize)}, equal {bl.Count(b => b.CompressedSize == b.DecompressedSize)}; plain sizes {string.Join(", ", bl.Select(b => b.DecompressedSize).Distinct().Take(4))}; header flags {f.Header.FileStreamHeader.Flags}");
        foreach (var d in f.BlockAndDirInfo.DirectoryInfos) Console.WriteLine($"  {d.Name} at {d.Offset} size {d.DecompressedSize}");
        if (suffix != null)
        {
            long p = f.BlockAndDirInfo.DirectoryInfos.First(d => d.Name.EndsWith(suffix)).Offset + at; long s = 0;
            for (int i = 0; i < bl.Length; s += bl[i].DecompressedSize, i++)
                if (p >= s - 131072 && p < s + bl[i].DecompressedSize + 131072) Console.WriteLine($"  block {i}: plain {s}..{s + bl[i].DecompressedSize} (position {p}), compressed {bl[i].CompressedSize} flags {bl[i].Flags:x}");
        }
        long dataStart = f.Header.GetFileDataOffset(); long pos = dataStart; int bad = 0, n3 = 0, big = 0; var why = new SortedDictionary<string, int>(); var which = new List<string>();
        using var fs = File.OpenRead(path);
        for (int i = 0; i < bl.Length; pos += bl[i].CompressedSize, i++)
        {
            if ((bl[i].Flags & 0x3f) != 3) continue;
            n3++; if (bl[i].CompressedSize > bl[i].DecompressedSize * 0.98) big++;
            var c = new byte[bl[i].CompressedSize]; fs.Position = pos; fs.ReadExactly(c);
            string? w = LzCheck(c, (int)bl[i].DecompressedSize);
            if (w != null) { bad++; why[w] = why.GetValueOrDefault(w) + 1; if (which.Count < 10) which.Add($"{i}({bl[i].CompressedSize}): {w}"); }
        }
        Console.WriteLine($"  lz4 blocks {n3}, saving under 2%: {big}, breaking a rule: {bad} {string.Join(", ", why.Select(k => $"{k.Key} x{k.Value}"))}; {string.Join("; ", which)}");
        return 0;
    }

    // The LZ4 block rules a decoder may rely on: exact output size, offsets inside the output, the last 5 bytes are
    // literals, the last match starts at least 12 bytes before the end.
    static string? LzCheck(byte[] c, int plain)
    {
        int i = 0, o = 0, lastMatchStart = -1, lastMatchEnd = 0;
        while (true)
        {
            if (i >= c.Length) return "ends without literals";
            int t = c[i++], lit = t >> 4; if (lit == 15) { byte b; do { if (i >= c.Length) return "truncated"; b = c[i++]; lit += b; } while (b == 255); }
            i += lit; o += lit;
            if (i > c.Length) return "literals past the end"; if (o > plain) return "output too long";
            if (i == c.Length) break;
            if (i + 2 > c.Length) return "truncated"; int off = c[i] | c[i + 1] << 8; i += 2; if (off == 0 || off > o) return "bad offset";
            int m = (t & 15) + 4; if ((t & 15) == 15) { byte b; do { if (i >= c.Length) return "truncated"; b = c[i++]; m += b; } while (b == 255); }
            lastMatchStart = o; o += m; lastMatchEnd = o; if (o > plain) return "output too long";
        }
        if (o != plain) return "wrong size";
        if (lastMatchStart >= 0 && plain - lastMatchEnd < 5) return "last 5 bytes not literals";
        if (lastMatchStart >= 0 && plain - lastMatchStart < 12) return "last match too late";
        return null;
    }
}
