// OriPort converter. GPL-3.0-or-later.
// Unity 5.3 shader program blobs: D3D11 programs with the names of their constants and textures.
using System.Text;

sealed class ShaderProgram
{
    public sealed record Member(string Name, int Rows, int Cols, bool Matrix, int Offset);

    public byte[] Code = Array.Empty<byte>();                          // DXBC; empty for other APIs
    public string[] Keywords = Array.Empty<string>();
    public readonly Dictionary<int, List<Member>> CBuffers = new();    // slot -> members
    public readonly Dictionary<int, (string Name, int Dim)> Textures = new();

    /// Blob: u32 count, count x (u32 offset, u32 length) in GpuProgramIndex order; each entry is a header with the
    /// keywords, the program, then Unity's binding table.
    public static List<ShaderProgram> Read(byte[] blob)
    {
        int count = blob.Length < 4 ? 0 : BitConverter.ToInt32(blob, 0);
        if (count <= 0 || 4 + count * 8 > blob.Length) throw new ShaderException("no programs");
        var list = new List<ShaderProgram>();
        for (int k = 0; k < count; k++)
        {
            int off = BitConverter.ToInt32(blob, 4 + k * 8), len = BitConverter.ToInt32(blob, 8 + k * 8), end = off + len;
            if (off < 0 || len < 0 || end > blob.Length) throw new ShaderException("bad blob", $"entry {k}");
            var p = new ShaderProgram { Keywords = ReadKeywords(blob, off, len) };
            int s = blob.AsSpan(off, len).IndexOf("DXBC"u8);
            if (s >= 0)
            {
                s += off; int size = BitConverter.ToInt32(blob, s + 24);
                if (size < 32 || s + size > end) throw new ShaderException("bad blob", $"program {k}");
                p.Code = blob[s..(s + size)];
                p.ReadBindings(blob, s + size, end);
            }
            list.Add(p);
        }
        return list;
    }

    // u32 version, u32 type, 3 x u32, u32 keyword count, then (u32 length, text, padded to 4).
    static string[] ReadKeywords(byte[] b, int off, int len)
    {
        if (len < 24) return Array.Empty<string>();
        int n = BitConverter.ToInt32(b, off + 20), p = off + 24; var list = new List<string>();
        for (int i = 0; n <= 64 && i < n && p + 4 <= off + len; i++)
        {
            int l = BitConverter.ToInt32(b, p);
            if (l <= 0 || l > 128 || p + 4 + l > off + len) break;
            list.Add(Encoding.ASCII.GetString(b, p + 4, l)); p = (p + 4 + l + 3) / 4 * 4;
        }
        return list.ToArray();
    }

    // Records (u32 length, name, pad, ints): a buffer header (size, member count), its members (0, rows, cols, matrix,
    // 1, offset), textures (0, register, sampler << 8 | dimension), and each buffer's name again with (1, slot).
    void ReadBindings(byte[] b, int a, int z)
    {
        var buffers = new Dictionary<string, List<Member>>(); List<Member>? cur = null; int left = 0;
        for (int k = a; k < z - 8;)
        {
            int L = BitConverter.ToInt32(b, k);
            if (!(L > 1 && L < 96 && k + 4 + L <= z && IsName(b, k + 4, L))) { k++; continue; }
            string s = Encoding.ASCII.GetString(b, k + 4, L); k = (k + 4 + L + 3) / 4 * 4;
            var v = new int[6]; for (int j = 0; j < 6 && k + 4 * j + 4 <= b.Length; j++) v[j] = BitConverter.ToInt32(b, k + 4 * j);
            bool isBuffer = s.StartsWith('$') || s.StartsWith("Unity");
            if (isBuffer && !buffers.ContainsKey(s) && v[0] > 1) { buffers[s] = cur = new(); left = v[1]; }
            else if (isBuffer && v[0] == 1 && buffers.TryGetValue(s, out var mem)) CBuffers[v[1]] = mem;
            else if (cur != null && left > 0 && v[0] == 0 && v[4] == 1 && v[2] is >= 1 and <= 4) { cur.Add(new Member(s, v[1], v[2], v[3] == 1, v[5])); left--; }
            else if (v[0] == 0 && v[1] is >= 0 and < 16 && (v[2] & 0xff) is 2 or 3 or 4) Textures.TryAdd(v[1], (s, v[2] & 0xff));
        }
    }

    static bool IsName(byte[] b, int at, int len)
    {
        for (int i = 0; i < len; i++) if (b[at + i] <= 32 || b[at + i] >= 127) return false;
        return b[at] == '_' || b[at] == '$' || char.IsLetter((char)b[at]);
    }
}
