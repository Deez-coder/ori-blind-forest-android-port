// OriPort converter spike (D15), step 2: many objects per bundle, with references. GPL-3.0-or-later.
//
// Copies a GameObject tree from the player's Unity 5.3 files into a Unity 2022.3 bundle: GameObject, Transform,
// MeshFilter, MeshRenderer, plus the meshes, materials and textures they use. Every object gets a new path ID and
// every reference (PPtr) is rewritten to it. The template bundle (built by OriPort with Unity 2022, only our own
// placeholder objects) supplies one object of each type: new objects are copies of those, so their layout is
// exactly what Unity 2022 expects. The bundle's own table (AssetBundle m_PreloadTable / m_Container) is rebuilt so
// the tree loads by name like any prefab.
//
// Game MonoBehaviours (step 4): PrefabScripts.cs. Not yet: the game's own shaders (materials use the template shader and
// keep only _MainTex), compressed meshes, sorting layers.
//
// usage: spike prefab <classdata.tpk> <5.3 file> <GameObject name> <template bundle> <out bundle> [game Managed dir]
//        spike find   <classdata.tpk> <5.3 file>      (lists trees made only of the supported components)
using AssetsTools.NET;
using AssetsTools.NET.Extra;
using AssetsTools.NET.Texture;

static partial class Program
{
    const int CidGameObject = 1, CidTransform = 4, CidMaterial = 21, CidTexture2D = 28, CidMeshRenderer = 23,
              CidMeshFilter = 33, CidMesh = 43, CidAssetBundle = 142, CidMonoBehaviour = 114, CidMonoScript = 115;
    static readonly HashSet<int> Supported = new() { CidTransform, CidMeshRenderer, CidMeshFilter };

    sealed class Source
    {
        public AssetsManager Am = null!;
        public AssetsFileInstance Inst = null!;
        public AssetExternal Get(AssetTypeValueField pptr) => Am.GetExtAsset(Inst, pptr);
        public AssetExternal Get(AssetsFileInstance from, AssetTypeValueField pptr) => Am.GetExtAsset(from, pptr);
    }

    static AssetTypeValueField ComponentPPtr(AssetTypeValueField pair) =>
        pair["component"].IsDummy ? pair["second"] : pair["component"];

    // ---------------------------------------------------------------- find
    static int Find(string tpk, string src, string? managed = null)
    {
        var s = OpenSource(tpk, src);
        if (managed != null) return FindWithScripts(s);
        int shown = 0;
        var found = new List<(string name, int objects, int renderers)>();
        foreach (var info in s.Inst.file.GetAssetsOfType(AssetClassID.Transform))
        {
            var tr = s.Am.GetBaseField(s.Inst, info);
            // Any subtree whose own parent is not part of a qualifying tree (largest first, printed below).
            int objects = 0, renderers = 0; bool ok = true;
            Walk(s, s.Inst, tr, (inst, go, comps) =>
            {
                objects++;
                foreach (var (cid, _, _) in comps) { if (!Supported.Contains(cid)) ok = false; if (cid == CidMeshRenderer) renderers++; }
            });
            if (!ok || renderers < 2) continue;
            var go0 = s.Get(tr["m_GameObject"]).baseField;
            found.Add((go0["m_Name"].AsString, objects, renderers));
        }
        foreach (var f in found.OrderByDescending(f => f.objects).Take(30))
            Console.WriteLine($"{f.name}: {f.objects} objects, {f.renderers} renderers");
        Console.WriteLine($"{found.Count} subtrees qualify");
        return shown;
    }

    // Trees whose objects have only renderers, transforms and game MonoBehaviours (step 4 candidates).
    static int FindWithScripts(Source s)
    {
        var found = new List<(string name, int objects, int renderers, string scripts)>();
        foreach (var info in s.Inst.file.GetAssetsOfType(AssetClassID.Transform))
        {
            var tr = s.Am.GetBaseField(s.Inst, info);
            if (tr["m_Father"]["m_PathID"].AsLong != 0 && found.Count > 400) continue;
            int objects = 0, renderers = 0; bool ok = true; var scripts = new List<string>();
            Walk(s, s.Inst, tr, (inst, go, comps) =>
            {
                objects++;
                foreach (var (cid, f, ci) in comps)
                {
                    if (cid < 0 || cid == 114)
                    {
                        var mb = s.Am.GetBaseField(f, ci, AssetReadFlags.SkipMonoBehaviourFields);
                        var sc = s.Get(f, mb["m_Script"]).baseField;
                        scripts.Add(sc == null ? "?" : sc["m_ClassName"].AsString);
                    }
                    else if (!Supported.Contains(cid)) ok = false;
                    if (cid == CidMeshRenderer) renderers++;
                }
            });
            if (!ok || scripts.Count == 0 || renderers == 0 || objects > 40) continue;
            var go0 = s.Get(tr["m_GameObject"]).baseField;
            found.Add((go0["m_Name"].AsString, objects, renderers, string.Join(",", scripts.GroupBy(x => x).Select(g => g.Count() > 1 ? $"{g.Key}x{g.Count()}" : g.Key))));
        }
        foreach (var f in found.OrderByDescending(f => f.scripts.Split(',').Length).ThenBy(f => f.objects).Take(30))
            Console.WriteLine($"{f.name}: {f.objects} objects, {f.renderers} renderers; {f.scripts}");
        Console.WriteLine($"{found.Count} subtrees qualify");
        return 0;
    }

    static Source OpenSource(string tpk, string src)
    {
        var am = new AssetsManager();
        am.LoadClassPackage(tpk);
        var inst = am.LoadAssetsFile(src, true);
        am.LoadClassDatabaseFromPackage(inst.file.Metadata.UnityVersion);
        return new Source { Am = am, Inst = inst };
    }

    // Visits a Transform subtree: (file, GameObject field, components as (class, file, info)).
    static void Walk(Source s, AssetsFileInstance inst, AssetTypeValueField tr,
                     Action<AssetsFileInstance, AssetTypeValueField, List<(int cid, AssetsFileInstance file, AssetFileInfo info)>> visit)
    {
        var goExt = s.Get(inst, tr["m_GameObject"]);
        var comps = new List<(int, AssetsFileInstance, AssetFileInfo)>();
        foreach (var pair in goExt.baseField["m_Component"]["Array"].Children)
        {
            var ce = s.Get(goExt.file, ComponentPPtr(pair));
            if (ce.info != null) comps.Add((ce.info.TypeId, ce.file, ce.info));
        }
        visit(goExt.file, goExt.baseField, comps);
        foreach (var child in tr["m_Children"]["Array"].Children)
        {
            var ct = s.Get(inst, child);
            if (ct.baseField != null) Walk(s, ct.file, ct.baseField, visit);
        }
    }

    // ---------------------------------------------------------------- prefab
    static int Prefab(string tpk, string src, string goName, string template, string output, string? managed = null)
    {
        var s = OpenSource(tpk, src);
        if (managed != null) s.Am.MonoTempGenerator = new FixedTempGenerator(new MonoCecilTempGenerator(managed));   // game MonoBehaviour layouts
        AssetTypeValueField? rootTr = null;
        foreach (var info in s.Inst.file.GetAssetsOfType(AssetClassID.GameObject))
        {
            var go = s.Am.GetBaseField(s.Inst, info);
            if (go["m_Name"].AsString != goName) continue;
            foreach (var pair in go["m_Component"]["Array"].Children)
            {
                var ce = s.Get(ComponentPPtr(pair));
                if (ce.info?.TypeId == CidTransform) { rootTr = ce.baseField; break; }
            }
            if (rootTr != null) break;
        }
        if (rootTr == null) { Console.Error.WriteLine($"GameObject not found: {goName}"); return 1; }

        var w = new BundleWriter(s.Am, template);
        long rootGo = w.CopyTree(s, s.Inst, rootTr, 0);
        w.WriteBehaviours(s);
        w.Finish($"assets/converted/{goName.ToLowerInvariant()}.prefab", rootGo);
        w.Save(output);
        Console.WriteLine($"wrote {output} ({new FileInfo(output).Length} bytes): {w.Report()}");
        return 0;
    }

    // ---------------------------------------------------------------- scene
    // usage: spike scene <classdata.tpk> <5.3 level file> <scene name> <template bundle> <template scene bundle> <out> <game Managed dir>
    static int Scene(string tpk, string src, string sceneName, string template, string sceneTemplate, string output, string managed)
    {
        var s = OpenSource(tpk, src);
        s.Am.MonoTempGenerator = new FixedTempGenerator(new MonoCecilTempGenerator(managed));
        var w = new BundleWriter(s.Am, template, sceneTemplate, sceneName);
        int roots = 0;
        foreach (var info in s.Inst.file.GetAssetsOfType(AssetClassID.Transform))
        {
            var tr = s.Am.GetBaseField(s.Inst, info);
            if (tr["m_Father"]["m_PathID"].AsLong != 0) continue;
            w.CopyTree(s, s.Inst, tr, 0);
            roots++;
        }
        w.WriteBehaviours(s);
        w.Save(output);
        Console.WriteLine($"wrote {output} ({new FileInfo(output).Length / 1048576} MB), {roots} root objects: {w.Report()}");
        return 0;
    }

    // Texture formats stored as they are (byte layout unchanged since 5.3). Crunched DXT changed format in 2017.3: decoded.
    static readonly HashSet<TextureFormat> KeepFormat = new()
    {
        TextureFormat.DXT1, TextureFormat.DXT5, TextureFormat.RGBA32, TextureFormat.ARGB32, TextureFormat.RGB24,
        TextureFormat.Alpha8, TextureFormat.RGBA4444, TextureFormat.ARGB4444, TextureFormat.RGB565,
    };

    sealed partial class BundleWriter
    {
        readonly AssetsManager am;
        readonly BundleFileInstance bun;            // the bundle written (template copy)
        readonly AssetsFileInstance inst;           // the file new objects go into
        readonly AssetsFileInstance protoFile;      // where prototypes come from (the template prefab bundle)
        readonly int outIndex;                      // directory entry of `inst` in `bun`
        readonly BundleFileInstance? sceneBun; readonly string? sceneName;
        AssetsFileInstance? sharedInst; int sharedIndex;
        int shaderFileId;                           // materials point at the template shader: (file ID, path ID)
        readonly Dictionary<int, AssetFileInfo> proto = new();
        readonly List<long> written = new();
        readonly Dictionary<(string, long), long> converted = new();   // (source file, source path ID) -> new path ID
        readonly Dictionary<string, int> counts = new();
        readonly List<string> skipped = new();
        long nextId;
        readonly long shaderId, templateScriptId;

        public BundleWriter(AssetsManager am, string template)
        {
            this.am = am;
            bun = am.LoadBundleFile(template, true);
            inst = protoFile = am.LoadAssetsFileFromBundle(bun, 0, false);
            foreach (var info in inst.file.AssetInfos)
                if (!proto.ContainsKey(info.TypeId)) proto[info.TypeId] = info;
            foreach (int cid in new[] { CidGameObject, CidTransform, CidMeshFilter, CidMeshRenderer, CidMaterial, CidTexture2D, CidMesh, CidAssetBundle })
                if (!proto.ContainsKey(cid)) throw new Exception($"template has no object of class {cid} (rebuild the template)");
            shaderId = Field(CidMaterial)["m_Shader"]["m_PathID"].AsLong;
            templateScriptId = proto.TryGetValue(CidMonoScript, out var ms) ? ms.PathId : 0;
            nextId = inst.file.AssetInfos.Max(i => i.PathId) + 1;
        }

        /// Scene mode: objects go into the scene file of a copy of the template scene bundle (Unity 2022's scene
        /// settings objects stay); prototypes still come from the template prefab bundle.
        public BundleWriter(AssetsManager am, string template, string sceneTemplate, string sceneName) : this(am, template)
        {
            this.sceneName = sceneName;
            sceneBun = am.LoadBundleFile(sceneTemplate, true);
            var dirs = sceneBun.file.BlockAndDirInfo.DirectoryInfos;
            outIndex = dirs.FindIndex(d => !d.Name.EndsWith(".sharedAssets"));
            sharedIndex = dirs.FindIndex(d => d.Name.EndsWith(".sharedAssets"));
            inst = am.LoadAssetsFileFromBundle(sceneBun, outIndex, false);
            var shared = sharedInst = am.LoadAssetsFileFromBundle(sceneBun, sharedIndex, false);
            // The template material in .sharedAssets knows the template shader; the scene file reaches it through its
            // external entry for .sharedAssets.
            var tplMat = shared.file.GetAssetsOfType(AssetClassID.Material).Select(i => am.GetBaseField(shared, i)).First(m => m["m_Name"].AsString == "tplMaterial");
            shaderId = tplMat["m_Shader"]["m_PathID"].AsLong;
            shaderFileId = 1 + inst.file.Metadata.Externals.FindIndex(e => e.PathName.EndsWith(".sharedAssets"));
            // Drop the template's GameObjects and components; keep the scene settings (RenderSettings, LightmapSettings,
            // NavMeshSettings) and what they use.
            foreach (var info in inst.file.AssetInfos.ToList())
                if (info.TypeId is CidGameObject or CidTransform or CidMeshFilter or CidMeshRenderer or CidMonoBehaviour)
                    inst.file.Metadata.RemoveAssetInfo(info);
            // Scene files number their objects 1, 2, 3... (Unity's builds do; the prefab template's 64-bit hash-like IDs
            // made every GameObject "contain a component type that is not recognized" on the phone).
            nextId = inst.file.AssetInfos.Max(i => i.PathId) + 1;
        }

        AssetTypeValueField Field(int cid) => am.GetBaseField(protoFile, proto[cid]);   // a fresh copy each call

        // New object info in `inst`; a type the file has no type tree for yet is copied from the prototype's file
        // (the class database loaded is the 5.3 one, so it must not be used for output types).
        AssetFileInfo NewInfo(long id, int cid)
        {
            var meta = inst.file.Metadata;
            if (meta.FindTypeTreeTypeIndexByID(cid, 0xffff) < 0)
                meta.TypeTreeTypes.Add(protoFile.file.Metadata.FindTypeTreeTypeByID(cid, 0xffff) ?? throw new Exception($"no type tree for class {cid}"));
            return AssetFileInfo.Create(inst.file, id, cid, 0xffff, null);
        }

        long Add(int cid, AssetTypeValueField f)
        {
            long id = nextId++;
            var info = NewInfo(id, cid);
            info.SetNewData(f);
            inst.file.Metadata.AddAssetInfo(info);
            written.Add(id);
            counts[TypeName(cid)] = counts.GetValueOrDefault(TypeName(cid)) + 1;
            return id;
        }

        static string TypeName(int cid) => ((AssetClassID)cid).ToString();
        static void Ptr(AssetTypeValueField p, long id) { p["m_FileID"].AsInt = 0; p["m_PathID"].AsLong = id; }

        static List<AssetTypeValueField> NewList(AssetTypeValueField arr, int n)
        {
            var l = new List<AssetTypeValueField>(n);
            for (int i = 0; i < n; i++) l.Add(ValueBuilder.DefaultValueFieldFromArrayTemplate(arr));
            return l;
        }

        long Reserve() => nextId++;

        // Writes a field under an ID reserved earlier (children are written before their parents know their IDs).
        void AddAt(long id, int cid, AssetTypeValueField f)
        {
            var info = NewInfo(id, cid);
            info.SetNewData(f);
            inst.file.Metadata.AddAssetInfo(info);
            written.Add(id);
            counts[TypeName(cid)] = counts.GetValueOrDefault(TypeName(cid)) + 1;
        }

        /// Copies the Transform subtree; returns the new GameObject's path ID.
        public long CopyTree(Source s, AssetsFileInstance file, AssetTypeValueField srcTr, long fatherId)
        {
            var goExt = s.Get(file, srcTr["m_GameObject"]);
            var srcGo = goExt.baseField;
            long goId = Reserve(), trId = Reserve();

            // Children first: each needs our Transform ID as its father.
            var childIds = new List<long>();
            foreach (var c in srcTr["m_Children"]["Array"].Children)
            {
                var ct = s.Get(file, c);
                if (ct.baseField == null) continue;
                long childGo = CopyTree(s, ct.file, ct.baseField, trId);
                childIds.Add(childGo);   // GameObject id; Transform id is goId + 1 (reserved together)
            }

            var compIds = new List<long> { trId };
            long meshId = 0; var matIds = new List<long>();
            AssetTypeValueField? srcRenderer = null;
            foreach (var pair in srcGo["m_Component"]["Array"].Children)
            {
                var ce = s.Get(goExt.file, ComponentPPtr(pair));
                if (ce.info == null) continue;
                switch (ce.info.TypeId)
                {
                    case CidTransform: break;
                    case CidMonoBehaviour:
                    case < 0:                       // 5.3 files store MonoBehaviours as -1-scriptIndex
                        compIds.Add(QueueBehaviour(ce.file, ce.info, goId));
                        break;
                    case CidMeshFilter:
                        // Kept even without a mesh: many are filled at runtime (sprite animators, UberShader meshes).
                        meshId = ConvertMeshRef(s, ce.file, ce.baseField["m_Mesh"]);
                        compIds.Add(-CidMeshFilter);
                        break;
                    case CidMeshRenderer:
                        srcRenderer = ce.baseField;
                        foreach (var m in ce.baseField["m_Materials"]["Array"].Children) matIds.Add(ConvertMaterial(s, ce.file, m));
                        compIds.Add(-CidMeshRenderer);
                        break;
                    default:
                        skipped.Add($"{srcGo["m_Name"].AsString}: {TypeName(ce.info.TypeId)}");
                        break;
                }
            }
            // Component objects (now that mesh/material IDs are known); placeholders -cid become real IDs.
            for (int i = 0; i < compIds.Count; i++)
            {
                if (compIds[i] == -CidMeshFilter)
                {
                    var mf = Field(CidMeshFilter);
                    Ptr(mf["m_GameObject"], goId); Ptr(mf["m_Mesh"], meshId);
                    compIds[i] = Add(CidMeshFilter, mf);
                    Map(goExt.file, SourceId(s, goExt.file, srcGo, CidMeshFilter), compIds[i]);
                }
                else if (compIds[i] == -CidMeshRenderer)
                {
                    var mr = Field(CidMeshRenderer);
                    Ptr(mr["m_GameObject"], goId);
                    mr["m_Enabled"].AsBool = srcRenderer!["m_Enabled"].AsBool;
                    var arr = mr["m_Materials"]["Array"];
                    var list = NewList(arr, matIds.Count);
                    for (int k = 0; k < list.Count; k++) Ptr(list[k], matIds[k]);
                    arr.Children = list;
                    if (!srcRenderer["m_SortingOrder"].IsDummy) mr["m_SortingOrder"].AsShort = (short)srcRenderer["m_SortingOrder"].AsInt;
                    mr["m_CastShadows"].AsByte = 0; mr["m_ReceiveShadows"].AsByte = 0;
                    compIds[i] = Add(CidMeshRenderer, mr);
                    Map(goExt.file, SourceId(s, goExt.file, srcGo, CidMeshRenderer), compIds[i]);
                }
            }

            Map(goExt.file, goExt.info.PathId, goId);
            Map(file, SourceId(s, file, srcGo, CidTransform), trId);
            var tr = Field(CidTransform);
            Ptr(tr["m_GameObject"], goId);
            foreach (var part in new[] { "m_LocalRotation", "m_LocalPosition", "m_LocalScale" })
                foreach (var c in tr[part].Children) c.AsFloat = srcTr[part][c.FieldName].AsFloat;
            var kids = tr["m_Children"]["Array"];
            var kl = NewList(kids, childIds.Count);
            for (int k = 0; k < kl.Count; k++) Ptr(kl[k], childIds[k] + 1);
            kids.Children = kl;
            Ptr(tr["m_Father"], fatherId);
            AddAt(trId, CidTransform, tr);

            var go = Field(CidGameObject);
            var ca = go["m_Component"]["Array"];
            var cl = NewList(ca, compIds.Count);
            for (int k = 0; k < cl.Count; k++) Ptr(cl[k]["component"], compIds[k]);
            ca.Children = cl;
            go["m_Name"].AsString = srcGo["m_Name"].AsString;
            go["m_Layer"].AsUInt = srcGo["m_Layer"].AsUInt;
            go["m_IsActive"].AsBool = srcGo["m_IsActive"].AsBool;
            AddAt(goId, CidGameObject, go);
            return goId;
        }

        long ConvertMeshRef(Source s, AssetsFileInstance file, AssetTypeValueField pptr)
        {
            var e = s.Get(file, pptr);
            if (e.baseField == null) return 0;
            var key = (e.file.path, e.info.PathId);
            if (converted.TryGetValue(key, out long id)) return id;
            var t = Field(CidMesh);
            try { ConvertMesh(e.baseField, t, e.baseField["m_Name"].AsString); }
            catch (NotSupportedException ex) { skipped.Add($"mesh {e.baseField["m_Name"].AsString}: {ex.Message}"); return converted[key] = 0; }
            return converted[key] = Add(CidMesh, t);
        }

        long ConvertMaterial(Source s, AssetsFileInstance file, AssetTypeValueField pptr)
        {
            var e = s.Get(file, pptr);
            if (e.baseField == null) return 0;
            var key = (e.file.path, e.info.PathId);
            if (converted.TryGetValue(key, out long id)) return id;
            var src = e.baseField;
            var mat = Field(CidMaterial);
            mat["m_Name"].AsString = src["m_Name"].AsString;
            mat["m_Shader"]["m_FileID"].AsInt = shaderFileId;
            mat["m_Shader"]["m_PathID"].AsLong = shaderId;        // the template's shader, for now
            long texId = 0;
            foreach (var p in src["m_SavedProperties"]["m_TexEnvs"]["Array"].Children)
            {
                string name = p["first"]["name"].IsDummy ? p["first"].AsString : p["first"]["name"].AsString;   // 5.3: FastPropertyName
                if (name != "_MainTex") continue;
                texId = ConvertTexture(s, e.file, p["second"]["m_Texture"]);
            }
            var env = mat["m_SavedProperties"]["m_TexEnvs"]["Array"].Children[0]["second"];
            Ptr(env["m_Texture"], texId);
            return converted[key] = Add(CidMaterial, mat);
        }

        long ConvertTexture(Source s, AssetsFileInstance file, AssetTypeValueField pptr)
        {
            var e = s.Get(file, pptr);
            if (e.baseField == null || e.info.TypeId != CidTexture2D) return 0;
            var key = (e.file.path, e.info.PathId);
            if (converted.TryGetValue(key, out long id)) return id;
            var tf = TextureFile.ReadTextureFile(e.baseField);
            tf.FillPictureData(e.file);
            var tex = Field(CidTexture2D);
            tex["m_Name"].AsString = tf.m_Name;
            tex["m_Width"].AsInt = tf.m_Width;
            tex["m_Height"].AsInt = tf.m_Height;
            var fmt = (TextureFormat)tf.m_TextureFormat;
            if (KeepFormat.Contains(fmt))
            {
                // Same bytes, same mips: these formats are unchanged between 5.3 and 2022 (Unity decompresses
                // formats a phone's GPU lacks at load; ASTC on the device is a later step).
                tex["m_TextureFormat"].AsInt = (int)fmt;
                tex["m_MipCount"].AsInt = tf.m_MipCount;
                tex["m_IsReadable"].AsBool = tf.m_IsReadable;
                tex["m_CompleteImageSize"].AsUInt = (uint)tf.pictureData.Length;
                tex["image data"].AsByteArray = tf.pictureData;
                counts["texture kept as " + fmt] = counts.GetValueOrDefault("texture kept as " + fmt) + 1;
            }
            else
            {
                byte[] px = tf.DecodeTextureRaw(tf.pictureData);
                for (int i = 0; i < px.Length; i += 4) (px[i], px[i + 2]) = (px[i + 2], px[i]);   // BGRA -> RGBA
                tex["m_TextureFormat"].AsInt = (int)TextureFormat.RGBA32;
                tex["m_MipCount"].AsInt = 1;
                tex["m_IsReadable"].AsBool = true;
                tex["m_CompleteImageSize"].AsUInt = (uint)px.Length;
                tex["image data"].AsByteArray = px;
                counts["texture decoded from " + fmt] = counts.GetValueOrDefault("texture decoded from " + fmt) + 1;
            }
            tex["m_StreamData"]["offset"].AsULong = 0;
            tex["m_StreamData"]["size"].AsUInt = 0;
            tex["m_StreamData"]["path"].AsString = "";
            return converted[key] = Add(CidTexture2D, tex);
        }

        /// Drops the template's placeholders and lists the new objects in the bundle's table under `container`.
        public void Finish(string container, long rootGo)
        {
            var abInfo = proto[CidAssetBundle];
            // Keep the bundle object, the template shader the converted materials point at (Shader = class 48) and the
            // template MonoScript (its script-type entry stays in the file's table).
            foreach (var info in inst.file.AssetInfos.ToList())
                if (info.PathId != abInfo.PathId && info.PathId != shaderId && info.PathId != templateScriptId && !written.Contains(info.PathId))
                    inst.file.Metadata.RemoveAssetInfo(info);
            written.Insert(0, shaderId);
            var ab = am.GetBaseField(inst, abInfo);
            var pre = ab["m_PreloadTable"]["Array"];
            var pl = NewList(pre, written.Count);
            for (int i = 0; i < pl.Count; i++) Ptr(pl[i], written[i]);
            pre.Children = pl;
            var cont = ab["m_Container"]["Array"];
            var entry = ValueBuilder.DefaultValueFieldFromArrayTemplate(cont);
            entry["first"].AsString = container;
            entry["second"]["preloadIndex"].AsInt = 0;
            entry["second"]["preloadSize"].AsInt = written.Count;
            Ptr(entry["second"]["asset"], rootGo);
            cont.Children = new List<AssetTypeValueField> { entry };
            abInfo.SetNewData(ab);
        }

        public void Save(string output)
        {
            if (sceneBun != null) { SaveScene(output); return; }
            bun.file.BlockAndDirInfo.DirectoryInfos[0].SetNewData(inst.file);
            using var wr = new AssetsFileWriter(output);
            bun.file.Write(wr);
        }

        // Scene bundle: Unity finds the scene by its file names (BuildPlayer-<scene>) and the container path.
        void SaveScene(string output)
        {
            var dirs = sceneBun!.file.BlockAndDirInfo.DirectoryInfos;
            string oldBase = dirs[outIndex].Name, newBase = "BuildPlayer-" + sceneName;
            foreach (var e in inst.file.Metadata.Externals)
                if (e.PathName.Contains(oldBase)) { e.PathName = e.PathName.Replace(oldBase, newBase); e.OriginalPathName = e.PathName; }
            var abInfo = sharedInst!.file.GetAssetsOfType(AssetClassID.AssetBundle).First();
            var ab = am.GetBaseField(sharedInst, abInfo);
            ab["m_Name"].AsString = sceneName!.ToLowerInvariant();
            ab["m_Container"]["Array"].Children[0]["first"].AsString = $"Assets/Scenes/{sceneName}.unity";
            abInfo.SetNewData(ab);
            dirs[outIndex].SetNewData(inst.file);
            dirs[sharedIndex].SetNewData(sharedInst.file);
            dirs[outIndex].Name = newBase;
            dirs[sharedIndex].Name = newBase + ".sharedAssets";
            using var wr = new AssetsFileWriter(output);
            sceneBun.file.Write(wr);
        }

        public string Report() =>
            string.Join(", ", counts.Select(kv => $"{kv.Value} {kv.Key}")) +
            (skipped.Count > 0 ? $"; skipped {skipped.Count}: {string.Join("; ", skipped.Select(Kind).GroupBy(k => k).OrderByDescending(g => g.Count()).Take(14).Select(g => $"{g.Count()}x {g.Key}"))}" : "");

        // "objectName: what" -> "what" (so the report groups by kind)
        static string Kind(string s) { int i = s.IndexOf(": "); return i >= 0 ? s[(i + 2)..] : s; }
    }
}
