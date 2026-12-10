// OriPort converter. GPL-3.0-or-later.
// Converts a Unity 5.3 shader (ShaderLab text + D3D11 programs) into a Unity 2022 Shader object whose programs are
// GLSL ES 3.00 text, which the phone's own driver compiles: no Unity editor or shader compiler is involved.
using System.Globalization;
using System.Text;
using AssetsTools.NET;
using AssetsTools.NET.Extra;

static partial class Program
{
    public sealed record ShaderVariant(string[] Keywords, string Glsl, int Channels);

    /// Every pass's variants: one vertex + fragment pair per set of keywords.
    static Dictionary<ShaderLab.Pass, List<ShaderVariant>> ShaderVariants(ShaderLab sl, List<ShaderProgram> programs)
    {
        var res = new Dictionary<ShaderLab.Pass, List<ShaderVariant>>();
        foreach (var pass in sl.Subs.SelectMany(s => s.Passes))
        {
            List<ShaderProgram> Get(List<int> idx) => idx.Where(i => i < programs.Count && programs[i].Code.Length > 0).Select(i => programs[i]).ToList();
            var vps = Get(pass.Vertex); var fps = Get(pass.Fragment);
            if (vps.Count == 0 || fps.Count == 0) continue;
            ShaderProgram Best(List<ShaderProgram> l, string[] kw) =>
                l.OrderByDescending(p => p.Keywords.Intersect(kw).Count() * 2 - p.Keywords.Except(kw).Count() * 3).First();
            var list = new List<ShaderVariant>();
            foreach (var set in vps.Concat(fps).Select(p => p.Keywords).DistinctBy(k => string.Join(' ', k.OrderBy(x => x))))
                list.Add(new ShaderVariant(set, Glsl.Translate(Best(vps, set), Best(fps, set), out int ch), ch));
            res[pass] = list;
        }
        return res;
    }

    const int CidShader = 48;

    sealed partial class BundleWriter
    {
        Ref ShaderAsset(Source s, AssetExternal e)
        {
            if (e.info == null) return shader;
            if (TryExternal(e, out var ext)) return ext.IsNull ? shader : ext;
            var key = (e.file.path, e.info.PathId);
            if (map.TryGetValue(key, out var r)) return r;
            AssetTypeValueField f; string? placeholder = null;
            try
            {
                var blob = e.baseField["m_SubProgramBlob"]["Array"];
                if (blob.Value?.ValueType != AssetValueType.ByteArray) throw new ShaderException("no programs");
                var programs = ShaderProgram.Read(Lz4.Decompress(blob.AsByteArray, e.baseField["decompressedSize"].AsInt));
                f = BuildShader(new ShaderLab(e.baseField["m_Script"].AsString), programs);
            }
            catch (Exception ex) when (ex is ShaderException or InvalidDataException)
            {
                skipped.Add($"shader kept as placeholder: {ex.Message}");
                if (assets.StablePath == null) return map[key] = shader;
                f = Field(CidShader); placeholder = "Shader (placeholder)";      // other bundles reference this ID
            }
            r = Reserve(assets, e.file, e.info.PathId);
            Write(r, CidShader, f, countAs: placeholder);
            return map[key] = r;
        }

        readonly SortedDictionary<string, Ref> namedShaders = new(StringComparer.Ordinal);

        /// The shaders of `file` that the game finds by name: added to this bundle as "shader/<name>".
        public void AddNamedShaders(AssetsFileInstance file, ICollection<string> names)
        {
            foreach (var info in file.file.GetAssetsOfType(CidShader))
            {
                var bf = am.GetBaseField(file, info);
                var sl = new ShaderLab(bf["m_Script"].AsString);
                string key = "shader/" + sl.Name.ToLowerInvariant();
                if (!names.Contains(sl.Name) || namedShaders.ContainsKey(key)) continue;
                if (file.path == assets.StablePath) { namedShaders[key] = new Ref(assets, StableId(info.PathId)); continue; }
                var programs = ShaderProgram.Read(Lz4.Decompress(bf["m_SubProgramBlob"]["Array"].AsByteArray, bf["decompressedSize"].AsInt));
                namedShaders[key] = Add(assets, CidShader, BuildShader(sl, programs));
            }
        }

        static void Fill<T>(AssetTypeValueField vec, IEnumerable<T> items, Action<AssetTypeValueField, T> set)
        {
            var arr = vec["Array"]; var l = new List<AssetTypeValueField>();
            foreach (var it in items) { var x = ValueBuilder.DefaultValueFieldFromArrayTemplate(arr); set(x, it); l.Add(x); }
            arr.Children = l;
        }

        static void SetTags(AssetTypeValueField tagMap, IEnumerable<KeyValuePair<string, string>> tags) =>
            Fill(tagMap["tags"], tags, (x, t) =>
            {
                bool light = t.Key.Equals("LIGHTMODE", StringComparison.OrdinalIgnoreCase);
                x["first"].AsString = light || t.Key.Equals("QUEUE", StringComparison.OrdinalIgnoreCase) ? t.Key.ToUpperInvariant() : t.Key;
                x["second"].AsString = light ? t.Value.ToUpperInvariant() : t.Value;
            });

        AssetTypeValueField BuildShader(ShaderLab sl, List<ShaderProgram> programs)
        {
            var variants = ShaderVariants(sl, programs);
            if (variants.Count == 0) throw new ShaderException("no d3d11 programs");
            var f = Field(CidShader);
            var pf = f["m_ParsedForm"];
            pf["m_Name"].AsString = sl.Name; pf["m_FallbackName"].AsString = ""; pf["m_CustomEditorName"].AsString = "";
            Fill(pf["m_PropInfo"]["m_Props"], ShaderProps(sl, programs), SetProp);
            var keywords = variants.Values.SelectMany(v => v).SelectMany(v => v.Keywords).Distinct().OrderBy(k => k, StringComparer.Ordinal).ToList();
            Fill(pf["m_KeywordNames"], keywords, (x, k) => x.AsString = k);
            var kf = pf["m_KeywordFlags"]["Array"];
            if (kf.Value?.ValueType == AssetValueType.ByteArray) kf.AsByteArray = new byte[keywords.Count];
            else Fill(pf["m_KeywordFlags"], keywords, (x, _) => x.AsUInt = 0);

            var entries = new List<byte[]> { ParameterBlob() };
            Fill(pf["m_SubShaders"], sl.Subs.Where(x => x.Passes.Any(variants.ContainsKey)), (x, sub) =>
            {
                SetTags(x["m_Tags"], sub.Tags); x["m_LOD"].AsInt = sub.Lod;
                var passes = new List<AssetTypeValueField>();
                foreach (var pass in sub.Passes.Where(variants.ContainsKey))
                {
                    // A copy of the template shader's pass: defaults for everything not set here.
                    var p = Field(CidShader)["m_ParsedForm"]["m_SubShaders"]["Array"][0]["m_Passes"]["Array"][0];
                    p["m_EditorDataHash"]["Array"].Children = new(); p["m_NameIndices"]["Array"].Children = new();
                    var st = p["m_State"];
                    SetState(st, pass);
                    st["m_Name"].AsString = pass.Name; st["m_LOD"].AsInt = sub.Lod; st["gpuProgramID"].AsInt = passes.Count + 1;
                    SetTags(st["m_Tags"], sub.Tags.Concat(pass.Tags).GroupBy(t => t.Key).Select(g => g.Last()));
                    var list = variants[pass]; int first = entries.Count;
                    foreach (var v in list) entries.Add(ProgramBlob(v));
                    // Three hardware tiers with the same programs and an empty fourth, as Unity writes them.
                    IEnumerable<int> Tier(int t) => t == 3 ? Enumerable.Empty<int>() : Enumerable.Range(0, list.Count);
                    Fill(p["progVertex"]["m_PlayerSubPrograms"], Enumerable.Range(0, 4), (tier, t) => Fill(tier, Tier(t), (sp, i) =>
                    {
                        sp["m_BlobIndex"].AsUInt = (uint)(first + i);
                        Fill(sp["m_KeywordIndices"], list[i].Keywords.Select(k => keywords.IndexOf(k)).OrderBy(k => k), (kx, k) => kx.AsUInt = (uint)k);
                        sp["m_ShaderRequirements"].AsLong = 1; sp["m_GpuProgramType"].AsInt = 4;
                    }));
                    Fill(p["progVertex"]["m_ParameterBlobIndices"], Enumerable.Range(0, 4), (tier, t) => Fill(tier, Tier(t), (px, _) => px.AsUInt = 0));
                    foreach (var pr in new[] { "progVertex", "progFragment" })
                        Fill(p[pr]["m_SerializedKeywordStateMask"], Enumerable.Range(0, keywords.Count), (kx, k) => kx.AsUInt = (uint)k);
                    passes.Add(p);
                }
                x["m_Passes"]["Array"].Children = passes;
            });

            // The blob: u32 count, count x (offset, length, segment), the entries; LZ4.
            var ms = new MemoryStream(); var w = new BinaryWriter(ms);
            w.Write(entries.Count); int at = 4 + 12 * entries.Count;
            foreach (var e in entries) { w.Write(at); w.Write(e.Length); w.Write(0); at += e.Length; }
            foreach (var e in entries) w.Write(e);
            byte[] raw = ms.ToArray(), packed = Lz4.Compress(raw);
            void One(string name, uint v) => Fill(f[name], new[] { v }, (x, n) => x.AsUInt = n);
            void Nested(string name, uint v) => Fill(f[name], new[] { v }, (x, n) => Fill(x, new[] { n }, (y, k) => y.AsUInt = k));
            One("platforms", 9);                                  // OpenGL ES 3
            Nested("offsets", 0); Nested("compressedLengths", (uint)packed.Length); Nested("decompressedLengths", (uint)raw.Length);
            One("stageCounts", 1);
            f["compressedBlob"]["Array"].AsByteArray = packed;
            return f;
        }

        const int BlobVersion = 202012090;

        // An empty parameter list: on OpenGL ES the engine asks the driver for a program's uniforms.
        static byte[] ParameterBlob()
        {
            var ms = new MemoryStream(); var w = new BinaryWriter(ms);
            foreach (int v in new[] { BlobVersion, 2, 0, 0, 0, 0, 8 }) w.Write(v);
            w.Write(Encoding.ASCII.GetBytes("$Globals"));
            foreach (int v in new[] { 0, 0, 0, 0 }) w.Write(v);
            return ms.ToArray();
        }

        static byte[] ProgramBlob(ShaderVariant v)
        {
            var ms = new MemoryStream(); var w = new BinaryWriter(ms);
            void Str(string t) { var b = Encoding.ASCII.GetBytes(t); w.Write(b.Length); w.Write(b); while (ms.Length % 4 != 0) w.Write((byte)0); }
            foreach (int x in new[] { BlobVersion, 4, 0, 0, 0, 0, v.Keywords.Length }) w.Write(x);
            foreach (var k in v.Keywords.OrderBy(k => k, StringComparer.Ordinal)) Str(k);
            Str(v.Glsl);
            w.Write(v.Channels); w.Write(0);
            return ms.ToArray();
        }

        // Declared properties, corrected to what the programs use: a few original blocks declare another type, and
        // Unity 2022 logs an error every time such a property is set.
        static IEnumerable<ShaderLab.Prop> ShaderProps(ShaderLab sl, List<ShaderProgram> programs)
        {
            var cols = new Dictionary<string, int>(); var tex = new HashSet<string>();
            foreach (var p in programs.Where(p => p.Code.Length > 0))
            {
                foreach (var m in p.CBuffers.Values.SelectMany(m => m)) if (!m.Matrix && m.Rows <= 1) cols[m.Name] = m.Cols;
                foreach (var t in p.Textures.Values) tex.Add(t.Name);
            }
            foreach (var p in sl.Props)
            {
                bool isTex = p.Type is not ("Color" or "Vector" or "Float" or "Range" or "Int");
                if (tex.Contains(p.Name)) yield return isTex ? p : p with { Type = "2D", Texture = "white" };
                else if (cols.TryGetValue(p.Name, out int c) && (isTex || c == 1 && p.Type is "Color" or "Vector")) yield return p with { Type = c == 1 ? "Float" : isTex ? "Vector" : p.Type };
                else yield return p;
            }
        }

        static void SetProp(AssetTypeValueField x, ShaderLab.Prop p)
        {
            x["m_Name"].AsString = p.Name; x["m_Description"].AsString = p.Label;
            uint flags = 0;
            foreach (var a in p.Attributes) flags |= a switch { "HideInInspector" => 1u, "PerRendererData" => 2, "NoScaleOffset" => 4, "Normal" => 8, "HDR" => 16, "Gamma" => 32, _ => 0 };
            x["m_Flags"].AsUInt = flags;
            x["m_Type"].AsInt = p.Type switch { "Color" => 0, "Vector" => 1, "Float" or "Int" => 2, "Range" => 3, _ => 4 };
            for (int i = 0; i < 4; i++) x[$"m_DefValue[{i}]"].AsFloat = p.Values[i];
            x["m_DefTexture"]["m_DefaultName"].AsString = p.Texture;
            x["m_DefTexture"]["m_TexDim"].AsInt = p.Type.ToUpperInvariant() switch { "2D" => 2, "3D" => 3, "CUBE" => 4, _ => 1 };
        }

        static readonly string[] BlendModes = { "Zero", "One", "DstColor", "SrcColor", "OneMinusDstColor", "SrcAlpha", "OneMinusSrcColor", "DstAlpha", "OneMinusDstAlpha", "SrcAlphaSaturate", "OneMinusSrcAlpha" };
        static readonly string[] Compares = { "Off", "Never", "Less", "Equal", "LEqual", "Greater", "NotEqual", "GEqual", "Always" };
        static readonly string[] StencilOps = { "Keep", "Zero", "Replace", "IncrSat", "DecrSat", "Invert", "IncrWrap", "DecrWrap" };
        static readonly string[] BlendOps = { "Add", "Sub", "RevSub", "Min", "Max" };
        static readonly string[] OffOn = { "Off", "On" }, Culls = { "Off", "Front", "Back" };

        // A state value: a number, one of `names`, or [Property].
        static void State(AssetTypeValueField v, string arg, string[]? names = null)
        {
            arg = arg.Trim();
            if (arg.StartsWith('[')) { v["val"].AsFloat = 0; v["name"].AsString = arg.Trim('[', ']'); return; }
            int i = names == null ? -1 : Array.FindIndex(names, n => n.Equals(arg, StringComparison.OrdinalIgnoreCase));
            float num = 0;
            if (i < 0 && !float.TryParse(arg, NumberStyles.Float, CultureInfo.InvariantCulture, out num)) throw new ShaderException("unknown state", arg);
            v["val"].AsFloat = i >= 0 ? i : num; v["name"].AsString = "<noninit>";
        }

        static void SetState(AssetTypeValueField st, ShaderLab.Pass pass)
        {
            var b0 = st["rtBlend0"];
            foreach (var (n, v) in new[] { ("srcBlend", "1"), ("destBlend", "0"), ("srcBlendAlpha", "1"), ("destBlendAlpha", "0"), ("blendOp", "0"), ("blendOpAlpha", "0"), ("colMask", "15") }) State(b0[n], v);
            foreach (var (n, v) in new[] { ("zTest", "4"), ("zWrite", "1"), ("culling", "2"), ("offsetFactor", "0"), ("offsetUnits", "0"), ("alphaToMask", "0") }) State(st[n], v);
            var faces = new[] { "stencilOp", "stencilOpFront", "stencilOpBack" };
            foreach (var (cmd, a) in pass.State)
                switch (cmd)
                {
                    case "Blend":
                        if (a.Equals("Off", StringComparison.OrdinalIgnoreCase)) break;
                        var parts = a.Split(',').Select(p => p.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries)).ToArray();
                        var al = parts[^1];
                        State(b0["srcBlend"], parts[0][0], BlendModes); State(b0["destBlend"], parts[0][1], BlendModes);
                        State(b0["srcBlendAlpha"], al[0], BlendModes); State(b0["destBlendAlpha"], al[1], BlendModes);
                        break;
                    case "BlendOp": State(b0["blendOp"], a.Split(',')[0], BlendOps); State(b0["blendOpAlpha"], a.Split(',')[^1], BlendOps); break;
                    case "ColorMask":
                        State(b0["colMask"], a.StartsWith('[') || char.IsDigit(a[0]) ? a : a.Sum(c => c switch { 'R' => 8, 'G' => 4, 'B' => 2, 'A' => 1, _ => 0 }).ToString());
                        break;
                    case "ZTest": State(st["zTest"], a, Compares); break;
                    case "ZWrite": State(st["zWrite"], a, OffOn); break;
                    case "Cull": State(st["culling"], a, Culls); break;
                    case "AlphaToMask": State(st["alphaToMask"], a, OffOn); break;
                    case "Offset": State(st["offsetFactor"], a.Split(',')[0]); State(st["offsetUnits"], a.Split(',')[^1]); break;
                    case "Stencil.Ref": State(st["stencilRef"], a); break;
                    case "Stencil.ReadMask": State(st["stencilReadMask"], a); break;
                    case "Stencil.WriteMask": State(st["stencilWriteMask"], a); break;
                    case "Stencil.Comp": foreach (var o in faces) State(st[o]["comp"], a, Compares); break;
                    case "Stencil.CompFront": State(st["stencilOpFront"]["comp"], a, Compares); break;
                    case "Stencil.CompBack": State(st["stencilOpBack"]["comp"], a, Compares); break;
                    case "Stencil.Pass": foreach (var o in faces) State(st[o]["pass"], a, StencilOps); break;
                    case "Stencil.Fail": foreach (var o in faces) State(st[o]["fail"], a, StencilOps); break;
                    case "Stencil.ZFail": foreach (var o in faces) State(st[o]["zFail"], a, StencilOps); break;
                }
        }
    }
}
