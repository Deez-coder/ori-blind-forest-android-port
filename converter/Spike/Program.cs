// OriPort converter spike (D15). GPL-3.0-or-later.
// Question: can a Unity 5.3 asset from the player's files be written, in plain C# (no Unity Editor), into a
// Unity 2022.3 bundle that the 2022 engine loads?
// Step 1: Texture2D. Reads a texture from a 5.3 .assets file (decodes DXT etc. to RGBA), puts it into the
// placeholder texture of a template bundle built by OriPort with Unity 2022.3, writes a new bundle.
//
// usage: spike texture <classdata.tpk> <5.3 .assets file> <texture name> <template bundle> <out bundle>
using AssetsTools.NET;
using AssetsTools.NET.Extra;
using AssetsTools.NET.Texture;

static partial class Program
{
    static int Main(string[] args)
    {
        if (args.Length >= 6 && args[0] == "mesh") return Mesh(args[1], args[2], args[3], args[4], args[5]);
        if (args.Length >= 6 && args[0] == "prefab") return Prefab(args[1], args[2], args[3], args[4], args[5], args.Length > 6 ? args[6] : null);
        if (args.Length >= 3 && args[0] == "find") return Find(args[1], args[2], args.Length > 3 ? args[3] : null);
        if (args.Length >= 3 && args[0] == "ilcheck") return IlCheck(args[1], args.Skip(2).ToArray());
        if (args.Length >= 3 && args[0] == "ilpatch") return IlPatch(args);
        if (args.Length >= 3 && args[0] == "ildump") return IlDump(args[1], args[2], args.Length > 3 ? args[3] : null);
        if (args.Length >= 4 && args[0] == "monos") return Monos(args[1], args[2], args[3], args.Length > 4 ? args[4] : null);
        if (args.Length >= 3 && args[0] == "classes") return Classes(args[1], args[2], args.Length > 3 ? args[3] : "level*");
        if (args.Length >= 8 && args[0] == "scene") return Scene(args[1], args[2], args[3], args[4], args[5], args[6], args[7], args.Length > 8 ? args[8] : null);
        if (args.Length >= 3 && args[0] == "bundleinfo") return BundleInfo(args[1], args[2]);
        if (args.Length >= 6 && args[0] == "shared") return Shared(args[1], args[2], args[3], args[4], args[5], args.Length > 6 ? args[6] : null);
        if (args.Length >= 2 && args[0] == "loadorder") return LoadOrder(args[1]);
        if (args.Length >= 5 && args[0] == "preload") return Preload(args[1], args[2], args[3], args[4]);
        if (args.Length >= 4 && args[0] == "shaderblob") return ShaderBlob(args[1], args[2], args[3]);
        if (args.Length >= 3 && args[0] == "glsltest") return GlslTest(args[1], args[2]);
        if (args.Length >= 4 && args[0] == "shadersurvey") return ShaderSurvey(args[1], args[2], args[3]);
        if (args.Length >= 5 && args[0] == "preloadall") return PreloadAll(args[1], args[2], args[3], args[4]);
        if (args.Length >= 5 && args[0] == "preloadres") return PreloadResources(args[1], args[2], args[3], args[4]);
        if (args.Length >= 4 && args[0] == "icons") return Icons(args[1], args[2], args[3]);
        if (args.Length >= 3 && args[0] == "pack") return Pack(args[1], args[2]);
        if (args.Length >= 5 && args[0] == "sceneres") return SceneRes(args[1], args[2], args[3], args[4].Split(','));
        if (args.Length >= 2 && args[0] == "fixblocks") return FixBlocks(args[1]);
        if (args.Length >= 2 && args[0] == "blocks") return Blocks(args[1], args.Length > 2 ? args[2] : null, args.Length > 3 ? long.Parse(args[3]) : 0);
        if (args.Length >= 4 && args[0] == "clipinfo") return ClipInfo(args[1], args[2], args[3].Split(','));
        if (args.Length >= 4 && args[0] == "slimcheck") return SlimCheck(args[1], args[2], args[3]);
        if (args.Length >= 4 && args[0] == "whouses") return WhoUses(args[1], args[2], args[3].Split(','));
        if (args.Length >= 5 && args[0] == "scenecost") return SceneCost(args[1], args[2], args[3], args[4].Split(','));
        if (args.Length >= 4 && args[0] == "slim") return Slim(args[1], args[2], args[3] == "tree", args.Length > 6 ? args[5] : null, args.Length > 6 ? args[6] : null);
        if (args.Length >= 3 && args[0] == "scenedeps") return SceneDeps(args[1], args[2]);
        if (args.Length >= 4 && args[0] == "install") return Install(args);
        if (args.Length >= 2 && args[0] == "codeupdate") return CodeUpdate(args[1]);
        if (args.Length >= 2 && args[0] == "metasize") return MetaSize(args[1], args.Length > 2 ? int.Parse(args[2]) : 1);
        if (args.Length >= 3 && args[0] == "verify") return Verify(args[1], args[2]);
        if (args.Length >= 4 && args[0] == "dump") return Dump(args[1], args[2], args[3], args.Length > 4 ? args[4] : null);
        if (args.Length < 6 || args[0] != "texture")
        {
            Console.Error.WriteLine("usage: spike texture <classdata.tpk> <assets> <texture name> <template bundle> <out bundle>");
            return 2;
        }
        string tpk = args[1], src = args[2], texName = args[3], template = args[4], output = args[5];

        var am = new AssetsManager();
        am.LoadClassPackage(tpk);

        // --- read the 5.3 texture
        var srcInst = am.LoadAssetsFile(src, true);
        am.LoadClassDatabaseFromPackage(srcInst.file.Metadata.UnityVersion);
        Console.WriteLine($"source: Unity {srcInst.file.Metadata.UnityVersion}, {srcInst.file.AssetInfos.Count} objects");
        AssetTypeValueField? srcTex = null;
        foreach (var info in srcInst.file.GetAssetsOfType(AssetClassID.Texture2D))
        {
            var f = am.GetBaseField(srcInst, info);
            if (f["m_Name"].AsString == texName) { srcTex = f; break; }
        }
        if (srcTex == null) { Console.Error.WriteLine($"texture not found: {texName}"); return 1; }
        var tf = TextureFile.ReadTextureFile(srcTex);
        tf.FillPictureData(srcInst);                      // reads the pixels (from the .resS stream if needed)
        byte[] bgra = tf.DecodeTextureRaw(tf.pictureData); // decoded to BGRA32, rows bottom-up like Unity
        Console.WriteLine($"texture {texName}: {tf.m_Width}x{tf.m_Height}, format {(TextureFormat)tf.m_TextureFormat}, decoded {bgra.Length} bytes");
        // Unity's RGBA32 wants R,G,B,A order.
        for (int i = 0; i < bgra.Length; i += 4) (bgra[i], bgra[i + 2]) = (bgra[i + 2], bgra[i]);

        // --- open the 2022.3 template bundle and its serialized file
        var bun = am.LoadBundleFile(template, true);
        var inst = am.LoadAssetsFileFromBundle(bun, 0, false);
        Console.WriteLine($"template: Unity {inst.file.Metadata.UnityVersion}, type tree {inst.file.Metadata.TypeTreeEnabled}");
        var texInfo = inst.file.GetAssetsOfType(AssetClassID.Texture2D).First();
        var tex = am.GetBaseField(inst, texInfo);

        tex["m_Name"].AsString = texName;
        tex["m_Width"].AsInt = tf.m_Width;
        tex["m_Height"].AsInt = tf.m_Height;
        tex["m_TextureFormat"].AsInt = (int)TextureFormat.RGBA32;
        tex["m_MipCount"].AsInt = 1;
        tex["m_IsReadable"].AsBool = true;
        tex["m_CompleteImageSize"].AsUInt = (uint)bgra.Length;
        tex["image data"].AsByteArray = bgra;
        tex["m_StreamData"]["offset"].AsULong = 0;
        tex["m_StreamData"]["size"].AsUInt = 0;
        tex["m_StreamData"]["path"].AsString = "";
        texInfo.SetNewData(tex);

        // --- write the bundle back
        bun.file.BlockAndDirInfo.DirectoryInfos[0].SetNewData(inst.file);
        using (var w = new AssetsFileWriter(output))
            bun.file.Write(w);
        Console.WriteLine($"wrote {output} ({new FileInfo(output).Length} bytes)");
        return 0;
    }

    // ---------------------------------------------------------------- mesh: 5.3 vertex layout -> 2022 layout
    // Unity 5.3: 8 channels (0 pos, 1 normal, 2 color, 3-6 uv0-3, 7 tangent), formats 0 float, 1 half,
    // 2 color (4 x unorm8), 3 byte; streams laid out one after another, each starting 16-byte aligned.
    // Unity 2022: 14 channels (0 pos, 1 normal, 2 tangent, 3 color, 4-11 uv0-7, 12 weights, 13 indices),
    // formats 0 Float32, 1 Float16, 2 UNorm8. We write one interleaved stream.
    static readonly int[] ChannelMap53To2022 = { 0, 1, 3, 4, 5, 6, 7, 2 };

    static int FormatSize53(int f) => f switch { 0 => 4, 1 => 2, 2 => 1, 3 => 1, _ => throw new Exception($"5.3 vertex format {f}") };
    static int Format53To2022(int f) => f switch { 0 => 0, 1 => 1, 2 => 2, 3 => 2, _ => throw new Exception($"5.3 vertex format {f}") };

    static int Mesh(string tpk, string src, string meshName, string template, string output)
    {
        var am = new AssetsManager();
        am.LoadClassPackage(tpk);
        var srcInst = am.LoadAssetsFile(src, true);
        am.LoadClassDatabaseFromPackage(srcInst.file.Metadata.UnityVersion);
        AssetTypeValueField? m = null;
        foreach (var info in srcInst.file.GetAssetsOfType(AssetClassID.Mesh))
        {
            var f = am.GetBaseField(srcInst, info);
            if (f["m_Name"].AsString == meshName) { m = f; break; }
        }
        if (m == null) { Console.Error.WriteLine("mesh not found"); return 1; }
        // template
        var bun = am.LoadBundleFile(template, true);
        var inst = am.LoadAssetsFileFromBundle(bun, 0, false);
        var info2 = inst.file.GetAssetsOfType(AssetClassID.Mesh).First();
        var t = am.GetBaseField(inst, info2);
        var (outData, stride) = ConvertMesh(m, t, meshName);
        info2.SetNewData(t);
        bun.file.BlockAndDirInfo.DirectoryInfos[0].SetNewData(inst.file);
        using (var w = new AssetsFileWriter(output)) bun.file.Write(w);
        // print the first vertex position for comparison
        float px = BitConverter.ToSingle(outData, 0), py = BitConverter.ToSingle(outData, 4), pz = BitConverter.ToSingle(outData, 8);
        Console.WriteLine($"wrote {output}: stride {stride}, {m["m_SubMeshes"]["Array"].Children.Count} submesh(es), first vertex ({px}, {py}, {pz})");
        return 0;
    }

    // Fills the 2022 mesh `t` (a template Mesh field tree) from the 5.3 mesh `m` (compressed ones: CompressedMesh.cs).
    static (byte[] data, int stride) ConvertMesh(AssetTypeValueField m, AssetTypeValueField t, string meshName)
    {
        byte[] outData, indices; int stride, vcount; (int offset, int format, int dim)[] outCh;
        if (m["m_MeshCompression"].AsByte != 0) (outData, stride, outCh, vcount, indices) = UnpackMesh(m);
        else
        {

            var vd = m["m_VertexData"];
            vcount = (int)vd["m_VertexCount"].AsUInt;
            byte[] data = GetBytes(vd["m_DataSize"]);
            var ch = vd["m_Channels"]["Array"].Children.Select(c => (stream: (int)c["stream"].AsByte, offset: (int)c["offset"].AsByte,
                format: (int)c["format"].AsByte, dim: (int)(c["dimension"].AsByte & 0xF))).ToList();
            // 5.3 stream layout
            var streamStride = new int[4]; var streamStart = new int[4];
            for (int i = 0; i < ch.Count; i++) if (ch[i].dim > 0)
                streamStride[ch[i].stream] = Math.Max(streamStride[ch[i].stream], ch[i].offset + ch[i].dim * FormatSize53(ch[i].format));
            int pos = 0;
            for (int s = 0; s < 4; s++) { streamStart[s] = pos; pos += streamStride[s] * vcount; pos = (pos + 15) & ~15; }
            Console.WriteLine($"source mesh {meshName}: {vcount} vertices, {data.Length} bytes, strides {string.Join(",", streamStride)}");

            // 2022 interleaved layout, channels in 2022 order
            outCh = new (int offset, int format, int dim)[14];
            stride = 0;
            var order = Enumerable.Range(0, ch.Count).Where(i => ch[i].dim > 0).OrderBy(i => ChannelMap53To2022[i]).ToList();
            foreach (int i in order)
            {
                int size = ch[i].dim * FormatSize53(ch[i].format);
                outCh[ChannelMap53To2022[i]] = (stride, Format53To2022(ch[i].format), ch[i].dim);
                stride += size;
            }
            outData = new byte[stride * vcount];
            for (int v = 0; v < vcount; v++)
                foreach (int i in order)
                {
                    int size = ch[i].dim * FormatSize53(ch[i].format);
                    Buffer.BlockCopy(data, streamStart[ch[i].stream] + v * streamStride[ch[i].stream] + ch[i].offset,
                                     outData, v * stride + outCh[ChannelMap53To2022[i]].offset, size);
                }
            indices = GetBytes(m["m_IndexBuffer"]);
        }

        t["m_Name"].AsString = meshName;
        t["m_IsReadable"].AsBool = true;
        t["m_IndexFormat"].AsInt = 0;
        SetBytes(t["m_IndexBuffer"], indices);
        var tvd = t["m_VertexData"];
        tvd["m_VertexCount"].AsUInt = (uint)vcount;
        var tch = tvd["m_Channels"]["Array"].Children;
        for (int i = 0; i < 14; i++)
        {
            tch[i]["stream"].AsByte = 0;
            tch[i]["offset"].AsByte = (byte)outCh[i].offset;
            tch[i]["format"].AsByte = (byte)outCh[i].format;
            tch[i]["dimension"].AsByte = (byte)outCh[i].dim;
        }
        SetBytes(tvd["m_DataSize"], outData);
        // submeshes
        var srcSubs = m["m_SubMeshes"]["Array"].Children;
        var subArr = t["m_SubMeshes"]["Array"];
        var proto = subArr.Children[0];
        var subs = new List<AssetTypeValueField>();
        foreach (var ss in srcSubs)
        {
            var n = ValueBuilder.DefaultValueFieldFromArrayTemplate(subArr);
            n["firstByte"].AsUInt = ss["firstByte"].AsUInt;
            n["indexCount"].AsUInt = ss["indexCount"].AsUInt;
            n["topology"].AsInt = ss["topology"].AsInt;
            n["baseVertex"].AsUInt = 0;
            n["firstVertex"].AsUInt = ss["firstVertex"].AsUInt;
            n["vertexCount"].AsUInt = ss["vertexCount"].AsUInt;
            CopyAabb(ss["localAABB"], n["localAABB"]);
            subs.Add(n);
        }
        subArr.Children = subs;
        CopyAabb(m["m_LocalAABB"], t["m_LocalAABB"]);
        t["m_StreamData"]["offset"].AsULong = 0;
        t["m_StreamData"]["size"].AsUInt = 0;
        t["m_StreamData"]["path"].AsString = "";
        return (outData, stride);
    }

    // Byte data comes either as one byte-array value or as a vector of UInt8 children, depending on the field.
    static byte[] GetBytes(AssetTypeValueField f)
    {
        if (f.Value != null && f.Value.ValueType == AssetValueType.ByteArray) return f.AsByteArray;
        var arr = f.Children.Count == 1 && f.Children[0].TemplateField.IsArray ? f.Children[0] : f;
        if (arr.Value != null && arr.Value.ValueType == AssetValueType.ByteArray) return arr.AsByteArray;
        return arr.Children.Select(c => c.AsByte).ToArray();
    }

    static void SetBytes(AssetTypeValueField f, byte[] bytes)
    {
        if (f.Value != null && f.Value.ValueType == AssetValueType.ByteArray) { f.AsByteArray = bytes; return; }
        var arr = f.Children.Count == 1 && f.Children[0].TemplateField.IsArray ? f.Children[0] : f;
        if (arr.Value != null && arr.Value.ValueType == AssetValueType.ByteArray) { arr.AsByteArray = bytes; return; }
        var kids = new List<AssetTypeValueField>(bytes.Length);
        foreach (var b in bytes)
        {
            var c = ValueBuilder.DefaultValueFieldFromArrayTemplate(arr);
            c.AsByte = b;
            kids.Add(c);
        }
        arr.Children = kids;
    }

    static void CopyAabb(AssetTypeValueField a, AssetTypeValueField b)
    {
        foreach (var part in new[] { "m_Center", "m_Extent" })
            foreach (var c in new[] { "x", "y", "z" })
                b[part][c].AsFloat = a[part][c].AsFloat;
    }

    // dump <tpk> <assets or bundle> <class name> [object name]: prints the field tree of the first match.
    static int Dump(string tpk, string file, string cls, string? name)
    {
        var am = new AssetsManager();
        am.LoadClassPackage(tpk);
        var files = new List<AssetsFileInstance>();
        bool isBundle; using (var fs = File.OpenRead(file)) { var b = new byte[7]; fs.Read(b, 0, 7); isBundle = System.Text.Encoding.ASCII.GetString(b) is "UnityFS" or "UnityWe" or "UnityRa"; }
        if (!isBundle) { files.Add(am.LoadAssetsFile(file, true)); am.LoadClassDatabaseFromPackage(files[0].file.Metadata.UnityVersion); }
        else
        {
            var bun = am.LoadBundleFile(file, true);          // every serialized file in the bundle (scene bundles have two)
            for (int i = 0; i < bun.file.BlockAndDirInfo.DirectoryInfos.Count; i++)
                if (bun.file.IsAssetsFile(i)) files.Add(am.LoadAssetsFileFromBundle(bun, i, false));
        }
        var id = Enum.Parse<AssetClassID>(cls);
        foreach (var inst in files)
        {
            am.LoadClassDatabaseFromPackage(inst.file.Metadata.UnityVersion);
            foreach (var info in inst.file.GetAssetsOfType(id))
            {
                var f = am.GetBaseField(inst, info);
                if (name != null && f["m_Name"].AsString != name) continue;
                Console.WriteLine($"-- {inst.name} path {info.PathId}");
                Print(f, 0);
                return 0;
            }
        }
        Console.Error.WriteLine("not found");
        return 1;
    }

    static void Print(AssetTypeValueField f, int depth)
    {
        string v = "";
        if (f.Value != null)
        {
            v = f.Value.ValueType == AssetValueType.ByteArray ? $"<{f.AsByteArray.Length} bytes>" : f.Value.AsString ?? "";
            if (f.Value.ValueType != AssetValueType.String && f.Value.ValueType != AssetValueType.ByteArray) v = f.Value.AsObject?.ToString() ?? "";
        }
        if (f.TemplateField.IsArray) v = $"[{f.Children.Count}]";
        Console.WriteLine($"{new string(' ', depth * 2)}{f.FieldName} ({f.TypeName}) {v}");
        if (f.TemplateField.IsArray && f.Children.Count > 3) { foreach (var c in f.Children.Take(2)) Print(c, depth + 1); Console.WriteLine($"{new string(' ', depth * 2 + 2)}..."); return; }
        foreach (var c in f.Children) Print(c, depth + 1);
    }
}
