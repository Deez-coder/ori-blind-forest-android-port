// OriPort converter. GPL-3.0-or-later.
// Reads compiled Direct3D 11 programs (DXBC containers, Shader Model 4/5 token streams) without any Windows library,
// so shaders can be translated on the phone. Format: Microsoft's public d3d11TokenizedProgramFormat.hpp.
using System.Text;

sealed class ShaderException(string reason, string detail = "") : Exception(detail.Length > 0 ? $"{reason}: {detail}" : reason);

sealed class Dxbc
{
    public enum Kind { Temp = 0, Input = 1, Output = 2, IndexableTemp = 3, Imm = 4, Sampler = 6, Resource = 7, CBuffer = 8, Icb = 9, Depth = 12, Null = 13 }

    public sealed class Operand
    {
        public Kind Kind;
        public int[] Index = { 0, 0, 0 };
        public Operand?[] Rel = new Operand?[3];    // relative index registers
        public int Mask = 15;                        // destinations
        public int[] Swizzle = { 0, 1, 2, 3 };       // sources
        public uint[] Imm = Array.Empty<uint>();
        public bool Neg, Abs;
    }

    public readonly record struct Sig(string Name, int Index, int Register, int Mask);

    public sealed class Instr { public string Op = ""; public bool Sat, NonZero; public List<Operand> Args = new(); }

    public List<Sig> Inputs = new(), Outputs = new();
    public List<Instr> Code = new();
    public int Temps;
    public bool IndexableTemps;

    static readonly Dictionary<int, string> Ops = new()
    {
        [0] = "add", [1] = "and", [2] = "break", [3] = "breakc", [7] = "continue", [8] = "continuec", [11] = "ddx", [12] = "ddy",
        [13] = "discard", [14] = "div", [15] = "dp2", [16] = "dp3", [17] = "dp4", [18] = "else", [21] = "endif", [22] = "endloop",
        [24] = "eq", [25] = "exp", [26] = "frc", [27] = "ftoi", [28] = "ftou", [29] = "ge", [30] = "iadd", [31] = "if", [32] = "ieq",
        [33] = "ige", [34] = "ilt", [35] = "imad", [36] = "imax", [37] = "imin", [39] = "ine", [40] = "ineg", [43] = "itof",
        [47] = "log", [48] = "loop", [49] = "lt", [50] = "mad", [51] = "min", [52] = "max", [54] = "mov", [55] = "movc",
        [56] = "mul", [57] = "ne", [58] = "nop", [59] = "not", [60] = "or", [62] = "ret", [64] = "round_ne", [65] = "round_ni",
        [66] = "round_pi", [67] = "round_z", [68] = "rsq", [69] = "sample", [70] = "sample_c", [71] = "sample_c_lz",
        [72] = "sample_l", [73] = "sample_d", [74] = "sample_b", [75] = "sqrt", [77] = "sincos", [79] = "ult", [80] = "uge",
        [86] = "utof", [122] = "ddx", [123] = "ddx", [124] = "ddy", [125] = "ddy", [129] = "rcp",
    };

    public Dxbc(byte[] b)
    {
        int U(int at) => BitConverter.ToInt32(b, at);
        if (b.Length < 32 || U(0) != 0x43425844) throw new ShaderException("not DXBC");
        for (int c = 0; c < U(28); c++)
        {
            int at = U(32 + 4 * c), size = U(at + 4), data = at + 8;
            string id = Encoding.ASCII.GetString(b, at, 4);
            if (id is "ISGN" or "OSGN")
            {
                var to = id == "ISGN" ? Inputs : Outputs;
                for (int i = 0; i < U(data); i++)
                {
                    int e = data + 8 + i * 24, nameAt = data + U(e), end = nameAt;
                    while (b[end] != 0) end++;
                    to.Add(new Sig(Encoding.ASCII.GetString(b, nameAt, end - nameAt), U(e + 4), U(e + 16), b[e + 20]));
                }
            }
            else if (id is "SHDR" or "SHEX") ReadCode(b, data, size / 4);
        }
        if (Code.Count == 0) throw new ShaderException("no code");
    }

    void ReadCode(byte[] b, int at, int dwords)
    {
        var t = new uint[dwords]; Buffer.BlockCopy(b, at, t, 0, dwords * 4);
        int end = Math.Min(dwords, (int)t[1]);
        for (int p = 2; p < end;)
        {
            uint tok = t[p]; int op = (int)(tok & 0x7ff), len = (int)(tok >> 24 & 0x7f);
            if (op == 53)       // custom data: an immediate constant buffer (3), or a comment
            {
                if (tok >> 11 == 3) throw new ShaderException("unsupported declaration", "immediate constant buffer");
                len = (int)t[p + 1]; if (len < 2) throw new ShaderException("bad code", "custom data length");
                p += len; continue;
            }
            if (len == 0) throw new ShaderException("bad code", $"opcode {op} has no length");
            int next = p + len;
            if (op == 104) Temps = (int)t[p + 1];
            else if (op == 105) IndexableTemps = true;
            else if (op is (>= 88 and <= 106) or 161 or 162) { }                     // other declarations
            else
            {
                if (!Ops.TryGetValue(op, out var name)) throw new ShaderException("unsupported instruction", $"opcode {op}");
                var ins = new Instr { Op = name, Sat = (tok & 1 << 13) != 0, NonZero = (tok & 1 << 18) != 0 };
                bool ext = (tok & 0x80000000) != 0; p++;
                while (ext)
                {
                    uint x = t[p++]; ext = (x & 0x80000000) != 0;
                    if ((x & 0x3f) == 1 && (x >> 9 & 0xfff) != 0) throw new ShaderException("unsupported instruction", "sample offset");
                }
                if (name != "nop")
                {
                    while (p < next) ins.Args.Add(ReadOperand(t, ref p));
                    Code.Add(ins);
                }
            }
            p = next;
        }
    }

    static Operand ReadOperand(uint[] t, ref int p)
    {
        uint tok = t[p++];
        var o = new Operand { Kind = (Kind)(tok >> 12 & 0xff) };
        int comps = (int)(tok & 3);
        if (comps == 2)
            switch (tok >> 2 & 3)
            {
                case 0: o.Mask = (int)(tok >> 4 & 15); break;
                case 1: for (int i = 0; i < 4; i++) o.Swizzle[i] = (int)(tok >> (4 + 2 * i) & 3); break;
                case 2: { int c = (int)(tok >> 4 & 3); o.Swizzle = new[] { c, c, c, c }; o.Mask = 1; break; }
            }
        else if (comps == 1) { o.Mask = 1; o.Swizzle = new int[4]; }
        bool ext = (tok & 0x80000000) != 0;
        while (ext)
        {
            uint x = t[p++]; ext = (x & 0x80000000) != 0;
            if ((x & 0x3f) == 1) { uint m = x >> 6 & 0xff; o.Neg = (m & 1) != 0; o.Abs = (m & 2) != 0; }
        }
        if (o.Kind == Kind.Imm)
        {
            int n = comps == 2 ? 4 : 1; o.Imm = new uint[4];
            for (int i = 0; i < 4; i++) o.Imm[i] = t[p + Math.Min(i, n - 1)];
            o.Swizzle = new[] { 0, 1, 2, 3 };
            p += n; return o;
        }
        int dims = (int)(tok >> 20 & 3);
        for (int d = 0; d < dims; d++)
        {
            int rep = (int)(tok >> (22 + 3 * d) & 7);
            if (rep is 1 or 4) throw new ShaderException("bad code", "64-bit index");
            if (rep is 0 or 3) o.Index[d] = (int)t[p++];
            if (rep is 2 or 3) o.Rel[d] = ReadOperand(t, ref p);
        }
        return o;
    }
}
