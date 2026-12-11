// OriPort converter spike (D15): writes converted objects into a Unity 2022 bundle. GPL-3.0-or-later.
//
// Two outputs, like Unity's own scene bundles: `scene` (the level's GameObjects and components, in the scene file)
// and `assets` (meshes, materials, textures, MonoScripts, data assets and prefabs from other game files, in
// .sharedAssets). Prefab bundles use one file for both. Every reference is a Ref (output, path ID) and is written with
// the file ID it has as seen from the referencing object's file (assets never point into the scene).
//
// Objects are copies of prototypes from the template prefab bundle (built by OriPort with Unity 2022, our own
// placeholder objects), so their layout and type trees are exactly Unity 2022's. Game MonoBehaviours keep their 5.3
// data with a type tree describing it (see WriteBehaviours). Built-in components without a prototype are converted
// by field name against Unity 2022's class database (Builtins.cs).
using AssetsTools.NET;
using AssetsTools.NET.Extra;
using AssetsTools.NET.Texture;

static partial class Program
{
    sealed class Out
    {
        public AssetsFileInstance Inst = null!;
        public long NextId;
        public readonly List<long> Written = new();
        public string Label = "";
        public string? StablePath;      // shared bundles: objects from this source file keep their path IDs
        public string? Cab;             // set for another (shared) bundle referenced from here: its file name
    }

    readonly record struct Ref(Out? O, long Id)
    {
        public static readonly Ref Null = new(null, 0);
        public bool IsNull => Id == 0;
    }

    sealed partial class BundleWriter
    {
        readonly AssetsManager am;
        readonly BundleFileInstance bun;            // the bundle written (a template copy)
        readonly AssetsFileInstance protoFile;      // prototypes (the template prefab bundle)
        readonly Out scene, assets;
        readonly int assetsFileId;                  // file ID of `assets` from `scene` (0: same file)
        readonly int sceneIndex = -1, assetsIndex = 0;
        readonly string? sceneName;
        readonly Dictionary<int, AssetFileInfo> proto = new();
        readonly Dictionary<(string, long), Ref> map = new();          // (source file, source path ID) -> output
        readonly Dictionary<string, int> counts = new();
        readonly List<string> skipped = new();
        readonly Ref shader;                        // the template shader converted materials use (for now)
        readonly long templateScriptId;
        public Spool? Spool;                        // install: big data goes to files instead of into memory
        public int RoundTripMismatches;
        public Out SceneOut => scene;

        /// Prefab mode: everything goes into the template prefab bundle's own file.
        public BundleWriter(AssetsManager am, string template)
        {
            this.am = am;
            bun = am.LoadBundleFile(template, true);
            protoFile = am.LoadAssetsFileFromBundle(bun, 0, false);
            foreach (var info in protoFile.file.AssetInfos)
                if (!proto.ContainsKey(info.TypeId)) proto[info.TypeId] = info;
            foreach (int cid in new[] { CidGameObject, CidTransform, CidMeshFilter, CidMeshRenderer, CidMaterial, CidTexture2D, CidMesh, CidAssetBundle, CidMonoScript })
                if (!proto.ContainsKey(cid)) throw new Exception($"template has no object of class {cid} (rebuild the template)");
            scene = assets = new Out { Inst = protoFile, NextId = protoFile.file.AssetInfos.Max(i => i.PathId) + 1, Label = "bundle" };
            shader = new Ref(assets, Field(CidMaterial)["m_Shader"]["m_PathID"].AsLong);
            templateScriptId = proto[CidMonoScript].PathId;
        }

        /// Scene mode: a copy of the template scene bundle. Unity 2022's scene settings objects stay in the scene file.
        public BundleWriter(AssetsManager am, string template, string sceneTemplate, string sceneName) : this(am, template)
        {
            this.sceneName = sceneName;
            bun = am.LoadBundleFile(sceneTemplate, true);
            var dirs = bun.file.BlockAndDirInfo.DirectoryInfos;
            sceneIndex = dirs.FindIndex(d => !d.Name.EndsWith(".sharedAssets"));
            assetsIndex = dirs.FindIndex(d => d.Name.EndsWith(".sharedAssets"));
            var sceneInst = am.LoadAssetsFileFromBundle(bun, sceneIndex, false);
            var sharedInst = am.LoadAssetsFileFromBundle(bun, assetsIndex, false);
            // Keep only the scene settings (OcclusionCullingSettings 29, Cubemap 89 (reflections), RenderSettings 104, LightmapSettings 157,
            // NavMeshSettings 196); the template's placeholder objects go.
            foreach (var info in sceneInst.file.AssetInfos.ToList())
                if (info.TypeId is not (29 or 89 or 104 or 157 or 196))
                    sceneInst.file.Metadata.RemoveAssetInfo(info);
            // Both files number objects 1, 2, 3... (with 64-bit hash-like IDs in the scene file, the phone player
            // rejected every GameObject: "contains a component type that is not recognized").
            scene = new Out { Inst = sceneInst, NextId = sceneInst.file.AssetInfos.Max(i => i.PathId) + 1, Label = "scene" };
            assets = new Out { Inst = sharedInst, NextId = sharedInst.file.AssetInfos.Max(i => i.PathId) + 1, Label = "sharedAssets" };
            assetsFileId = 1 + sceneInst.file.Metadata.Externals.FindIndex(e => e.PathName.EndsWith(".sharedAssets"));
            var tplMat = sharedInst.file.GetAssetsOfType(AssetClassID.Material).Select(i => am.GetBaseField(sharedInst, i)).First(m => m["m_Name"].AsString == "tplMaterial");
            shader = new Ref(assets, tplMat["m_Shader"]["m_PathID"].AsLong);
        }

        AssetTypeValueField Field(int cid) => am.GetBaseField(protoFile, proto[cid]);   // a fresh copy each call

        // ------------------------------------------------------------ objects and references
        AssetFileInfo NewInfo(Out o, long id, int cid, ushort scriptIndex = 0xffff)
        {
            var meta = o.Inst.file.Metadata;
            if (meta.FindTypeTreeTypeIndexByID(cid, scriptIndex) < 0)
            {
                // Copy the type from the prototype file or Unity 2022's class database (never the 5.3 one loaded).
                var tt = protoFile.file.Metadata.FindTypeTreeTypeByID(cid, 0xffff) ?? TypeFromClassDb(cid) ?? throw new Exception($"no type tree for class {cid}");
                meta.TypeTreeTypes.Add(tt);
            }
            return AssetFileInfo.Create(o.Inst.file, id, cid, scriptIndex, null) ?? throw new Exception($"no type entry for class {cid}");
        }

        Ref Reserve(Out o) => new(o, o.NextId++);

        // A source object's output ID: its own path ID in a shared bundle (levels reference it by that ID), else the next.
        Ref Reserve(Out o, AssetsFileInstance file, long srcId) =>
            o.StablePath != null && srcId != 0 && file.path == o.StablePath ? new Ref(o, StableId(srcId)) : Reserve(o);

        // The game's sorting layers after Default, first drawn first (its TagManager): water, earlyZ, fillsZ, farBackground, background,
        // center, lighting, distortion, foreground, farForeground. Solid sprites are drawn in two parts: a rough middle in earlyZ,
        // then its soft edge. 2022 stores a renderer's layer ID and the layer's place in this list; 5.3 only the ID.
        static readonly uint[] SortingLayers = { 2604243991, 3952829685, 4278613593, 157001373, 2019375385, 23812717, 966164247, 325440903, 3246721801, 2015828917 };

        void Write(Ref r, int cid, AssetTypeValueField f, ushort scriptIndex = 0xffff, string? countAs = null)
        {
            if (f["m_SortingLayer"] is { IsDummy: false } place && f["m_SortingLayerID"].AsInt is var layer and not 0)
            {
                int k2 = Array.IndexOf(SortingLayers, (uint)layer);
                if (k2 < 0) skipped.Add($"sorting layer {(uint)layer} unknown"); else place.AsShort = (short)(k2 + 1);
            }
            var info = NewInfo(r.O!, r.Id, cid, scriptIndex);
            info.SetNewData(f);
            r.O!.Inst.file.Metadata.AddAssetInfo(info);
            r.O.Written.Add(r.Id);
            string k = countAs ?? TypeName(cid);
            counts[k] = counts.GetValueOrDefault(k) + 1;
        }

        Ref Add(Out o, int cid, AssetTypeValueField f) { var r = Reserve(o); Write(r, cid, f); return r; }

        static string TypeName(int cid) => ((AssetClassID)cid).ToString();

        /// Writes `target` into PPtr field `p` of an object stored in `from`.
        void Ptr(AssetTypeValueField p, Ref target, Out from)
        {
            int fileId = 0; long id = target.Id;
            if (target.IsNull) id = 0;
            else if (target.O != from)
            {
                if (target.O.Cab != null) fileId = ExternalIndex(from, target.O.Cab);
                else if (from == scene && target.O == assets) fileId = assetsFileId;
                else { skipped.Add("asset referencing a scene object: dropped"); id = 0; }
            }
            p["m_FileID"].AsInt = fileId; p["m_PathID"].AsLong = id;
        }

        static List<AssetTypeValueField> NewList(AssetTypeValueField arr, int n)
        {
            var l = new List<AssetTypeValueField>(n);
            for (int i = 0; i < n; i++) l.Add(ValueBuilder.DefaultValueFieldFromArrayTemplate(arr));
            return l;
        }

        void Map(AssetsFileInstance file, long srcId, Ref r) { if (srcId != 0) map[(file.path, srcId)] = r; }

        static long SourceId(Source s, AssetsFileInstance file, AssetTypeValueField srcGo, int cid)
        {
            foreach (var pair in srcGo["m_Component"]["Array"].Children)
            {
                var ce = s.Get(file, ComponentPPtr(pair));
                if (ce.info?.TypeId == cid) return ce.info.PathId;
            }
            return 0;
        }

        // ------------------------------------------------------------ trees
        /// Copies a Transform subtree into `o`; returns the new GameObject (its Transform is the next ID).
        public Ref CopyTree(Source s, AssetsFileInstance file, AssetTypeValueField srcTr, Ref father, Out o)
        {
            var goExt = s.Get(file, srcTr["m_GameObject"]);
            var srcGo = goExt.baseField;
            var goRef = Reserve(o, goExt.file, goExt.info.PathId);
            var trRef = Reserve(o, file, SourceId(s, file, srcGo, CidTransform));
            transformOf[goRef] = trRef;
            Map(goExt.file, goExt.info.PathId, goRef);
            Map(file, SourceId(s, file, srcGo, CidTransform), trRef);

            var children = new List<Ref>();   // their Transforms
            foreach (var c in srcTr["m_Children"]["Array"].Children)
            {
                var ct = s.Get(file, c);
                if (ct.baseField != null) children.Add(transformOf[CopyTree(s, ct.file, ct.baseField, trRef, o)]);
            }

            var comps = new List<Ref> { trRef };
            foreach (var pair in srcGo["m_Component"]["Array"].Children)
            {
                var ce = s.Get(goExt.file, ComponentPPtr(pair));
                if (ce.info == null) continue;
                int cid = ce.info.TypeId;
                Ref r;
                switch (cid)
                {
                    case CidTransform: continue;
                    case CidMonoBehaviour:
                    case < 0:                       // 5.3 files store MonoBehaviours as -1-scriptIndex
                        if (!HasScript(s, ce.file, ce.info)) { skipped.Add("x: component whose script is missing in the game itself"); continue; }
                        r = QueueBehaviour(ce.file, ce.info, goRef, o); break;
                    case CidMeshFilter:
                    {
                        // Kept even without a mesh: many are filled at runtime (sprite animators, UberShader meshes).
                        var mf = Field(CidMeshFilter);
                        r = Reserve(o, ce.file, ce.info.PathId);
                        Ptr(mf["m_GameObject"], goRef, o);
                        Ptr(mf["m_Mesh"], ConvertMeshRef(s, ce.file, ce.baseField["m_Mesh"]), o);
                        Write(r, CidMeshFilter, mf); break;
                    }
                    case CidMeshRenderer:
                    {
                        var src = ce.baseField;
                        var mr = Field(CidMeshRenderer);
                        r = Reserve(o, ce.file, ce.info.PathId);
                        Ptr(mr["m_GameObject"], goRef, o);
                        mr["m_Enabled"].AsBool = src["m_Enabled"].AsBool;
                        var arr = mr["m_Materials"]["Array"];
                        var mats = src["m_Materials"]["Array"].Children;
                        var list = NewList(arr, mats.Count);
                        for (int k = 0; k < list.Count; k++) Ptr(list[k], ConvertMaterial(s, ce.file, mats[k]), o);
                        arr.Children = list;
                        if (!src["m_SortingOrder"].IsDummy) mr["m_SortingOrder"].AsShort = (short)src["m_SortingOrder"].AsInt;
                        if (!src["m_SortingLayerID"].IsDummy) mr["m_SortingLayerID"].AsInt = src["m_SortingLayerID"].AsInt;      // Write adds the layer's place
                        mr["m_CastShadows"].AsByte = 0; mr["m_ReceiveShadows"].AsByte = 0;
                        Write(r, CidMeshRenderer, mr); break;
                    }
                    default:
                        r = ConvertBuiltin(s, ce.file, ce.info, ce.baseField, goRef, o, srcGo["m_Name"].AsString);
                        if (r.IsNull) continue;
                        break;
                }
                Map(ce.file, ce.info.PathId, r);
                comps.Add(r);
            }

            var tr = Field(CidTransform);
            Ptr(tr["m_GameObject"], goRef, o);
            foreach (var part in new[] { "m_LocalRotation", "m_LocalPosition", "m_LocalScale" })
                foreach (var c in tr[part].Children) c.AsFloat = srcTr[part][c.FieldName].AsFloat;
            var kids = tr["m_Children"]["Array"];
            var kl = NewList(kids, children.Count);
            for (int k = 0; k < kl.Count; k++) Ptr(kl[k], children[k], o);
            kids.Children = kl;
            Ptr(tr["m_Father"], father, o);
            Write(trRef, CidTransform, tr);

            var go = Field(CidGameObject);
            var ca = go["m_Component"]["Array"];
            var cl = NewList(ca, comps.Count);
            for (int k = 0; k < cl.Count; k++) Ptr(cl[k]["component"], comps[k], o);
            ca.Children = cl;
            go["m_Name"].AsString = srcGo["m_Name"].AsString;
            go["m_Layer"].AsUInt = srcGo["m_Layer"].AsUInt;
            go["m_IsActive"].AsBool = srcGo["m_IsActive"].AsBool;
            if (!srcGo["m_Tag"].IsDummy) go["m_Tag"].AsUShort = (ushort)srcGo["m_Tag"].AsUInt;
            Write(goRef, CidGameObject, go);
            return goRef;
        }

        /// A GameObject/component from another game file (a prefab): its whole hierarchy goes into `assets` once.
        // Copying another file's prefab into every level that references it pulled in whole game systems (Sein, the game
        // controller, menus: 600 hierarchies for one level) whose MonoBehaviours then lost their scripts. Off by
        // default; shared files become their own bundles instead (next step).
        static readonly bool NoPrefabs = Environment.GetEnvironmentVariable("ORIPORT_COPY_PREFABS") != "1";
        // Data assets (MonoBehaviours without a GameObject) go into the scene file: in .sharedAssets 11 of them lost
        // their script in the editor (cause not found yet; MonoScripts there are referenced with file ID 0).
        static readonly bool DataInScene = Environment.GetEnvironmentVariable("ORIPORT_DATA_IN_SHARED") != "1";

        Ref PrefabObject(Source s, AssetExternal e, string where)
        {
            if (TryExternal(e, out var ext)) return ext;
            if (NoPrefabs) { skipped.Add($"{where}: prefab object in {Path.GetFileName(e.file.path)} (switched off)"); return Ref.Null; }
            var bf = e.info.TypeId == CidGameObject ? e.baseField : s.Get(e.file, e.baseField["m_GameObject"]).baseField;
            if (bf == null) { skipped.Add($"{where}: unresolved prefab object"); return Ref.Null; }
            var trExt = s.Get(e.file, ComponentPPtrOf(s, e.file, bf, CidTransform));
            while (trExt.baseField != null && trExt.baseField["m_Father"]["m_PathID"].AsLong != 0)
                trExt = s.Get(trExt.file, trExt.baseField["m_Father"]);
            if (trExt.baseField == null) { skipped.Add($"{where}: prefab without a root"); return Ref.Null; }
            if (!map.ContainsKey((trExt.file.path, trExt.info.PathId)))
            {
                CopyTree(s, trExt.file, trExt.baseField, Ref.Null, assets);
                counts["prefab from another file"] = counts.GetValueOrDefault("prefab from another file") + 1;
            }
            if (map.TryGetValue((e.file.path, e.info.PathId), out var r)) return r;
            skipped.Add($"{where}: reference to an object that is not converted");
            return Ref.Null;
        }

        static AssetTypeValueField ComponentPPtrOf(Source s, AssetsFileInstance file, AssetTypeValueField go, int cid)
        {
            foreach (var pair in go["m_Component"]["Array"].Children)
            {
                var p = ComponentPPtr(pair);
                if (s.Get(file, p).info?.TypeId == cid) return p;
            }
            return go["m_Component"]["Array"].Children[0]["component"];
        }

        // ------------------------------------------------------------ assets
        Ref ConvertMeshRef(Source s, AssetsFileInstance file, AssetTypeValueField pptr) => MeshAsset(s, s.Get(file, pptr));

        Ref MeshAsset(Source s, AssetExternal e)
        {
            if (e.baseField == null) return Ref.Null;
            if (TryExternal(e, out var ext)) return ext;
            var key = (e.file.path, e.info.PathId);
            if (map.TryGetValue(key, out var r)) return r;
            var t = Field(CidMesh);
            try { ConvertMesh(e.baseField, t, e.baseField["m_Name"].AsString); }
            catch (NotSupportedException ex) { skipped.Add($"mesh {e.baseField["m_Name"].AsString}: {ex.Message}"); return map[key] = Ref.Null; }
            var mr = Reserve(assets, e.file, e.info.PathId); Write(mr, CidMesh, t);
            return map[key] = mr;
        }

        Ref ConvertMaterial(Source s, AssetsFileInstance file, AssetTypeValueField pptr) => MaterialAsset(s, s.Get(file, pptr));

        Ref MaterialAsset(Source s, AssetExternal e)
        {
            if (e.baseField == null) return Ref.Null;
            if (TryExternal(e, out var ext)) return ext;
            var key = (e.file.path, e.info.PathId);
            if (map.TryGetValue(key, out var r)) return r;
            var src = e.baseField;
            var mat = Field(CidMaterial);
            mat["m_Name"].AsString = src["m_Name"].AsString;
            Ptr(mat["m_Shader"], ShaderAsset(s, s.Get(e.file, src["m_Shader"])), assets);
            mat["m_LightmapFlags"].AsUInt = src["m_LightmapFlags"].AsUInt;
            mat["m_CustomRenderQueue"].AsInt = src["m_CustomRenderQueue"].AsInt;
            Fill(mat["m_ValidKeywords"], src["m_ShaderKeywords"].AsString.Split(' ', StringSplitOptions.RemoveEmptyEntries).Distinct(), (x, k) => x.AsString = k);
            Fill(mat["stringTagMap"], src["stringTagMap"]["Array"].Children, (x, t) => { x["first"].AsString = PropName(t["first"]); x["second"].AsString = t["second"].AsString; });
            var sp = src["m_SavedProperties"]; var dp = mat["m_SavedProperties"];
            Fill(dp["m_TexEnvs"], sp["m_TexEnvs"]["Array"].Children, (x, t) =>
            {
                x["first"].AsString = PropName(t["first"]);
                Ptr(x["second"]["m_Texture"], ConvertTexture(s, e.file, t["second"]["m_Texture"]), assets);
                foreach (var v in new[] { "m_Scale", "m_Offset" }) foreach (var c in new[] { "x", "y" }) x["second"][v][c].AsFloat = t["second"][v][c].AsFloat;
            });
            Fill(dp["m_Floats"], sp["m_Floats"]["Array"].Children, (x, t) => { x["first"].AsString = PropName(t["first"]); x["second"].AsFloat = t["second"].AsFloat; });
            Fill(dp["m_Colors"], sp["m_Colors"]["Array"].Children, (x, t) =>
            {
                x["first"].AsString = PropName(t["first"]);
                foreach (var c in new[] { "r", "g", "b", "a" }) x["second"][c].AsFloat = t["second"][c].AsFloat;
            });
            var matRef = Reserve(assets, e.file, e.info.PathId); Write(matRef, CidMaterial, mat);
            return map[key] = matRef;
        }

        static string PropName(AssetTypeValueField f) => f["name"].IsDummy ? f.AsString : f["name"].AsString;   // 5.3: FastPropertyName

        Ref ConvertTexture(Source s, AssetsFileInstance file, AssetTypeValueField pptr) => TextureAsset(s, s.Get(file, pptr));

        Ref TextureAsset(Source s, AssetExternal e)
        {
            if (e.baseField == null || e.info.TypeId != CidTexture2D) return Ref.Null;
            if (TryExternal(e, out var ext)) return ext;
            var key = (e.file.path, e.info.PathId);
            if (map.TryGetValue(key, out var r)) return r;
            var tf = TextureFile.ReadTextureFile(e.baseField);
            if (Spool != null && e.baseField["m_StreamData"]["size"].AsUInt > 0)
                Spool.Source(Path.Combine(Path.GetDirectoryName(e.file.path)!, Path.GetFileName(e.baseField["m_StreamData"]["path"].AsString)), LocalShared!);
            tf.FillPictureData(e.file);
            if (Spool != null && e.baseField["m_StreamData"]["size"].AsUInt > 0 && (tf.pictureData?.Length ?? 0) == 0) throw new InvalidDataException($"texture {tf.m_Name}: no pixels read");
            var tex = Field(CidTexture2D);
            tex["m_Name"].AsString = tf.m_Name;
            tex["m_Width"].AsInt = tf.m_Width;
            tex["m_Height"].AsInt = tf.m_Height;
            var ss = e.baseField["m_TextureSettings"]; var ds = tex["m_TextureSettings"];
            ds["m_FilterMode"].AsInt = ss["m_FilterMode"].AsInt; ds["m_Aniso"].AsInt = ss["m_Aniso"].AsInt; ds["m_MipBias"].AsFloat = ss["m_MipBias"].AsFloat;
            foreach (var wrap in new[] { "m_WrapU", "m_WrapV", "m_WrapW" }) ds[wrap].AsInt = ss["m_WrapMode"].AsInt;
            var fmt = (TextureFormat)tf.m_TextureFormat;
            if (KeepFormat.Contains(fmt))
            {
                // Same bytes, same mips: unchanged between 5.3 and 2022. A phone whose GPU can't read DXT gets ETC2 instead (--etc2).
                bool etc = ToEtc2 && (fmt == TextureFormat.DXT1 || fmt == TextureFormat.DXT5);
                if (etc) Etc2.Transcode(tf.pictureData, fmt == TextureFormat.DXT5);
                tex["m_TextureFormat"].AsInt = etc ? fmt == TextureFormat.DXT5 ? 47 : 45 : (int)fmt;      // ETC2_RGBA8, ETC2_RGB
                tex["m_MipCount"].AsInt = tf.m_MipCount;
                tex["m_IsReadable"].AsBool = tf.m_IsReadable;
                tex["m_CompleteImageSize"].AsUInt = (uint)tf.pictureData.Length;
                tex["image data"].AsByteArray = tf.pictureData;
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
            }
            tex["m_StreamData"]["offset"].AsULong = 0;
            tex["m_StreamData"]["size"].AsUInt = 0;
            tex["m_StreamData"]["path"].AsString = "";
            if (Spool != null && tex["image data"].AsByteArray is { Length: > 0 } pixels)
            {
                while (Spool.Pixels.Position % 16 != 0) Spool.Pixels.WriteByte(0);
                tex["m_StreamData"]["offset"].AsULong = (ulong)Spool.Pixels.Position;
                tex["m_StreamData"]["size"].AsUInt = (uint)pixels.Length;
                tex["m_StreamData"]["path"].AsString = $"archive:/{cabName}/{cabName}.resS";
                Spool.Pixels.Write(pixels);
                tex["image data"].AsByteArray = Array.Empty<byte>();
                Spool.Breathe(pixels.Length);
            }
            r = Reserve(assets, e.file, e.info.PathId);
            Write(r, CidTexture2D, tex, countAs: "Texture2D " + (KeepFormat.Contains(fmt) ? fmt.ToString() : "RGBA32 from " + fmt));
            return map[key] = r;
        }

        // ------------------------------------------------------------ output
        /// Prefab mode: drops the template's placeholders and lists the new objects under `container`.
        public void Finish(string container, Ref root)
        {
            var o = assets;
            var abInfo = proto[CidAssetBundle];
            foreach (var info in o.Inst.file.AssetInfos.ToList())
                if (info.PathId != abInfo.PathId && info.PathId != shader.Id && info.PathId != templateScriptId && !o.Written.Contains(info.PathId))
                    o.Inst.file.Metadata.RemoveAssetInfo(info);
            var all = new List<long> { shader.Id }; all.AddRange(o.Written);
            var ab = am.GetBaseField(o.Inst, abInfo);
            var pre = ab["m_PreloadTable"]["Array"];
            var pl = NewList(pre, all.Count);
            for (int i = 0; i < pl.Count; i++) Ptr(pl[i], new Ref(o, all[i]), o);
            pre.Children = pl;
            var cont = ab["m_Container"]["Array"];
            var entry = ValueBuilder.DefaultValueFieldFromArrayTemplate(cont);
            entry["first"].AsString = container;
            entry["second"]["preloadIndex"].AsInt = 0;
            entry["second"]["preloadSize"].AsInt = all.Count;
            Ptr(entry["second"]["asset"], root, o);
            cont.Children = new List<AssetTypeValueField> { entry };
            abInfo.SetNewData(ab);
        }

        string? cabName;

        /// Adds names under which assets of this bundle can be loaded (Resources paths). Preload: PreloadResources.
        public int AddContainerEntries(Source s, AssetsFileInstance from, IEnumerable<(string name, AssetTypeValueField pptr)> entries)
        {
            var abInfo = proto[CidAssetBundle];
            var ab = am.GetBaseField(assets.Inst, abInfo);
            var cont = ab["m_Container"]["Array"];
            var list = new List<AssetTypeValueField>(); int missing = 0;
            foreach (var (name, pptr) in entries.OrderBy(e => e.name, StringComparer.Ordinal))
            {
                var r = Target(s, from, pptr, "x");
                if (r.IsNull) { missing++; Console.WriteLine($"resource not converted: {name} ({TypeName(s.Get(from, pptr).info?.TypeId ?? 0)})"); continue; }
                var entry = ValueBuilder.DefaultValueFieldFromArrayTemplate(cont);
                entry["first"].AsString = name;
                entry["second"]["preloadIndex"].AsInt = 0; entry["second"]["preloadSize"].AsInt = 0;
                Ptr(entry["second"]["asset"], r, assets);
                list.Add(entry);
            }
            foreach (var (name, r) in namedShaders)
            {
                var entry = ValueBuilder.DefaultValueFieldFromArrayTemplate(cont);
                entry["first"].AsString = name;
                Ptr(entry["second"]["asset"], r, assets);
                list.Add(entry);
            }
            list.Sort((a, b) => string.CompareOrdinal(a["first"].AsString, b["first"].AsString));
            cont.Children = list;
            abInfo.SetNewData(ab);
            return list.Count;
        }

        /// Shared mode: the bundle object lists every object (one container entry), and the bundle's file gets its CAB name.
        public void FinishShared(string name, string cab)
        {
            var first = assets.Written.Count > 0 ? new Ref(assets, assets.Written[0]) : Ref.Null;
            Finish($"assets/oriport/shared/{name}", first);
            var abInfo = proto[CidAssetBundle];
            var ab = am.GetBaseField(assets.Inst, abInfo);
            ab["m_Name"].AsString = name.ToLowerInvariant();
            if (!ab["m_AssetBundleName"].IsDummy) ab["m_AssetBundleName"].AsString = name.ToLowerInvariant();
            abInfo.SetNewData(ab);
            cabName = cab;
        }

        public void Save(string output)
        {
            var dirs = bun.file.BlockAndDirInfo.DirectoryInfos;
            dirs.RemoveAll(d => d.Name.EndsWith(".resource"));      // the template's audio clip data
            if (cabName != null)
            {
                string old = dirs[assetsIndex].Name;
                dirs[assetsIndex].Name = cabName;
                if (audioData is MemoryStream sound)
                {
                    var res = AssetBundleDirectoryInfo.Create(cabName + ".resource", false);
                    res.SetNewData(sound.ToArray());
                    dirs.Add(res);
                }
                if (dirs.Count > 1) foreach (var d in dirs) if (d.Name.StartsWith(old + ".")) d.Name = cabName + d.Name[old.Length..];   // .resS / .resource
            }
            if (sceneName != null)
            {
                // Unity finds the scene by its file names (BuildPlayer-<scene>) and the container path.
                string oldBase = dirs[sceneIndex].Name, newBase = "BuildPlayer-" + sceneName;
                foreach (var e in scene.Inst.file.Metadata.Externals)
                    if (e.PathName.Contains(oldBase)) { e.PathName = e.PathName.Replace(oldBase, newBase); e.OriginalPathName = e.PathName; }
                var abInfo = assets.Inst.file.GetAssetsOfType(AssetClassID.AssetBundle).First();
                var ab = am.GetBaseField(assets.Inst, abInfo);
                ab["m_Name"].AsString = sceneName.ToLowerInvariant();
                ab["m_Container"]["Array"].Children[0]["first"].AsString = $"Assets/Scenes/{sceneName}.unity";
                abInfo.SetNewData(ab);
                dirs[sceneIndex].SetNewData(scene.Inst.file);
                dirs[sceneIndex].Name = newBase;
                dirs[assetsIndex].Name = newBase + ".sharedAssets";
            }
            dirs[assetsIndex].SetNewData(assets.Inst.file);
            using var wr = new AssetsFileWriter(output);
            bun.file.Write(wr);
        }

        public string Report() =>
            string.Join(", ", counts.OrderByDescending(kv => kv.Value).Select(kv => $"{kv.Value} {kv.Key}")) +
            (skipped.Count > 0 ? $"; skipped {skipped.Count}: {string.Join("; ", skipped.Select(Kind).GroupBy(k => k).OrderByDescending(g => g.Count()).Take(16).Select(g => $"{g.Count()}x {g.Key}"))}" : "");

        // "objectName: what" -> "what" (so the report groups by kind)
        static string Kind(string s) { int i = s.IndexOf(": "); return i >= 0 ? s[(i + 2)..] : s; }
    }
}
