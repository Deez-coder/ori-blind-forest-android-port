// OriPort converter. GPL-3.0-or-later. LZ4 block format, as Unity uses for shader program blobs.
static class Lz4
{
    public static byte[] Decompress(ReadOnlySpan<byte> src, int outSize)
    {
        var dst = new byte[outSize]; int s = 0, d = 0;
        while (s < src.Length)
        {
            int token = src[s++], lit = token >> 4;
            if (lit == 15) { int b; do { b = src[s++]; lit += b; } while (b == 255); }
            src.Slice(s, lit).CopyTo(dst.AsSpan(d)); s += lit; d += lit;
            if (s >= src.Length) break;
            int from = d - (src[s] | src[s + 1] << 8), len = token & 15; s += 2;
            if (len == 15) { int b; do { b = src[s++]; len += b; } while (b == 255); }
            for (len += 4; len > 0; len--) dst[d++] = dst[from++];
        }
        if (d != outSize) throw new InvalidDataException($"LZ4: got {d} bytes, expected {outSize}");
        return dst;
    }

    // Greedy compressor (4-byte hash); the last 5 bytes are always literals and no match starts in the last 12.
    public static byte[] Compress(byte[] src)
    {
        var o = new List<byte>(src.Length / 2 + 16); var table = new int[1 << 14]; Array.Fill(table, -1);
        int anchor = 0, i = 0;
        void Emit(int litEnd, int offset, int matchLen)
        {
            int lit = litEnd - anchor, ml = matchLen - 4;
            o.Add((byte)(Math.Min(lit, 15) << 4 | (matchLen == 0 ? 0 : Math.Min(ml, 15))));
            if (lit >= 15) Ext(lit - 15);
            for (int k = anchor; k < litEnd; k++) o.Add(src[k]);
            if (matchLen == 0) return;
            o.Add((byte)offset); o.Add((byte)(offset >> 8));
            if (ml >= 15) Ext(ml - 15);
        }
        void Ext(int n) { while (n >= 255) { o.Add(255); n -= 255; } o.Add((byte)n); }
        while (i + 12 < src.Length)
        {
            uint v = BitConverter.ToUInt32(src, i); int h = (int)(v * 2654435761u >> 18), m = table[h]; table[h] = i;
            if (m < 0 || i - m > 65535 || BitConverter.ToUInt32(src, m) != v) { i++; continue; }
            int len = 4; while (i + len < src.Length - 5 && src[m + len] == src[i + len]) len++;
            Emit(i, i - m, len); i += len; anchor = i;
        }
        Emit(src.Length, 0, 0);
        return o.ToArray();
    }
}
