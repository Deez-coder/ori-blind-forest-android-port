// OriPort converter. GPL-3.0-or-later. The touch buttons' pictures: the game's own ability icons as small PNGs.
using System.Buffers.Binary;
using System.IO.Compression;
using AssetsTools.NET.Extra;
using AssetsTools.NET.Texture;

static partial class Program
{
    static readonly Dictionary<string, string> TouchIcons = new()
    {
        ["inventoryDoubleJumpIcon"] = "JUMP", ["inventorySpiritFlameIcon"] = "FLAME", ["inventoryBashIcon"] = "BASH", ["inventoryDashIcon"] = "DASH",
        ["inventoryGlideIcon"] = "GLIDE", ["inventoryClimbIcon"] = "CLIMB", ["inventoryChargeJumpIcon"] = "CHARGE",
        ["inventoryGrenadeIcon"] = "BURST", ["inventoryStompIcon"] = "STOMP",
    };

    // usage: spike icons <classdata.tpk> <oriDE_Data/resources.assets> <out dir>
    static int Icons(string tpk, string src, string outDir)
    {
        const int Size = 256;
        var am = new AssetsManager(); am.LoadClassPackage(tpk);
        var f = am.LoadAssetsFile(src, false); am.LoadClassDatabaseFromPackage(f.file.Metadata.UnityVersion);
        Directory.CreateDirectory(outDir); var left = new HashSet<string>(TouchIcons.Keys);
        foreach (var info in f.file.GetAssetsOfType(AssetClassID.Texture2D))
        {
            var bf = am.GetBaseField(f, info);
            if (!TouchIcons.TryGetValue(bf["m_Name"].AsString, out var key) || !left.Remove(bf["m_Name"].AsString)) continue;
            var tf = TextureFile.ReadTextureFile(bf); tf.FillPictureData(f);
            byte[] bgra = tf.DecodeTextureRaw(tf.pictureData);
            int step = Math.Max(1, tf.m_Width / Size), w = tf.m_Width / step, h = tf.m_Height / step;
            var raw = new byte[h * (1 + w * 4)];                // PNG rows, top first (Unity's are bottom first)
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    long r = 0, g = 0, b = 0, a = 0;            // averaged, colour weighted by alpha
                    for (int j = 0; j < step; j++) for (int i = 0; i < step; i++)
                    {
                        int at = (((h - 1 - y) * step + j) * tf.m_Width + x * step + i) * 4, al = bgra[at + 3];
                        b += bgra[at] * al; g += bgra[at + 1] * al; r += bgra[at + 2] * al; a += al;
                    }
                    int o = y * (1 + w * 4) + 1 + x * 4;
                    if (a > 0) { raw[o] = (byte)(r / a); raw[o + 1] = (byte)(g / a); raw[o + 2] = (byte)(b / a); raw[o + 3] = (byte)(a / (step * step)); }
                }
            WritePng(Path.Combine(outDir, key + ".png"), w, h, raw);
            Console.WriteLine($"{key}.png {w}x{h} from {bf["m_Name"].AsString}");
        }
        am.UnloadAll();
        foreach (var n in left) Console.Error.WriteLine($"missing {n}");
        return left.Count == 0 ? 0 : 1;
    }

    static void WritePng(string path, int w, int h, byte[] rows)
    {
        using var o = File.Create(path);
        o.Write(new byte[] { 0x89, 0x50, 0x4E, 0x47, 13, 10, 26, 10 });
        void Chunk(string type, byte[] data)
        {
            var b = new byte[data.Length + 12];
            BinaryPrimitives.WriteInt32BigEndian(b, data.Length);
            for (int i = 0; i < 4; i++) b[4 + i] = (byte)type[i];
            data.CopyTo(b, 8);
            uint crc = 0xFFFFFFFF;
            for (int i = 4; i < b.Length - 4; i++) { crc ^= b[i]; for (int k = 0; k < 8; k++) crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320 : crc >> 1; }
            BinaryPrimitives.WriteUInt32BigEndian(b.AsSpan(b.Length - 4), ~crc);
            o.Write(b);
        }
        var head = new byte[13]; BinaryPrimitives.WriteInt32BigEndian(head, w); BinaryPrimitives.WriteInt32BigEndian(head.AsSpan(4), h); head[8] = 8; head[9] = 6;
        Chunk("IHDR", head);
        var z = new MemoryStream(); using (var d = new ZLibStream(z, CompressionLevel.SmallestSize, true)) d.Write(rows);
        Chunk("IDAT", z.ToArray()); Chunk("IEND", Array.Empty<byte>());
    }
}
