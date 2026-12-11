// OriPort converter. GPL-3.0-or-later.
// Translates a vertex + fragment pair of Direct3D 11 programs into the GLSL ES 3.00 text Unity 2022 uses on OpenGL ES.
//
// Registers are vec4. Booleans are 1.0 / 0.0 (D3D: all bits / 0) and integers plain numbers, which the game's small
// instruction set allows (the PC build's lifted shaders use the same scheme). Where an integer operation reads a
// boolean it becomes -1 / 0 as in D3D.
using System.Globalization;
using System.Text;

static class Glsl
{
    public static string Translate(ShaderProgram vp, ShaderProgram fp, out int channels)
    {
        var v = new Stage(vp, true); var f = new Stage(fp, false);
        if (fp.Textures.Values.Any(t => t.Name is "_AlphaGrabTex" or "_GrabTexture")) v.FlipGrabPosition();
        v.Run(); f.Run();
        var written = v.Dx.Outputs.Where(o => !IsPos(o)).Select(o => o.Register).ToHashSet();
        var read = f.Dx.Inputs.Where(i => !IsSys(i)).Select(i => i.Register).Distinct().ToList();
        var varyings = written.Concat(read).Distinct().OrderBy(r => r).ToList();
        var s = new StringBuilder();
        s.Append("#ifdef VERTEX\n#version 300 es\n\n").Append(v.Declarations());
        foreach (int r in varyings) s.Append($"out highp vec4 vs_R{r};\n");
        s.Append("void main()\n{\n").Append(v.Prologue()).Append(v.Body);
        foreach (int r in varyings) s.Append($"    vs_R{r} = {(written.Contains(r) ? "o" + r : "vec4(0.0)")};\n");
        s.Append(v.Position());
        s.Append("    return;\n}\n\n#endif\n#ifdef FRAGMENT\n#version 300 es\n\nprecision highp float;\nprecision highp int;\n").Append(f.Declarations());
        foreach (int r in read) s.Append($"in highp vec4 vs_R{r};\n");
        foreach (var o in f.Dx.Outputs)
        {
            if (!o.Name.Equals("SV_Target", StringComparison.OrdinalIgnoreCase)) throw new ShaderException("unsupported output", o.Name);
            s.Append($"layout(location = {o.Index}) out highp vec4 SV_Target{o.Index};\n");
        }
        s.Append("void main()\n{\n").Append(f.Prologue()).Append(f.Body);
        foreach (var o in f.Dx.Outputs) s.Append($"    SV_Target{o.Index} = o{o.Register};\n");
        s.Append("    return;\n}\n\n#endif\n");
        channels = v.Channels;
        return s.ToString();
    }

    static bool IsPos(Dxbc.Sig s) => s.Name != null && s.Name.Equals("SV_POSITION", StringComparison.OrdinalIgnoreCase);
    static bool IsSys(Dxbc.Sig s) => s.Name.StartsWith("SV_", StringComparison.OrdinalIgnoreCase);

    const string Mtx = "hlslcc_mtx4x4";      // Unity's prefix for matrices, which it uploads as four columns

    // 5.3's matrices under their 2022 names.
    static readonly Dictionary<string, string> Renamed = new()
    {
        ["_Object2World"] = "unity_ObjectToWorld", ["_World2Object"] = "unity_WorldToObject", ["_CameraToWorld"] = "unity_CameraToWorld",
    };

    // Matrices 2022 no longer provides, built from the ones it does (arrays of columns).
    static readonly Dictionary<string, (string[] needs, string code)> Built = new()
    {
        ["glstate_matrix_mvp"] = (new[] { "unity_MatrixVP", "unity_ObjectToWorld" }, Mul("glstate_matrix_mvp", "unity_MatrixVP", "unity_ObjectToWorld")),
        ["glstate_matrix_modelview0"] = (new[] { "unity_MatrixV", "unity_ObjectToWorld" }, Mul("glstate_matrix_modelview0", "unity_MatrixV", "unity_ObjectToWorld")),
        ["glstate_matrix_invtrans_modelview0"] = (new[] { "unity_WorldToObject", "unity_MatrixInvV" },
            Mul("om_imv", "unity_WorldToObject", "unity_MatrixInvV") + Transpose("glstate_matrix_invtrans_modelview0", "om_imv")),
        ["glstate_matrix_transpose_modelview0"] = (new[] { "unity_MatrixV", "unity_ObjectToWorld" },
            Mul("om_mv", "unity_MatrixV", "unity_ObjectToWorld") + Transpose("glstate_matrix_transpose_modelview0", "om_mv")),
    };

    static string Mul(string r, string a, string b) => $"    vec4 {r}[4];\n" + string.Concat(Enumerable.Range(0, 4).Select(k =>
        $"    {r}[{k}] = {Mtx}{a}[0] * {Mtx}{b}[{k}].x + {Mtx}{a}[1] * {Mtx}{b}[{k}].y + {Mtx}{a}[2] * {Mtx}{b}[{k}].z + {Mtx}{a}[3] * {Mtx}{b}[{k}].w;\n"));

    static string Transpose(string r, string m) => $"    vec4 {r}[4];\n" + string.Concat(Enumerable.Range(0, 4).Select(k =>
        $"    {r}[{k}] = vec4({m}[0].{"xyzw"[k]}, {m}[1].{"xyzw"[k]}, {m}[2].{"xyzw"[k]}, {m}[3].{"xyzw"[k]});\n"));

    sealed class Stage(ShaderProgram prog, bool vertex)
    {
        public readonly Dxbc Dx = new(prog.Code);
        public readonly StringBuilder Body = new();
        public int Channels;
        readonly SortedDictionary<string, string> decls = new(StringComparer.Ordinal);
        readonly SortedSet<string> built = new(StringComparer.Ordinal);
        readonly HashSet<(int, int)> bools = new();       // register components holding a boolean
        bool writesZ;

        public string Declarations()
        {
            var s = new StringBuilder();
            foreach (var d in decls.Values) s.Append(d).Append('\n');
            if (vertex) foreach (var i in Dx.Inputs.DistinctBy(x => x.Register)) s.Append($"in highp vec4 {Attribute(i)};\n");
            return s.ToString();
        }

        public string Prologue()
        {
            var s = new StringBuilder();
            foreach (var b in built) s.Append(Built[b].code);
            foreach (var i in Dx.Inputs.DistinctBy(x => x.Register))
            {
                string from = vertex ? Attribute(i) : IsPos(i) ? "gl_FragCoord" : !IsSys(i) ? "vs_R" + i.Register : throw new ShaderException("unsupported input", i.Name);
                s.Append($"    vec4 v{i.Register} = {from};\n");
            }
            for (int i = 0; i < Dx.Temps; i++) s.Append($"    vec4 r{i} = vec4(0.0);\n");
            foreach (int o in Dx.Outputs.Select(x => x.Register).Distinct()) s.Append($"    vec4 o{o} = vec4(0.0);\n");
            return s.ToString();
        }

        // Whether the position's z is made from the z of Unity's projection. That z may also be used for something else only
        // (fog, as in the water's surface, whose own depth was then left as D3D's: the water was behind everything).
        bool ProjectedDepth()
        {
            int pos = Dx.Outputs.First(IsPos).Register, depth = 0;
            var from = new HashSet<(Dxbc.Kind, int, int)>();        // registers' components made from it so far
            bool Reads(Dxbc.Operand o, int c)
            {
                if (o.Kind is Dxbc.Kind.Imm or Dxbc.Kind.Null) return false;
                int k = o.Swizzle[c];
                if (o.Kind != Dxbc.Kind.CBuffer) return from.Contains((o.Kind, o.Index[0], k));
                int at = o.Index[1] * 16 + k * 4;
                return k == 2 && prog.CBuffers.TryGetValue(o.Index[0], out var l) && l.Any(m => m.Matrix && at >= m.Offset && at < m.Offset + 64
                    && (m.Name is "glstate_matrix_mvp" or "glstate_matrix_projection" or "unity_MatrixVP"));
            }
            foreach (var i in Dx.Code)
            {
                if (i.Op is "if" or "loop") depth++;
                if (i.Op is "endif" or "endloop") depth--;
                if (i.Args.Count < 2) continue;
                int outs = i.Op == "sincos" ? 2 : 1;
                var hit = new List<(Dxbc.Kind, int, int)>(); var gone = new List<(Dxbc.Kind, int, int)>();
                for (int d = 0; d < outs; d++)
                {
                    var o = i.Args[d];
                    if (o.Kind is not (Dxbc.Kind.Temp or Dxbc.Kind.Output)) continue;
                    foreach (int c in Comps(o.Mask))
                    {
                        int[] comps = i.Op switch { "dp2" => new[] { 0, 1 }, "dp3" => new[] { 0, 1, 2 }, "dp4" => new[] { 0, 1, 2, 3 }, _ => new[] { c } };
                        bool yes = !i.Op.StartsWith("sample") && i.Args.Skip(outs).Any(a => comps.Any(k => Reads(a, k)));
                        (yes ? hit : gone).Add((o.Kind, o.Index[0], c));
                    }
                }
                if (depth == 0) from.ExceptWith(gone);
                from.UnionWith(hit);
            }
            return from.Contains((Dxbc.Kind.Output, pos, 2));
        }

        // A program that computes its own depth gives D3D's [0, w]; GL wants [-w, w]. Depth from Unity's matrices is
        // right already.
        public string Position()
        {
            var p = Dx.Outputs.FirstOrDefault(IsPos);
            if (p.Name == null) throw new ShaderException("no position output");
            return $"    gl_Position = o{p.Register};\n" + (writesZ && !ProjectedDepth() ? "    gl_Position.z = 2.0 * gl_Position.z - gl_Position.w;\n" : "");
        }

        string Attribute(Dxbc.Sig i)
        {
            string n = i.Name.ToUpperInvariant();
            int bit = n switch
            {
                "POSITION" when i.Index == 0 => 0, "NORMAL" => 1, "TANGENT" => 2, "COLOR" when i.Index == 0 => 3, "TEXCOORD" when i.Index < 8 => 4 + i.Index,
                _ => throw new ShaderException("unsupported vertex input", n + i.Index),
            };
            Channels |= 1 << bit;
            return $"in_{n}{i.Index}";
        }

        // ComputeGrabScreenPos: where a program reads the copy of the screen. D3D's textures start at the top, so it has
        // (w - y) / 2; GL's start at the bottom: (w + y) / 2. Without this the copy is read upside down.
        public void FlipGrabPosition()
        {
            uint half = BitConverter.SingleToUInt32Bits(0.5f), minus = BitConverter.SingleToUInt32Bits(-0.5f);
            int n = 0;
            foreach (var i in Dx.Code.Where(i => i.Op == "mul"))
                foreach (var o in i.Args.Where(o => o.Kind == Dxbc.Kind.Imm && o.Imm.Count(x => x == half) == 2 && o.Imm.Count(x => x == minus) == 1))
                { o.Imm[Array.IndexOf(o.Imm, minus)] = half; n++; }
            if (n != 1) throw new ShaderException("screen copy: position not recognised", $"{n} candidates");
        }

        public void Run()
        {
            if (Dx.IndexableTemps) throw new ShaderException("unsupported declaration", "indexable temp");
            int indent = 1;
            for (int k = 0; k < Dx.Code.Count; k++)
            {
                var i = Dx.Code[k];
                if (i.Op == "ret") { if (k != Dx.Code.Count - 1) throw new ShaderException("early return"); continue; }
                if (i.Op is "else" or "endif" or "endloop") indent--;
                Body.Append(' ', indent * 4).Append(Statement(i)).Append('\n');
                if (i.Op is "if" or "else" or "loop") indent++;
            }
        }

        string Statement(Dxbc.Instr i)
        {
            var a = i.Args;
            string Cond() => $"({Src(a[0], 1)} {(i.NonZero ? "!=" : "==")} 0.0)";
            switch (i.Op)
            {
                case "if": return $"if {Cond()} {{";
                case "else": return "} else {";
                case "endif": case "endloop": return "}";
                case "loop": return "for (;;) {";
                case "break": return "break;";
                case "continue": return "continue;";
                case "breakc": return $"if {Cond()} break;";
                case "continuec": return $"if {Cond()} continue;";
                case "discard": return $"if {Cond()} discard;";
                case "sincos":       // both results come from the source as it was before either is written
                    return "{ vec4 a = " + Src(a[2], 15) + ";"
                        + (a[0].Kind != Dxbc.Kind.Null ? " " + Assign(a[0], $"sin(a{Sel(a[0].Mask)})", i.Sat) : "")
                        + (a[1].Kind != Dxbc.Kind.Null ? " " + Assign(a[1], $"cos(a{Sel(a[1].Mask)})", i.Sat) : "") + " }";
            }
            int m = a[0].Mask, n = Count(m);
            string V(string x) => n == 1 ? x : $"vec{n}({x})";
            string S(int k) => Src(a[k], m);
            string I(int k) => IntSrc(a[k], m);
            string Cmp(string x, string y, string op, string fn) => n == 1 ? $"({x} {op} {y} ? 1.0 : 0.0)" : $"vec{n}({fn}({x}, {y}))";
            string e = i.Op switch
            {
                "mov" => S(1),
                "add" => $"{S(1)} + {S(2)}",
                "mul" => $"{S(1)} * {S(2)}",
                "mad" => $"{S(1)} * {S(2)} + {S(3)}",
                "div" => $"{S(1)} / {S(2)}",
                "max" => $"max({S(1)}, {S(2)})",
                "min" => $"min({S(1)}, {S(2)})",
                "sqrt" => $"sqrt({S(1)})",
                "rsq" => $"inversesqrt({S(1)})",
                "rcp" => $"{V("1.0")} / {S(1)}",
                "exp" => $"exp2({S(1)})",
                "log" => $"log2({S(1)})",
                "frc" => $"fract({S(1)})",
                "round_ni" => $"floor({S(1)})",
                "round_pi" => $"ceil({S(1)})",
                "round_z" or "ftoi" or "ftou" => $"trunc({S(1)})",
                "round_ne" => $"roundEven({S(1)})",
                "dp2" => V($"dot({Src(a[1], 3)}, {Src(a[2], 3)})"),
                "dp3" => V($"dot({Src(a[1], 7)}, {Src(a[2], 7)})"),
                "dp4" => V($"dot({Src(a[1], 15)}, {Src(a[2], 15)})"),
                "lt" => Cmp(S(1), S(2), "<", "lessThan"),
                "ge" => Cmp(S(1), S(2), ">=", "greaterThanEqual"),
                "eq" => Cmp(S(1), S(2), "==", "equal"),
                "ne" => Cmp(S(1), S(2), "!=", "notEqual"),
                "ilt" or "ult" => Cmp(I(1), I(2), "<", "lessThan"),
                "ige" or "uge" => Cmp(I(1), I(2), ">=", "greaterThanEqual"),
                "ieq" => Cmp(I(1), I(2), "==", "equal"),
                "ine" => Cmp(I(1), I(2), "!=", "notEqual"),
                "movc" => n == 1 ? $"({S(1)} != 0.0 ? {S(2)} : {S(3)})" : $"mix({S(3)}, {S(2)}, notEqual({S(1)}, vec{n}(0.0)))",
                "and" => And(a, m, n),
                "or" => $"max({Cmp(S(1), V("0.0"), "!=", "notEqual")}, {Cmp(S(2), V("0.0"), "!=", "notEqual")})",
                "not" => Cmp(S(1), V("0.0"), "==", "equal"),
                "iadd" => $"{I(1)} + {I(2)}",
                "imad" => $"{I(1)} * {I(2)} + {I(3)}",
                "imax" => $"max({I(1)}, {I(2)})",
                "imin" => $"min({I(1)}, {I(2)})",
                "ineg" => $"-({I(1)})",
                "itof" or "utof" => I(1),
                "ddx" => $"dFdx({S(1)})",
                "ddy" => $"dFdy({S(1)})",
                "sample" => Sample(a, m, 'n'),
                "sample_l" => Sample(a, m, 'l'),
                "sample_b" => Sample(a, m, 'b'),
                _ => throw new ShaderException("unsupported instruction", i.Op),
            };
            bool isBool = i.Op is "lt" or "ge" or "eq" or "ne" or "ilt" or "ult" or "ige" or "uge" or "ieq" or "ine" or "or" or "not"
                || i.Op == "and" && a[1].Kind != Dxbc.Kind.Imm && a[2].Kind != Dxbc.Kind.Imm;
            if (a[0].Kind == Dxbc.Kind.Temp)
                for (int c = 0; c < 4; c++)
                    if ((m >> c & 1) != 0) { if (isBool) bools.Add((a[0].Index[0], c)); else bools.Remove((a[0].Index[0], c)); }
            return Assign(a[0], e, i.Sat);
        }

        string Assign(Dxbc.Operand d, string e, bool sat)
        {
            if (d.Kind is not (Dxbc.Kind.Temp or Dxbc.Kind.Output)) throw new ShaderException("unsupported destination", d.Kind.ToString());
            if (vertex && d.Kind == Dxbc.Kind.Output && (d.Mask & 4) != 0 && Dx.Outputs.Any(o => IsPos(o) && o.Register == d.Index[0])) writesZ = true;
            return $"{(d.Kind == Dxbc.Kind.Temp ? "r" : "o")}{d.Index[0]}{Sel(d.Mask)} = {(sat ? $"clamp({e}, 0.0, 1.0)" : e)};";
        }

        static int Count(int mask) => System.Numerics.BitOperations.PopCount((uint)mask);
        static int[] Comps(int mask) => Enumerable.Range(0, 4).Where(c => (mask >> c & 1) != 0).ToArray();
        static string Sel(int mask) => mask == 15 ? "" : "." + string.Concat(Comps(mask).Select(c => "xyzw"[c]));

        // The components of `o` that a destination with `mask` takes: a float or vecN expression.
        string Src(Dxbc.Operand o, int mask)
        {
            string e = Plain(o, Comps(mask).Select(c => o.Swizzle[c]).ToArray());
            if (o.Abs) e = $"abs({e})";
            return o.Neg ? $"(-{e})" : e;
        }

        string Plain(Dxbc.Operand o, int[] comps)
        {
            string swz = "." + string.Concat(comps.Select(c => "xyzw"[c]));
            if (swz == ".xyzw") swz = "";
            switch (o.Kind)
            {
                case Dxbc.Kind.Temp: return $"r{o.Index[0]}{swz}";
                case Dxbc.Kind.Input: return $"v{o.Index[0]}{swz}";
                case Dxbc.Kind.Output: return $"o{o.Index[0]}{swz}";
                case Dxbc.Kind.CBuffer: return Constant(o, comps);
                case Dxbc.Kind.Imm:
                    var l = comps.Select(c => Literal(o.Imm[c])).ToArray();
                    return l.Length == 1 ? l[0] : l.Distinct().Count() == 1 ? $"vec{l.Length}({l[0]})" : $"vec{l.Length}({string.Join(", ", l)})";
                default: throw new ShaderException("unsupported operand", o.Kind.ToString());
            }
        }

        // Literals carry no type: a bit pattern that is a small integer is one (as a float it would be a denormal).
        static string Literal(uint bits)
        {
            int i = (int)bits;
            if (i is > -65536 and < 65536) return i < 0 ? $"({i}.0)" : $"{i}.0";
            float f = BitConverter.UInt32BitsToSingle(bits);
            if (!float.IsFinite(f)) return $"uintBitsToFloat(0x{bits:x8}u)";
            string s = f.ToString("R", CultureInfo.InvariantCulture);
            if (!s.Contains('.') && !s.Contains('E')) s += ".0";
            return s.StartsWith('-') ? $"({s})" : s;
        }

        // A source of an integer operation: boolean components as -1 / 0.
        string IntSrc(Dxbc.Operand o, int mask)
        {
            if (o.Kind != Dxbc.Kind.Temp) return Src(o, mask);
            var comps = Comps(mask).Select(c => o.Swizzle[c]).ToArray();
            if (!comps.Any(c => bools.Contains((o.Index[0], c)))) return Src(o, mask);
            var l = comps.Select(c => (bools.Contains((o.Index[0], c)) ? "-" : "") + $"r{o.Index[0]}.{"xyzw"[c]}").ToArray();
            string e = l.Length == 1 ? $"({l[0]})" : $"vec{l.Length}({string.Join(", ", l)})";
            return o.Neg ? $"(-{e})" : e;
        }

        // boolean AND boolean, or boolean AND a literal (all bits set AND x = x).
        string And(List<Dxbc.Operand> a, int m, int n)
        {
            string B(Dxbc.Operand o) => n == 1 ? $"({Src(o, m)} != 0.0 ? 1.0 : 0.0)" : $"vec{n}(notEqual({Src(o, m)}, vec{n}(0.0)))";
            var (x, y) = a[1].Kind == Dxbc.Kind.Imm ? (a[2], a[1]) : (a[1], a[2]);
            return y.Kind == Dxbc.Kind.Imm ? $"{B(x)} * {Src(y, m)}" : $"{B(x)} * {B(y)}";
        }

        string Sample(List<Dxbc.Operand> a, int m, char mode)
        {
            if (!prog.Textures.TryGetValue(a[2].Index[0], out var t)) throw new ShaderException("unnamed texture");
            if (t.Dim == 3) throw new ShaderException("unsupported resource", "3D texture");
            bool cube = t.Dim == 4;
            decls[t.Name] = $"uniform mediump {(cube ? "samplerCube" : "sampler2D")} {t.Name};";
            string coord = Src(a[1], cube ? 7 : 3), extra = mode == 'n' ? "" : ", " + Src(a[4], 1);
            string swz = string.Concat(Comps(m).Select(k => "xyzw"[a[2].Swizzle[k]]));
            return $"{(mode == 'l' ? "textureLod" : "texture")}({t.Name}, {coord}{extra}){(swz == "xyzw" ? "" : "." + swz)}";
        }

        // cb[slot][register].comps, from the named members that live there.
        string Constant(Dxbc.Operand o, int[] comps)
        {
            int slot = o.Index[0], reg = o.Index[1];
            if (!prog.CBuffers.TryGetValue(slot, out var members)) throw new ShaderException("unnamed constant buffer", $"cb{slot}");
            var hit = comps.Select(c => Component(members, reg * 16 + c * 4)).ToArray();
            string rel = "";
            if (o.Rel[1] is { } ri)
            {
                if (hit.Any(h => h.el < 0)) throw new ShaderException("dynamic constant index", "not an array");
                rel = $" + int({Src(ri, 1)})";
            }
            var names = hit.Select(h => h.el < 0 ? h.name : $"{h.name}[{h.el}{rel}]").ToArray();
            if (names.All(x => x == names[0]))
            {
                if (hit[0].comp == "") return comps.Length == 1 ? names[0] : $"vec{comps.Length}({names[0]})";
                return $"{names[0]}.{string.Concat(hit.Select(h => h.comp))}";
            }
            return $"vec{hit.Length}({string.Join(", ", hit.Select((h, k) => names[k] + (h.comp == "" ? "" : "." + h.comp)))})";
        }

        // The member at a byte offset: its GLSL name, array element (-1: none) and component ("" for a float).
        (string name, int el, string comp) Component(List<ShaderProgram.Member> members, int off)
        {
            foreach (var mb in members)
            {
                bool arr = !mb.Matrix && mb.Rows > 1;
                int size = mb.Matrix ? 64 : arr ? mb.Rows * 16 : mb.Cols * 4, rel = off - mb.Offset;
                if (rel < 0 || rel >= size) continue;
                string c = "xyzw"[rel % 16 / 4].ToString();
                if (mb.Matrix)
                {
                    string n = Renamed.GetValueOrDefault(mb.Name, mb.Name);
                    if (Built.TryGetValue(n, out var bm))
                    {
                        built.Add(n);
                        foreach (var need in bm.needs) decls[need] = $"uniform highp vec4 {Mtx}{need}[4];";
                        return (n, rel / 16, c);
                    }
                    decls[n] = $"uniform highp vec4 {Mtx}{n}[4];";
                    return (Mtx + n, rel / 16, c);
                }
                decls[mb.Name] = $"uniform highp {(arr ? "vec4" : mb.Cols == 1 ? "float" : "vec" + mb.Cols)} {mb.Name}{(arr ? $"[{mb.Rows}]" : "")};";
                return (mb.Name, arr ? rel / 16 : -1, !arr && mb.Cols == 1 ? "" : "xyzw"[(arr ? rel % 16 : rel) / 4].ToString());
            }
            throw new ShaderException("unnamed constant", $"byte {off}");
        }
    }
}
