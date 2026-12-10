// OriPort converter. GPL-3.0-or-later.
// MD5 (bundle names) and SHA-1 (assembly name tokens) in plain C#: .NET's own need OpenSSL, which a phone does not have.
using System.Buffers.Binary;
using System.Numerics;

static class Md5
{
    static readonly int[] Shift = { 7, 12, 17, 22, 5, 9, 14, 20, 4, 11, 16, 23, 6, 10, 15, 21 };

    public static string Hex(byte[] data)
    {
        uint[] h = { 0x67452301, 0xefcdab89, 0x98badcfe, 0x10325476 };
        var msg = new byte[(data.Length + 8) / 64 * 64 + 64];
        data.CopyTo(msg, 0); msg[data.Length] = 0x80;
        BinaryPrimitives.WriteUInt64LittleEndian(msg.AsSpan(msg.Length - 8), (ulong)data.Length * 8);
        for (int at = 0; at < msg.Length; at += 64)
        {
            uint a = h[0], b = h[1], c = h[2], d = h[3];
            for (int i = 0; i < 64; i++)
            {
                var (f, g) = (i / 16) switch
                {
                    0 => ((b & c) | (~b & d), i),
                    1 => ((d & b) | (~d & c), (5 * i + 1) % 16),
                    2 => (b ^ c ^ d, (3 * i + 5) % 16),
                    _ => (c ^ (b | ~d), 7 * i % 16),
                };
                f += a + (uint)(long)Math.Floor(Math.Abs(Math.Sin(i + 1)) * 4294967296.0) + BinaryPrimitives.ReadUInt32LittleEndian(msg.AsSpan(at + g * 4));
                (a, d, c, b) = (d, c, b, b + BitOperations.RotateLeft(f, Shift[i / 16 * 4 + i % 4]));
            }
            h[0] += a; h[1] += b; h[2] += c; h[3] += d;
        }
        var o = new byte[16];
        for (int i = 0; i < 4; i++) BinaryPrimitives.WriteUInt32LittleEndian(o.AsSpan(i * 4), h[i]);
        return Convert.ToHexString(o).ToLowerInvariant();
    }
}

static class Sha1
{
    public static byte[] Hash(byte[] data)
    {
        uint h0 = 0x67452301, h1 = 0xEFCDAB89, h2 = 0x98BADCFE, h3 = 0x10325476, h4 = 0xC3D2E1F0;
        var msg = new byte[(data.Length + 8) / 64 * 64 + 64];
        data.CopyTo(msg, 0); msg[data.Length] = 0x80;
        BinaryPrimitives.WriteUInt64BigEndian(msg.AsSpan(msg.Length - 8), (ulong)data.Length * 8);
        var w = new uint[80];
        for (int at = 0; at < msg.Length; at += 64)
        {
            for (int i = 0; i < 16; i++) w[i] = BinaryPrimitives.ReadUInt32BigEndian(msg.AsSpan(at + i * 4));
            for (int i = 16; i < 80; i++) w[i] = BitOperations.RotateLeft(w[i - 3] ^ w[i - 8] ^ w[i - 14] ^ w[i - 16], 1);
            uint a = h0, b = h1, c = h2, d = h3, e = h4;
            for (int i = 0; i < 80; i++)
            {
                var (f, k) = (i / 20) switch
                {
                    0 => ((b & c) | (~b & d), 0x5A827999u),
                    1 => (b ^ c ^ d, 0x6ED9EBA1u),
                    2 => ((b & c) | (b & d) | (c & d), 0x8F1BBCDCu),
                    _ => (b ^ c ^ d, 0xCA62C1D6u),
                };
                uint t = BitOperations.RotateLeft(a, 5) + f + e + k + w[i];
                (e, d, c, b, a) = (d, c, BitOperations.RotateLeft(b, 30), a, t);
            }
            h0 += a; h1 += b; h2 += c; h3 += d; h4 += e;
        }
        var o = new byte[20]; uint[] h = { h0, h1, h2, h3, h4 };
        for (int i = 0; i < 5; i++) BinaryPrimitives.WriteUInt32BigEndian(o.AsSpan(i * 4), h[i]);
        return o;
    }

    /// An assembly's public key token: the last 8 bytes of its key's SHA-1, reversed.
    public static byte[] Token(byte[]? publicKey) => publicKey is not { Length: > 0 } ? Array.Empty<byte>() : Hash(publicKey)[12..].Reverse().ToArray();
}
