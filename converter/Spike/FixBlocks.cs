// OriPort converter (D15). GPL-3.0-or-later. A block that LZ4 "compresses" to exactly its own size, still marked LZ4,
// is misread by Unity (it takes equal sizes to mean stored): sounds in it failed with "Unsupported file or audio
// format". Such blocks (about one in some files; AssetsTools.NET's packer writes them) are stored plain instead.
using System.Buffers.Binary;

static partial class Program
{
    // usage: spike fixblocks <dir of packed bundles>   (in place)
    static int FixBlocks(string dir)
    {
        int files = 0, fixedBlocks = 0;
        Parallel.ForEach(Directory.GetFiles(dir, "*.bundle"), p =>
        {
            int n = FixBundleBlocks(p);
            if (n > 0) { Interlocked.Increment(ref files); Interlocked.Add(ref fixedBlocks, n); Console.WriteLine($"  {Path.GetFileName(p)}: {n}"); }
        });
        Console.WriteLine($"fixblocks: {fixedBlocks} blocks in {files} files stored plain");
        return 0;
    }

    static int FixBundleBlocks(string path)
    {
        using var fs = new FileStream(path, FileMode.Open, FileAccess.ReadWrite);
        var head = new byte[Math.Min(256, fs.Length)]; fs.ReadExactly(head);
        int Str(int i) { while (head[i] != 0) i++; return i + 1; }
        int at = Str(Str(Str(0) + 4));                                        // signature, version, two version strings
        int sizes = at; at += 8;
        int packed = BinaryPrimitives.ReadInt32BigEndian(head.AsSpan(at)), plain = BinaryPrimitives.ReadInt32BigEndian(head.AsSpan(at + 4));
        uint flags = BinaryPrimitives.ReadUInt32BigEndian(head.AsSpan(at + 8));
        long data = (at + 12 + 15) & ~15;                                     // version 7 and later: aligned to 16
        if ((flags & 0x80) == 0 || (flags & 0x3f) != 3 || (flags & 0x200) != 0) throw new InvalidDataException($"{path}: unexpected bundle layout {flags:x}");
        var ci = new byte[packed]; fs.Position = fs.Length - packed; fs.ReadExactly(ci);
        long end = fs.Length - packed;
        var info = Lz4.Decompress(ci, plain);
        int count = BinaryPrimitives.ReadInt32BigEndian(info.AsSpan(16)), done = 0;
        for (int i = 0; i < count; i++)
        {
            var e = info.AsSpan(20 + i * 10, 10);
            int up = BinaryPrimitives.ReadInt32BigEndian(e), cp = BinaryPrimitives.ReadInt32BigEndian(e[4..]);
            if (up == cp && (e[9] & 0x3f) != 0)
            {
                var b = new byte[cp]; fs.Position = data; fs.ReadExactly(b);
                fs.Position = data; fs.Write(Lz4.Decompress(b, up));
                e[9] = (byte)(e[9] & ~0x3f); done++;
            }
            data += cp;
        }
        if (data != end) throw new InvalidDataException($"{path}: blocks end at {data}, expected {end}");
        if (done == 0) return 0;
        ci = Lz4.Compress(info);
        fs.Position = end; fs.Write(ci); fs.SetLength(fs.Position);
        var h = new byte[12]; BinaryPrimitives.WriteInt64BigEndian(h, fs.Length); BinaryPrimitives.WriteInt32BigEndian(h.AsSpan(8), ci.Length);
        fs.Position = sizes; fs.Write(h);
        return done;
    }
}
