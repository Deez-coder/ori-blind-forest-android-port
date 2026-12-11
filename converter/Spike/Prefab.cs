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
        // Objects in a missing file would be left out without a word.
        string dir = Path.GetDirectoryName(Path.GetFullPath(src))!;
        foreach (var x in inst.file.Metadata.Externals)
        {
            string n = x.PathName.Replace("library/", "Resources/", StringComparison.OrdinalIgnoreCase).Replace("\\", "/");
            if (n != "" && !File.Exists(Path.Combine(dir, n)) && !File.Exists(Path.Combine(dir, Path.GetFileName(n))))
                throw new FileNotFoundException($"{Path.GetFileName(src)} needs {x.PathName}, which is not there");
        }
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
        var rootGo = w.CopyTree(s, s.Inst, rootTr, Ref.Null, w.SceneOut);
        w.WriteBehaviours(s);
        w.Finish($"assets/converted/{goName.ToLowerInvariant()}.prefab", rootGo);
        w.Save(output);
        Console.WriteLine($"wrote {output} ({new FileInfo(output).Length} bytes): {w.Report()}");
        return 0;
    }

    // ---------------------------------------------------------------- scene
    // usage: spike scene <classdata.tpk> <5.3 level file> <scene name> <template bundle> <template scene bundle> <out> <game Managed dir> [compat dir]
    static int Scene(string tpk, string src, string sceneName, string template, string sceneTemplate, string output, string managed, string? compatDir = null)
    {
        var s = OpenSource(tpk, src);
        s.Am.MonoTempGenerator = new FixedTempGenerator(new MonoCecilTempGenerator(managed));
        var w = new BundleWriter(s.Am, template, sceneTemplate, sceneName);
        // OriPort.Compat.dll plus the Unity 2022 engine DLLs it references (for the stand-ins' layouts).
        if (compatDir != null) w.CompatLayouts = new MonoCecilTempGenerator(compatDir);
        int roots = 0;
        foreach (var info in s.Inst.file.GetAssetsOfType(AssetClassID.Transform))
        {
            var tr = s.Am.GetBaseField(s.Inst, info);
            if (tr["m_Father"]["m_PathID"].AsLong != 0) continue;
            w.CopyTree(s, s.Inst, tr, Ref.Null, w.SceneOut);
            roots++;
        }
        w.WriteBehaviours(s);
        w.Save(output);
        s.Am.UnloadAll();
        Console.WriteLine($"wrote {output} ({new FileInfo(output).Length / 1048576} MB), {roots} root objects: {w.Report()}");
        Console.WriteLine($"fields left at Unity 2022 defaults (most common): {w.DefaultedReport()}");
        Console.WriteLine("references into shared files: " + string.Join(", ", w.ExternalUse.Select(kv => $"{kv.Key} {kv.Value}")));
        return 0;
    }

    // Texture formats stored as they are (byte layout unchanged since 5.3). Crunched DXT changed format in 2017.3: decoded.
    static bool ToEtc2;
    static readonly HashSet<TextureFormat> KeepFormat = new()
    {
        TextureFormat.DXT1, TextureFormat.DXT5, TextureFormat.RGBA32, TextureFormat.ARGB32, TextureFormat.RGB24,
        TextureFormat.Alpha8, TextureFormat.RGBA4444, TextureFormat.ARGB4444, TextureFormat.RGB565,
    };
}
