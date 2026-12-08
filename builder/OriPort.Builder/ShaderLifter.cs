// OriPort Builder. GPL-3.0-or-later.
//
// lift-shaders (D14): rebuild each exported shader from its own compiled D3D11 programs.
//
// Input: an AssetRipper "Yaml Asset" shader export (per shader: the ShaderLab skeleton in m_Script, the programs in
// an LZ4 blob). For every pass, the vertex and fragment programs are disassembled with the system's
// d3dcompiler_47.dll, translated instruction by instruction into HLSL, and placed back into the skeleton as a
// CGPROGRAM block, with Unity's binding table giving every constant and texture its name. The result replaces the
// placeholder .shader of the same name in the converted project (same file, same GUID: materials keep working).
//
// Everything happens on the player's PC from their own install; the repository holds only this translator.
// Shaders it can't translate (keyword variants, unsupported instructions, SM2-only fallbacks) are left to the
// replace-shaders stand-ins and listed in the report.
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace OriPort.Builder;

public static class ShaderLifter
{
    public static int Run(string yamlDir, string assetsDir, bool dryRun, string? only = null)
    {
        if (!Directory.Exists(yamlDir)) throw new DirectoryNotFoundException(yamlDir);
        // Shader name -> yaml export file.
        var yamlByName = new Dictionary<string, string>();
        foreach (var f in Directory.EnumerateFiles(yamlDir, "*.asset", SearchOption.AllDirectories))
        {
            string head = ReadHead(f);
            var m = Regex.Match(head, @"m_Script: ""Shader \\""([^\\]+)\\""");
            if (m.Success) yamlByName.TryAdd(m.Groups[1].Value, f);
        }
        Console.WriteLine($"compiled shaders found in the yaml export: {yamlByName.Count}");

        int lifted = 0, failed = 0, missing = 0;
        var reasons = new SortedDictionary<string, int>();
        var report = new StringBuilder();
        foreach (var file in Directory.EnumerateFiles(assetsDir, "*.shader", SearchOption.AllDirectories))
        {
            if (file.Replace('\\', '/').Contains("/OriPort/")) continue;
            string text = File.ReadAllText(file);
            var nm = Regex.Match(text, "^Shader \"([^\"]+)\"", RegexOptions.Multiline);
            if (!nm.Success) continue;
            string name = nm.Groups[1].Value;
            if (only != null && !name.Contains(only)) continue;
            if (!yamlByName.TryGetValue(name, out var yaml)) { missing++; continue; }
            try
            {
                string result = LiftShader(File.ReadAllText(yaml), name);
                if (!dryRun) File.WriteAllText(file, result);
                lifted++;
            }
            catch (LiftException e)
            {
                failed++;
                reasons[e.Reason] = reasons.GetValueOrDefault(e.Reason) + 1;
                report.AppendLine($"{name}: {e.Message}");
            }
        }
        Console.WriteLine($"{(dryRun ? "would lift" : "lifted")} {lifted}, kept the stand-in for {failed}, no compiled data for {missing}");
        foreach (var kv in reasons) Console.WriteLine($"  {kv.Value,5}  {kv.Key}");
        string reportPath = Path.Combine(assetsDir, "..", "Logs", "oriport-lift-shaders.txt");
        Directory.CreateDirectory(Path.GetDirectoryName(reportPath)!);
        File.WriteAllText(reportPath, report.ToString());
        Console.WriteLine($"details: {Path.GetFullPath(reportPath)}");
        return 0;
    }

    static string ReadHead(string f)
    {
        using var r = new StreamReader(f);
        var buf = new char[4096];
        int n = r.Read(buf, 0, buf.Length);
        return new string(buf, 0, n);
    }

    sealed class LiftException : Exception
    {
        public string Reason { get; }
        public LiftException(string reason, string detail) : base($"{reason}: {detail}") { Reason = reason; }
    }

    // ---------------------------------------------------------------- shader level

    static string LiftShader(string yaml, string name)
    {
        string script = JsonUnescape(Regex.Match(yaml, @"^  m_Script: ("".*"")\s*$", RegexOptions.Multiline).Groups[1].Value);
        var blobHex = Regex.Match(yaml, @"^  m_SubProgramBlob: ([0-9a-f]+)", RegexOptions.Multiline).Groups[1].Value;
        int size = int.Parse(Regex.Match(yaml, @"^  decompressedSize: (\d+)", RegexOptions.Multiline).Groups[1].Value);
        if (blobHex.Length == 0) throw new LiftException("no programs", "empty blob");
        byte[] blob = Lz4.Decompress(Convert.FromHexString(blobHex), size);
        var programs = SplitPrograms(blob);

        // Each pass: Program "vp" { SubProgram "d3d11 " { ... GpuProgramIndex N } ... } and the same for "fp".
        var sb = new StringBuilder();
        int pos = 0;
        var passRe = new Regex(@"Program ""vp"" \{(?<vp>.*?)\n\}\nProgram ""fp"" \{(?<fp>.*?\n\})\n\}\n", RegexOptions.Singleline);
        int passNo = 0;
        foreach (Match pm in passRe.Matches(script))
        {
            var vs = PickD3D11(pm.Groups["vp"].Value).Select(i => At(programs, i)).ToList();
            var fs = PickD3D11(pm.Groups["fp"].Value).Select(i => At(programs, i)).ToList();
            string cg = LiftPass(vs, fs, passNo++);
            sb.Append(script, pos, pm.Index - pos).Append(cg);
            pos = pm.Index + pm.Length;
        }
        if (passNo == 0) throw new LiftException("no vp/fp pass", "skeleton has no program pairs");
        sb.Append(script, pos, script.Length - pos);
        string body = Regex.Replace(sb.ToString(), @"^\s*GpuProgramID \d+\s*$\n?", "", RegexOptions.Multiline);
        body = FixPropertyTypes(body, programs);
        int brace = body.IndexOf('{');
        return body[..(brace + 1)] + "\n// OriPort lifted shader (oriport-builder lift-shaders, from this install's compiled programs).\n" + body[(brace + 1)..];
    }

    // Some original Properties blocks declare a type the code doesn't use (Ori's post shader: _Intensity as a Vector
    // but set with SetFloat, _ContrastBrightUI as a texture but set with SetVector). Unity 2022 logs an error each
    // time such a property is set, so make the declaration match what the compiled programs bind.
    static string FixPropertyTypes(string shader, List<Program> programs)
    {
        var cols = new Dictionary<string, int>();
        var textures = new HashSet<string>();
        foreach (var p in programs)
        {
            foreach (var m in p.Bind.CBuffers.Values.SelectMany(x => x)) if (!m.Matrix && m.Rows <= 1) cols[m.Name] = m.Cols;
            foreach (var t in p.Bind.Textures.Values) textures.Add(t);
        }
        return Regex.Replace(shader, @"^(\s*(?:\[[^\]]*\]\s*)*)(_\w+) \(""([^""]*)"", (Vector|Color|2D|Float)\) = (.*)$", m =>
        {
            string name = m.Groups[2].Value, type = m.Groups[4].Value, head = $"{m.Groups[1].Value}{name} (\"{m.Groups[3].Value}\", ";
            if (textures.Contains(name))
                return type is "Vector" or "Color" or "Float" ? head + "2D) = \"white\" { }" : m.Value;
            if (!cols.TryGetValue(name, out int c)) return m.Value;
            if (c == 1 && type is "Vector" or "Color")
            {
                var n = Regex.Match(m.Groups[5].Value, @"-?[\d.]+");
                return head + $"Float) = {(n.Success ? n.Value : "0")}";
            }
            if (type == "2D") return c == 1 ? head + "Float) = 0" : head + "Vector) = (0,0,0,0)";
            return m.Value;
        }, RegexOptions.Multiline);
    }

    static List<int> PickD3D11(string programBlock)
    {
        var subs = Regex.Matches(programBlock, @"SubProgram ""d3d11 "" \{\s*GpuProgramIndex (\d+)", RegexOptions.Singleline);
        if (subs.Count == 0) throw new LiftException("no d3d11 program", "only older APIs (fallback shader)");
        return subs.Select(m => int.Parse(m.Groups[1].Value)).ToList();
    }

    static Program At(List<Program> programs, int i)
    {
        if (i >= programs.Count) throw new LiftException("bad program index", $"{i} of {programs.Count}");
        if (programs[i].Dxbc.Length == 0) throw new LiftException("no d3d11 program", "entry has no DXBC");
        return programs[i];
    }

    static string JsonUnescape(string quoted) => System.Text.Json.JsonSerializer.Deserialize<string>(quoted) ?? "";

    sealed class Program
    {
        public byte[] Dxbc = Array.Empty<byte>();
        public Bindings Bind = new();
        public string[] Keywords = Array.Empty<string>();
    }

    sealed class Member { public string Name = ""; public int Rows, Cols, Offset; public bool Matrix; }
    sealed class Bindings
    {
        public Dictionary<int, List<Member>> CBuffers = new();   // cb slot -> members
        public Dictionary<int, string> Textures = new();          // t register -> name
        public Dictionary<int, int> TextureDims = new();
    }

    // Programs in blob order (= GpuProgramIndex order), each with Unity's binding table that follows it.
    // The blob starts with an index: u32 count, then count x (u32 offset, u32 length), in GpuProgramIndex order.
    // A D3D11 entry holds a whole DXBC container followed by Unity's binding table; entries for older APIs
    // (D3D9 bytecode) have no DXBC and come back with an empty Dxbc.
    static List<Program> SplitPrograms(byte[] blob)
    {
        int count = BitConverter.ToInt32(blob, 0);
        if (count <= 0 || 4 + count * 8 > blob.Length) throw new LiftException("bad blob", $"program count {count}");
        var list = new List<Program>();
        for (int k = 0; k < count; k++)
        {
            int off = BitConverter.ToInt32(blob, 4 + k * 8), len = BitConverter.ToInt32(blob, 8 + k * 8);
            if (off < 0 || len < 0 || off + len > blob.Length) throw new LiftException("bad blob", $"entry {k}");
            int s = -1;
            for (int i = off; i + 28 < off + len; i++)
                if (blob[i] == 'D' && blob[i + 1] == 'X' && blob[i + 2] == 'B' && blob[i + 3] == 'C') { s = i; break; }
            var kws = EntryKeywords(blob, off, len);
            if (s < 0) { list.Add(new Program { Keywords = kws }); continue; }
            int sz = BitConverter.ToInt32(blob, s + 24);
            if (s + sz > off + len) throw new LiftException("bad blob", $"DXBC overruns entry {k}");
            list.Add(new Program { Dxbc = blob[s..(s + sz)], Bind = ParseBindings(blob, s + sz, off + len), Keywords = kws });
        }
        return list;
    }

    // Entry header: u32 Unity version, u32 program type, 2 x u32, u32 keyword count, then [u32 len][keyword][pad 4].
    static string[] EntryKeywords(byte[] b, int off, int len)
    {
        if (len < 24) return Array.Empty<string>();
        int n = BitConverter.ToInt32(b, off + 20), p = off + 24;
        if (n < 0 || n > 64) return Array.Empty<string>();
        var list = new List<string>();
        for (int i = 0; i < n && p + 4 <= off + len; i++)
        {
            int l = BitConverter.ToInt32(b, p);
            if (l <= 0 || l > 128 || p + 4 + l > off + len) break;
            list.Add(Encoding.ASCII.GetString(b, p + 4, l));
            p = (p + 4 + l + 3) / 4 * 4;
        }
        return list.ToArray();
    }

    // [u32 len][name][pad to 4][ints]. A buffer header (name, size, memberCount, ...) is followed by its members
    // (0, rows, cols, isMatrix, 1, byteOffset); textures are (0, register, sampler<<8 | dim, ...); at the end each
    // buffer name appears once more with (1, slot).
    static Bindings ParseBindings(byte[] b, int a, int z)
    {
        var recs = new List<(string name, int[] v)>();
        int k = a;
        while (k < z - 8)
        {
            int L = BitConverter.ToInt32(b, k);
            if (L > 1 && L < 96 && k + 4 + L <= z && IsName(b, k + 4, L))
            {
                string s = Encoding.ASCII.GetString(b, k + 4, L);
                int q = (k + 4 + L + 3) / 4 * 4;
                var v = new int[6];
                for (int j = 0; j < 6 && q + 4 * j + 4 <= b.Length; j++) v[j] = BitConverter.ToInt32(b, q + 4 * j);
                recs.Add((s, v));
                k = q;
            }
            else k++;
        }
        var bind = new Bindings();
        var bufferMembers = new Dictionary<string, List<Member>>();
        List<Member>? cur = null; int left = 0;
        foreach (var (s, v) in recs)
        {
            bool isBufferName = s == "$Globals" || s.StartsWith("Unity") || s.StartsWith("$");
            if (isBufferName && !bufferMembers.ContainsKey(s) && v[0] > 1)
            {
                cur = new List<Member>(); bufferMembers[s] = cur; left = v[1]; continue;
            }
            if (isBufferName && bufferMembers.TryGetValue(s, out var mem) && v[0] == 1)
            {
                bind.CBuffers[v[1]] = mem; continue;
            }
            if (cur != null && left > 0 && v[0] == 0 && v[4] == 1 && v[2] >= 1 && v[2] <= 4)
            {
                cur.Add(new Member { Name = s, Rows = v[1], Cols = v[2], Matrix = v[3] == 1, Offset = v[5] });
                left--; continue;
            }
            if (v[0] == 0 && v[1] >= 0 && v[1] < 16 && (v[2] & 0xff) is 2 or 3 or 4 && !bind.Textures.ContainsKey(v[1]))
            {
                bind.Textures[v[1]] = s; bind.TextureDims[v[1]] = v[2] & 0xff;
            }
        }
        return bind;
    }

    static bool IsName(byte[] b, int at, int len)
    {
        for (int i = 0; i < len; i++) if (b[at + i] <= 32 || b[at + i] >= 127) return false;
        return b[at] == '_' || b[at] == '$' || char.IsLetter((char)b[at]);
    }

    // ---------------------------------------------------------------- pass level

    static readonly Dictionary<string, string> BuiltinMap = new()
    {
        ["glstate_matrix_mvp"] = "UNITY_MATRIX_MVP",
        ["glstate_matrix_modelview0"] = "UNITY_MATRIX_MV",
        ["glstate_matrix_invtrans_modelview0"] = "UNITY_MATRIX_IT_MV",
        ["glstate_matrix_projection"] = "UNITY_MATRIX_P",
        ["glstate_matrix_transpose_modelview0"] = "UNITY_MATRIX_T_MV",
        ["_Object2World"] = "unity_ObjectToWorld",
        ["_World2Object"] = "unity_WorldToObject",
        ["unity_MatrixV"] = "UNITY_MATRIX_V",
        ["unity_MatrixVP"] = "UNITY_MATRIX_VP",
    };

    // Declared by Unity 2022's UnityShaderVariables.cginc: never redeclare.
    static readonly HashSet<string> Builtins = new()
    {
        "_Time", "_SinTime", "_CosTime", "unity_DeltaTime", "_WorldSpaceCameraPos", "_ProjectionParams", "_ScreenParams",
        "_ZBufferParams", "unity_OrthoParams", "unity_CameraProjection", "unity_CameraInvProjection",
        "unity_CameraWorldClipPlanes", "_WorldSpaceLightPos0", "_LightPositionRange", "unity_4LightPosX0",
        "unity_4LightPosY0", "unity_4LightPosZ0", "unity_4LightAtten0", "unity_LightColor", "unity_LightPosition",
        "unity_LightAtten", "unity_SpotDirection", "unity_SHAr", "unity_SHAg", "unity_SHAb", "unity_SHBr", "unity_SHBg",
        "unity_SHBb", "unity_SHC", "unity_ObjectToWorld", "unity_WorldToObject", "unity_LODFade",
        "unity_WorldTransformParams", "glstate_lightmodel_ambient", "unity_AmbientSky", "unity_AmbientEquator",
        "unity_AmbientGround", "unity_FogColor", "unity_FogParams", "unity_LightmapST", "unity_DynamicLightmapST",
        "unity_ColorSpaceGrey", "unity_ColorSpaceDouble", "unity_ColorSpaceDielectricSpec", "unity_ColorSpaceLuminance",
        "_LightColor0", "unity_MatrixV", "unity_MatrixVP", "unity_MatrixInvV",
    };

    static string LiftPass(List<Program> vps, List<Program> fps, int passNo)
    {
        var decls = new StringBuilder();
        var declared = new HashSet<string>();
        var allKw = vps.Concat(fps).SelectMany(p => p.Keywords).Distinct().OrderBy(k => k).ToList();
        if (fps.Count > 1 && allKw.Count == 0) throw new LiftException("keyword variants", "variants without keywords");
        if (fps.Count > 64) throw new LiftException("keyword variants", $"{fps.Count} variants");

        // Keyword groups for multi_compile: "X" with "NO_X" as a pair, any other keyword on its own ("__ X").
        var groups = new List<string[]>();
        var used = new HashSet<string>();
        foreach (var k in allKw)
        {
            if (used.Contains(k)) continue;
            string other = k.StartsWith("NO_") ? k[3..] : "NO_" + k;
            if (allKw.Contains(other)) { groups.Add(new[] { k, other }); used.Add(other); }
            else groups.Add(new[] { "__", k });
            used.Add(k);
        }

        var code = new StringBuilder();
        string firstBody = "";
        for (int i = 0; i < fps.Count; i++)
        {
            var fp = fps[i];
            // The vertex variant with the same keywords, else the one sharing the most, else the only one.
            var vp = vps.OrderByDescending(v => v.Keywords.Intersect(fp.Keywords).Count() * 2 - v.Keywords.Except(fp.Keywords).Count()).First();
            var v = new Translator(Disassemble(vp.Dxbc), vp.Bind, isVertex: true, declared, decls);
            var f = new Translator(Disassemble(fp.Dxbc), fp.Bind, isVertex: false, declared, decls);
            string body = v.Translate() + f.Translate();
            if (fps.Count == 1) { code.Append(body); break; }
            if (i == 0) firstBody = body;
            string cond = Condition(fp.Keywords, groups);
            code.Append(i == 0 ? "#if " : "#elif ").AppendLine(cond.Length > 0 ? cond : "1");
            code.Append(body);
        }
        // Combinations the game never compiled (e.g. fog modes Unity adds) take the first variant.
        if (fps.Count > 1) code.AppendLine("#else").Append(firstBody).AppendLine("#endif");

        var sb = new StringBuilder();
        sb.AppendLine("CGPROGRAM");
        sb.AppendLine("#pragma vertex oriport_vert");
        sb.AppendLine("#pragma fragment oriport_frag");
        sb.AppendLine("#pragma target 3.0");
        if (fps.Count > 1) foreach (var g in groups) sb.AppendLine("#pragma multi_compile " + string.Join(' ', g));
        sb.AppendLine("#include \"UnityCG.cginc\"");
        sb.Append(decls);
        sb.Append(code);
        sb.AppendLine("ENDCG");
        return sb.ToString();
    }

    static string Condition(string[] kws, List<string[]> groups)
    {
        var parts = new List<string>();
        foreach (var g in groups)
        {
            string? have = g.FirstOrDefault(k => k != "__" && kws.Contains(k));
            if (have != null) parts.Add($"defined({have})");
            else if (g[0] == "__") parts.Add($"!defined({g[1]})");
        }
        return string.Join(" && ", parts);
    }

    static string FirstCode(string asm) => asm.Split('\n').FirstOrDefault(l => l.Length > 0 && !l.StartsWith("//"))?.Trim() ?? "";

    sealed class Translator
    {
        readonly string _asm; readonly Bindings _b; readonly bool _vs;
        readonly HashSet<string> _declared; readonly StringBuilder _decls;
        readonly string _sfx;
        readonly List<(string sem, int idx, int reg, string mask)> _in = new(), _out = new();
        public Translator(string asm, Bindings b, bool isVertex, HashSet<string> declared, StringBuilder decls)
        { _asm = asm; _b = b; _vs = isVertex; _declared = declared; _decls = decls; _sfx = isVertex ? "v" : "f"; }

        public string Translate()
        {
            ParseSignatures();
            var body = new StringBuilder();
            int temps = 0, indent = 1;
            var lines = _asm.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0 && !l.StartsWith("//")).ToList();
            for (int li = 0; li < lines.Count; li++)
            {
                string line = lines[li];
                if (Regex.IsMatch(line, @"^(vs|ps)_\d_\d$")) continue;
                if (line.StartsWith("dcl_temps ")) { temps = int.Parse(line[10..]); continue; }
                if (line.StartsWith("dcl_immediateConstantBuffer") || line.StartsWith("dcl_indexableTemp"))
                    throw new LiftException("unsupported declaration", line.Split(' ')[0]);
                if (line.StartsWith("dcl_")) continue;
                if (line == "ret") { if (li != lines.Count - 1) throw new LiftException("early return", line); continue; }
                string stmt = Instruction(line, ref indent);
                if (stmt.Length > 0) body.Append(new string(' ', indent * 2)).AppendLine(stmt);
            }

            var sb = new StringBuilder();
            string inStruct = $"oriport_in_{_sfx}", outStruct = $"oriport_out_{_sfx}";
            sb.AppendLine($"struct {inStruct} {{");
            foreach (var s in _in) sb.AppendLine($"  float4 v{s.reg} : {Semantic(s.sem, s.idx, input: true)};");
            sb.AppendLine("};");
            sb.AppendLine($"struct {outStruct} {{");
            foreach (var s in _out) sb.AppendLine($"  float4 o{s.reg} : {Semantic(s.sem, s.idx, input: false)};");
            sb.AppendLine("};");
            sb.AppendLine($"{outStruct} {(_vs ? "oriport_vert" : "oriport_frag")} ({inStruct} IN) {{");
            foreach (var s in _in) sb.AppendLine($"  float4 v{s.reg} = IN.v{s.reg};");
            for (int i = 0; i < temps; i++) sb.AppendLine($"  float4 r{i} = 0;");
            foreach (var s in _out) sb.AppendLine($"  float4 o{s.reg} = 0;");
            sb.Append(body);
            sb.AppendLine($"  {outStruct} OUT;");
            sb.Append(DepthFix(body.ToString()));
            foreach (var s in _out) sb.AppendLine($"  OUT.o{s.reg} = o{s.reg};");
            sb.AppendLine("  return OUT;");
            sb.AppendLine("}");
            return sb.ToString();
        }

        // The original programs target D3D11 in Unity 5.3: clip z in [0, w], 0 = near. When a program writes its own
        // depth (instead of taking it from the projection matrix, whose depth row Unity 2022 already adapts),
        // convert it to the platform: reversed Z (D3D11/Vulkan/Metal, 1 = near) or GL's [-w, w].
        string DepthFix(string body)
        {
            if (!_vs) return "";
            var pos = _out.FirstOrDefault(o => o.sem.ToUpperInvariant() == "SV_POSITION");
            if (pos.sem == null) return "";
            string o = $"o{pos.reg}";
            bool writesZ = new Regex(@"(^|\s)" + o + @"\.[xyw]*z[xyw]* = ", RegexOptions.Multiline).IsMatch(body);
            bool usesProjectionDepth = body.Contains("UNITY_MATRIX_MVP[2]") || body.Contains("UNITY_MATRIX_P[2]") || body.Contains("UNITY_MATRIX_VP[2]");
            if (!writesZ || usesProjectionDepth) return "";
            return $"#if defined(UNITY_REVERSED_Z)\n  {o}.z = {o}.w - {o}.z;\n" +
                   $"#elif defined(SHADER_API_GLES3) || defined(SHADER_API_GLES) || defined(SHADER_API_GLCORE)\n" +
                   $"  {o}.z = 2.0 * {o}.z - {o}.w;\n#endif\n";
        }

        string Semantic(string sem, int idx, bool input)
        {
            switch (sem.ToUpperInvariant() == "SV_POSITION" ? "SV_POSITION" : sem)
            {
                case "SV_POSITION": return input && !_vs ? "SV_POSITION" : "SV_POSITION";
                case "SV_Target": return $"SV_Target{idx}";
                case "POSITION": return idx == 0 ? "POSITION" : $"POSITION{idx}";
                case "TEXCOORD": return $"TEXCOORD{idx}";
                case "COLOR": return idx == 0 ? "COLOR" : $"COLOR{idx}";
                case "NORMAL": return "NORMAL";
                case "TANGENT": return "TANGENT";
                case "SV_VertexID": case "SV_IsFrontFace":
                default: throw new LiftException("unsupported semantic", sem);
            }
        }

        void ParseSignatures()
        {
            List<(string, int, int, string)>? cur = null;
            foreach (var raw in _asm.Split('\n'))
            {
                string l = raw.Trim();
                if (l.StartsWith("// Input signature")) { cur = _in; continue; }
                if (l.StartsWith("// Output signature")) { cur = _out; continue; }
                if (cur == null) continue;
                var m = Regex.Match(l, @"^//\s+(\w+)\s+(\d+)\s+([xyzw]+)\s+(\d+)\s+(\w+)\s+(\w+)");
                if (m.Success)
                {
                    int reg = int.Parse(m.Groups[4].Value);
                    if (!cur.Any(x => x.Item3 == reg)) cur.Add((m.Groups[1].Value, int.Parse(m.Groups[2].Value), reg, m.Groups[3].Value));
                }
                else if (!l.StartsWith("//") || l.Length < 3 || l.StartsWith("// ----") || l.StartsWith("// Name")) { if (!l.StartsWith("//")) cur = null; }
            }
            // A fragment program's SV_POSITION input is not needed by most; keep it (Unity provides it).
        }

        // ------------------------------------------------ instructions

        string Instruction(string line, ref int indent)
        {
            var sp = line.IndexOf(' ');
            string op = sp < 0 ? line : line[..sp];
            var args = sp < 0 ? new List<string>() : SplitArgs(line[(sp + 1)..]);
            bool sat = op.EndsWith("_sat");
            string bop = sat ? op[..^4] : op;
            bop = bop.Replace("_pp", "");

            switch (bop)
            {
                case "if_nz": indent++; return $"if ({Scalar(args[0])} != 0) {{";
                case "if_z": indent++; return $"if ({Scalar(args[0])} == 0) {{";
                case "else": return "} else {";
                case "endif": indent--; return "}";
                case "loop": indent++; return "[loop] for (;;) {";
                case "endloop": indent--; return "}";
                case "breakc_nz": return $"if ({Scalar(args[0])} != 0) break;";
                case "breakc_z": return $"if ({Scalar(args[0])} == 0) break;";
                case "break": return "break;";
                case "discard_nz": return $"if ({Scalar(args[0])} != 0) discard;";
                case "discard_z": return $"if ({Scalar(args[0])} == 0) discard;";
                case "sincos":
                {
                    var src = Src(args[2]);
                    var s = new StringBuilder("{ float4 _a = " + src + ";");
                    if (args[0] != "null") s.Append(' ').Append(Assign(args[0], "sin(_a)", sat));
                    if (args[1] != "null") s.Append(' ').Append(Assign(args[1], "cos(_a)", sat));
                    return s.Append(" }").ToString();
                }
            }

            string expr = bop switch
            {
                "mov" => Src(args[1]),
                "add" => $"({Src(args[1])} + {Src(args[2])})",
                "mul" => $"({Src(args[1])} * {Src(args[2])})",
                "mad" => $"({Src(args[1])} * {Src(args[2])} + {Src(args[3])})",
                "div" => $"({Src(args[1])} / {Src(args[2])})",
                "max" => $"max({Src(args[1])}, {Src(args[2])})",
                "min" => $"min({Src(args[1])}, {Src(args[2])})",
                "sqrt" => $"sqrt({Src(args[1])})",
                "rsq" => $"rsqrt({Src(args[1])})",
                "rcp" => $"(1.0 / {Src(args[1])})",
                "exp" => $"exp2({Src(args[1])})",
                "log" => $"log2({Src(args[1])})",
                "frc" => $"frac({Src(args[1])})",
                "round_ni" => $"floor({Src(args[1])})",
                "round_pi" => $"ceil({Src(args[1])})",
                "round_z" => $"trunc({Src(args[1])})",
                "round_ne" => $"round({Src(args[1])})",
                "dp2" => $"(float4)dot(({Src(args[1])}).xy, ({Src(args[2])}).xy)",
                "dp3" => $"(float4)dot(({Src(args[1])}).xyz, ({Src(args[2])}).xyz)",
                "dp4" => $"(float4)dot({Src(args[1])}, {Src(args[2])})",
                "lt" => $"(float4)({Src(args[1])} < {Src(args[2])})",
                "ge" => $"(float4)({Src(args[1])} >= {Src(args[2])})",
                "eq" => $"(float4)({Src(args[1])} == {Src(args[2])})",
                "ne" => $"(float4)({Src(args[1])} != {Src(args[2])})",
                "movc" => $"lerp({Src(args[3])}, {Src(args[2])}, (float4)({Src(args[1])} != 0))",
                "and" => And(args),
                // Integers are kept as plain numbers in float registers. A D3D boolean is an integer -1 (all bits
                // set) or 0; ours are 1.0 / 0.0, so integer ops read boolean components as their integer value.
                "iadd" => $"({IntSrc(args[1])} + {IntSrc(args[2])})",
                "ineg" => $"(-{IntSrc(args[1])})",
                "itof" or "utof" => IntSrc(args[1]),
                "ftoi" or "ftou" => $"trunc({Src(args[1])})",
                "ilt" or "ult" => $"(float4)({IntSrc(args[1])} < {IntSrc(args[2])})",
                "ige" or "uge" => $"(float4)({IntSrc(args[1])} >= {IntSrc(args[2])})",
                "ieq" => $"(float4)({IntSrc(args[1])} == {IntSrc(args[2])})",
                "ine" => $"(float4)({IntSrc(args[1])} != {IntSrc(args[2])})",
                "deriv_rtx" or "deriv_rtx_coarse" or "deriv_rtx_fine" => $"ddx({Src(args[1])})",
                "deriv_rty" or "deriv_rty_coarse" or "deriv_rty_fine" => $"ddy({Src(args[1])})",
                "sample" => Sample(args, null),
                "sample_l" => Sample(args, "l"),
                "sample_b" => Sample(args, "b"),
                _ => throw new LiftException("unsupported instruction", bop),
            };
            TrackKind(args[0], bop is "lt" or "ge" or "eq" or "ne" or "ilt" or "ult" or "ige" or "uge" or "ieq" or "ine"
                || (bop == "and" && !Regex.IsMatch(args[2].Trim(), @"^l\(")));
            return Assign(args[0], expr, sat);
        }

        // Register components that currently hold a boolean (1.0 / 0.0 here, -1 / 0 as a D3D integer).
        readonly HashSet<string> _bools = new();

        void TrackKind(string dst, bool isBool)
        {
            var m = Regex.Match(dst.Trim(), @"^r(\d+)(?:\.([xyzw]+))?$");
            if (!m.Success) return;
            foreach (char c in m.Groups[2].Success ? m.Groups[2].Value : "xyzw")
            {
                string k = $"r{m.Groups[1].Value}.{c}";
                if (isBool) _bools.Add(k); else _bools.Remove(k);
            }
        }

        // A source operand for an integer instruction: boolean components become -1 / 0.
        string IntSrc(string op)
        {
            string t = op.Trim();
            bool neg = t.StartsWith("-");
            if (neg) t = t[1..];
            var m = Regex.Match(t, @"^r(\d+)(?:\.([xyzw]+))?$");
            if (!m.Success) return Src(op);
            string swz = Swizzle4(m.Groups[2].Success ? m.Groups[2].Value : "xyzw");
            if (!swz.Any(c => _bools.Contains($"r{m.Groups[1].Value}.{c}"))) return Src(op);
            var comps = swz.Select(c => _bools.Contains($"r{m.Groups[1].Value}.{c}")
                ? $"(-r{m.Groups[1].Value}.{c})" : $"r{m.Groups[1].Value}.{c}");
            string e = $"float4({string.Join(", ", comps)})";
            return neg ? $"(-{e})" : e;
        }

        // Booleans are kept as 1.0 / 0.0 (comparisons produce them), so "and" is a logical AND: with another
        // boolean register, or with a literal mask per component (0 = false, 1.0 / 0x3f800000 = the boolean itself).
        string And(List<string> a)
        {
            string other = a[2].Trim();
            var lit = Regex.Match(other, @"^l\((.*)\)$");
            if (!lit.Success)
                return $"((float4)({Src(a[1])} != 0) * (float4)({Src(other)} != 0))";
            var parts = lit.Groups[1].Value.Split(',').Select(x => x.Trim()).ToList();
            while (parts.Count < 4) parts.Add(parts[^1]);
            // A true mask (all bits set) AND a literal's bits gives the literal: condition * value.
            var mask = parts.Select(Literal).ToList();
            return $"((float4)({Src(a[1])} != 0) * float4({string.Join(", ", mask)}))";
        }

        string Sample(List<string> a, string? mode)
        {
            var tm = Regex.Match(a[2], @"^t(\d+)(\.[xyzw]+)?$");
            if (!tm.Success) throw new LiftException("unsupported resource", a[2]);
            int reg = int.Parse(tm.Groups[1].Value);
            if (!_b.Textures.TryGetValue(reg, out var name)) throw new LiftException("unnamed texture", "t" + reg);
            int dim = _b.TextureDims.GetValueOrDefault(reg, 2);
            bool cube = dim == 4;
            if (dim == 3) throw new LiftException("unsupported resource", "3D texture");
            Declare(name, cube ? $"samplerCUBE {name};" : $"sampler2D {name};");
            string coord = Src(a[1]);
            string swz = Swizzle4(tm.Groups[2].Success ? tm.Groups[2].Value[1..] : "xyzw");
            string c = cube ? $"({coord}).xyz" : $"({coord}).xy";
            string call = mode switch
            {
                null => cube ? $"texCUBE({name}, {c})" : $"tex2D({name}, {c})",
                "l" => cube ? $"texCUBElod({name}, float4({c}, {Scalar(a[4])}))" : $"tex2Dlod({name}, float4({c}, 0, {Scalar(a[4])}))",
                _ => cube ? $"texCUBEbias({name}, float4({c}, {Scalar(a[4])}))" : $"tex2Dbias({name}, float4({c}, 0, {Scalar(a[4])}))",
            };
            return $"({call}).{swz}";
        }

        string Assign(string dst, string expr, bool sat)
        {
            var m = Regex.Match(dst, @"^([ro])(\d+)(?:\.([xyzw]+))?$");
            if (!m.Success) throw new LiftException("unsupported destination", dst);
            string mask = m.Groups[3].Success ? m.Groups[3].Value : "xyzw";
            string e = sat ? $"saturate({expr})" : expr;
            return $"{m.Groups[1].Value}{m.Groups[2].Value}.{mask} = ({e}).{mask};";
        }

        string Scalar(string operand) => $"({Src(operand)}).x";

        static string Swizzle4(string s) => s.Length >= 4 ? s[..4] : s + new string(s[^1], 4 - s.Length);

        // Any source operand as a float4 expression, with -, |abs| modifiers.
        string Src(string op)
        {
            op = op.Trim();
            bool neg = false, abs = false;
            if (op.StartsWith("-")) { neg = true; op = op[1..]; }
            if (op.StartsWith("|") && op.EndsWith("|")) { abs = true; op = op[1..^1]; }
            string e = Operand(op);
            if (abs) e = $"abs({e})";
            if (neg) e = $"(-{e})";
            return e;
        }

        string Operand(string op)
        {
            Match m;
            if ((m = Regex.Match(op, @"^l\((.*)\)$")).Success)
            {
                var parts = m.Groups[1].Value.Split(',').Select(p => Literal(p.Trim())).ToList();
                if (parts.Count == 1) return $"((float4){parts[0]})";
                while (parts.Count < 4) parts.Add(parts[^1]);
                return $"float4({string.Join(", ", parts)})";
            }
            if ((m = Regex.Match(op, @"^([rvo])(\d+)(?:\.([xyzw]+))?$")).Success)
            {
                string reg = m.Groups[1].Value == "o" ? "o" : m.Groups[1].Value;
                return $"{reg}{m.Groups[2].Value}.{Swizzle4(m.Groups[3].Success ? m.Groups[3].Value : "xyzw")}";
            }
            if ((m = Regex.Match(op, @"^cb(\d+)\[(\d+)\](?:\.([xyzw]+))?$")).Success)
                return Constant(int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value), Swizzle4(m.Groups[3].Success ? m.Groups[3].Value : "xyzw"));
            if (Regex.IsMatch(op, @"^cb\d+\[")) throw new LiftException("dynamic constant index", op);
            throw new LiftException("unsupported operand", op);
        }

        static string Literal(string p)
        {
            if (p.StartsWith("0x")) return BitConverter.Int32BitsToSingle(int.Parse(p[2..], NumberStyles.HexNumber)).ToString("R", CultureInfo.InvariantCulture);
            if (double.TryParse(p, NumberStyles.Float, CultureInfo.InvariantCulture, out var d))
                return d.ToString("R", CultureInfo.InvariantCulture) + (p.Contains('.') || p.Contains('e') ? "" : ".0");
            throw new LiftException("unsupported literal", p);
        }

        // cbX[reg].swz -> float4 built from the named members that live in that register.
        string Constant(int slot, int reg, string swz)
        {
            if (!_b.CBuffers.TryGetValue(slot, out var members)) throw new LiftException("unnamed constant buffer", "cb" + slot);
            var comps = new string[4];
            for (int i = 0; i < 4; i++)
            {
                int comp = "xyzw".IndexOf(swz[i]);
                int byteOff = reg * 16 + comp * 4;
                comps[i] = ComponentAt(members, byteOff) ?? throw new LiftException("unnamed constant", $"cb{slot}[{reg}].{swz[i]}");
            }
            return $"float4({string.Join(", ", comps)})";
        }

        string? ComponentAt(List<Member> members, int byteOff)
        {
            foreach (var mbr in members)
            {
                int size = mbr.Matrix ? 64 : (mbr.Rows > 1 ? mbr.Rows * 16 : mbr.Cols * 4);
                if (byteOff < mbr.Offset || byteOff >= mbr.Offset + size) continue;
                int rel = byteOff - mbr.Offset;
                string name = BuiltinMap.GetValueOrDefault(mbr.Name, mbr.Name);
                if (mbr.Matrix)
                {
                    // D3D11 stores matrices column by column: register k = column k, component c = row c.
                    int col = rel / 16, row = rel % 16 / 4;
                    DeclareMember(mbr, name);
                    return $"{name}[{row}][{col}]";
                }
                if (mbr.Rows > 1)
                {
                    int el = rel / 16, c = rel % 16 / 4;
                    DeclareMember(mbr, name);
                    return $"{name}[{el}].{"xyzw"[c]}";
                }
                DeclareMember(mbr, name);
                int ci = rel / 4;
                return mbr.Cols == 1 ? name : $"{name}.{"xyzw"[ci]}";
            }
            return null;
        }

        void DeclareMember(Member mbr, string name)
        {
            if (BuiltinMap.ContainsKey(mbr.Name) || Builtins.Contains(name) || name.StartsWith("UNITY_MATRIX")) return;
            string type = mbr.Matrix ? "float4x4" : mbr.Cols == 1 ? "float" : $"float{mbr.Cols}";
            string arr = !mbr.Matrix && mbr.Rows > 1 ? $"[{mbr.Rows}]" : "";
            Declare(name, $"{type} {name}{arr};");
        }

        void Declare(string name, string decl)
        {
            if (_declared.Add(name)) _decls.AppendLine(decl);
        }

        static List<string> SplitArgs(string s)
        {
            var list = new List<string>(); int depth = 0, start = 0;
            for (int i = 0; i < s.Length; i++)
            {
                if (s[i] == '(' || s[i] == '[') depth++;
                else if (s[i] == ')' || s[i] == ']') depth--;
                else if (s[i] == ',' && depth == 0) { list.Add(s[start..i].Trim()); start = i + 1; }
            }
            list.Add(s[start..].Trim());
            return list;
        }
    }

    // ---------------------------------------------------------------- D3DDisassemble (d3dcompiler_47.dll)

    [ComImport, Guid("8BA5FB08-5195-40e2-AC58-0D989C3A0102"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ID3DBlob { [PreserveSig] IntPtr GetBufferPointer(); [PreserveSig] UIntPtr GetBufferSize(); }

    [DllImport("d3dcompiler_47.dll", CallingConvention = CallingConvention.Winapi)]
    static extern int D3DDisassemble(byte[] src, UIntPtr size, uint flags, string? comments, out ID3DBlob disasm);

    static string Disassemble(byte[] dxbc)
    {
        int hr = D3DDisassemble(dxbc, (UIntPtr)dxbc.Length, 0, null, out var blob);
        if (hr != 0) throw new LiftException("disassembly failed", $"HRESULT 0x{hr:x8}");
        try
        {
            int n = (int)blob.GetBufferSize();
            return Marshal.PtrToStringAnsi(blob.GetBufferPointer(), n).TrimEnd('\0');
        }
        finally { Marshal.ReleaseComObject(blob); }
    }
}

/// <summary>LZ4 block format decompression (as used by Unity for shader blobs).</summary>
public static class Lz4
{
    public static byte[] Decompress(byte[] src, int outSize)
    {
        var dst = new byte[outSize];
        int s = 0, d = 0;
        while (s < src.Length)
        {
            int token = src[s++];
            int lit = token >> 4;
            if (lit == 15) { int b; do { b = src[s++]; lit += b; } while (b == 255); }
            Buffer.BlockCopy(src, s, dst, d, lit); s += lit; d += lit;
            if (s >= src.Length) break;
            int offset = src[s] | src[s + 1] << 8; s += 2;
            int len = token & 15;
            if (len == 15) { int b; do { b = src[s++]; len += b; } while (b == 255); }
            len += 4;
            int from = d - offset;
            for (int i = 0; i < len; i++) dst[d++] = dst[from + i];
        }
        if (d != outSize) throw new InvalidDataException($"LZ4: got {d} bytes, expected {outSize}");
        return dst;
    }
}
