// OriPort converter spike (D15): Unity 5's compressed meshes (bit-packed vertices, UVs, normals, indices) unpacked into
// a plain 2022 mesh. GPL-3.0-or-later.
using AssetsTools.NET;

static partial class Program
{
    static uint[] UnpackInts(AssetTypeValueField p)
    {
        int n = (int)p["m_NumItems"].AsUInt, bits = p["m_BitSize"].AsByte;
        var data = GetBytes(p["m_Data"]);
        var r = new uint[n]; long bit = 0;
        for (int i = 0; i < n; i++)
            for (int b = 0; b < bits; b++, bit++)
                if ((data[bit >> 3] >> (int)(bit & 7) & 1) != 0) r[i] |= 1u << b;
        return r;
    }

    static float[] UnpackFloats(AssetTypeValueField p)
    {
        int bits = p["m_BitSize"].AsByte; float start = p["m_Start"].AsFloat, range = p["m_Range"].AsFloat;
        double max = (1UL << bits) - 1;
        return UnpackInts(p).Select(v => bits == 0 ? start : (float)(start + range * (v / max))).ToArray();
    }

    // x, y stored; z from the unit length, its sign from a bit (1 = positive).
    static (float x, float y, float z) UnpackUnit(float x, float y, bool positive)
    {
        float zz = 1 - x * x - y * y;
        if (zz < 0) { float l = MathF.Sqrt(x * x + y * y); return (x / l, y / l, 0); }
        float z = MathF.Sqrt(zz);
        return (x, y, positive ? z : -z);
    }

    /// Compressed 5.3 mesh -> one interleaved stream: (data, stride, the 2022 channels, 16-bit indices).
    static (byte[] data, int stride, (int offset, int format, int dim)[] ch, int vcount, byte[] indices) UnpackMesh(AssetTypeValueField m)
    {
        var c = m["m_CompressedMesh"];
        var pos = UnpackFloats(c["m_Vertices"]);
        int n = pos.Length / 3;
        var ch = new (int offset, int format, int dim)[14];
        var sources = new List<(int channel, int dim, float[] values)> { (0, 3, pos) };

        var nrm = UnpackFloats(c["m_Normals"]); var nsign = UnpackInts(c["m_NormalSigns"]);
        if (nrm.Length == 2 * n && n > 0)
        {
            var v = new float[3 * n];
            for (int i = 0; i < n; i++) (v[3 * i], v[3 * i + 1], v[3 * i + 2]) = UnpackUnit(nrm[2 * i], nrm[2 * i + 1], nsign[i] != 0);
            sources.Add((1, 3, v));
        }
        var tan = UnpackFloats(c["m_Tangents"]); var tsign = UnpackInts(c["m_TangentSigns"]);
        if (tan.Length == 2 * n && n > 0)
        {
            var v = new float[4 * n];
            for (int i = 0; i < n; i++)
            {
                (v[4 * i], v[4 * i + 1], v[4 * i + 2]) = UnpackUnit(tan[2 * i], tan[2 * i + 1], tsign[2 * i] != 0);
                v[4 * i + 3] = tsign[2 * i + 1] != 0 ? 1 : -1;
            }
            sources.Add((2, 4, v));
        }
        var col = UnpackFloats(c["m_FloatColors"]);
        if (col.Length == 4 * n && n > 0) sources.Add((3, 4, col));
        var uv = UnpackFloats(c["m_UV"]);
        uint uvInfo = c["m_UVInfo"].IsDummy ? 0 : c["m_UVInfo"].AsUInt;
        int at = 0;
        for (int k = 0; k < 4 && n > 0; k++)
        {
            // m_UVInfo: 4 bits per set (2 bits dimension - 1, then "exists"); 0 = old data: sets of two floats.
            int dim;
            if (uvInfo != 0) { uint bits = uvInfo >> (4 * k) & 0xF; dim = (bits & 4) != 0 ? 1 + (int)(bits & 3) : 0; }
            else dim = at + 2 * n <= uv.Length ? 2 : 0;
            if (dim == 0 || at + dim * n > uv.Length) continue;
            sources.Add((4 + k, dim, uv[at..(at + dim * n)]));
            at += dim * n;
        }

        int stride = 0;
        foreach (var (channel, dim, _) in sources.OrderBy(s => s.channel))
        {
            bool color = channel == 3;
            ch[channel] = (stride, color ? 2 : 0, dim);
            stride += color ? 4 : 4 * dim;
        }
        var data = new byte[stride * n];
        foreach (var (channel, dim, values) in sources)
            for (int i = 0; i < n; i++)
                for (int k = 0; k < dim; k++)
                {
                    int o = i * stride + ch[channel].offset;
                    if (channel == 3) data[o + k] = (byte)Math.Clamp(MathF.Round(values[i * dim + k] * 255), 0, 255);
                    else BitConverter.TryWriteBytes(data.AsSpan(o + 4 * k), values[i * dim + k]);
                }
        var idx = UnpackInts(c["m_Triangles"]);
        var ib = new byte[2 * idx.Length];
        for (int i = 0; i < idx.Length; i++) BitConverter.TryWriteBytes(ib.AsSpan(2 * i), (ushort)idx[i]);

        // The unpacked positions must fill the mesh's stored bounding box, and indices must be in range.
        var ctr = m["m_LocalAABB"]["m_Center"]; var ext = m["m_LocalAABB"]["m_Extent"];
        float worst = 0; string[] xyz = { "x", "y", "z" };
        for (int k = 0; k < 3 && n > 0; k++)
        {
            float lo = float.MaxValue, hi = float.MinValue;
            for (int i = 0; i < n; i++) { lo = Math.Min(lo, pos[3 * i + k]); hi = Math.Max(hi, pos[3 * i + k]); }
            worst = Math.Max(worst, Math.Max(Math.Abs(lo - (ctr[xyz[k]].AsFloat - ext[xyz[k]].AsFloat)), Math.Abs(hi - (ctr[xyz[k]].AsFloat + ext[xyz[k]].AsFloat))));
        }
        bool inRange = idx.All(i => i < n);
        Console.WriteLine($"compressed mesh {m["m_Name"].AsString}: {n} vertices, {idx.Length / 3} triangles, channels {string.Join(",", sources.Select(s => $"{s.channel}x{s.dim}"))}, bounds off by {worst:0.#####}, indices {(inRange ? "ok" : "OUT OF RANGE")}");
        if (!inRange) throw new NotSupportedException("compressed mesh: indices out of range");
        return (data, stride, ch, n, ib);
    }
}
