// OriPort converter spike (D15), step 5c: the game's shared files as their own bundles. GPL-3.0-or-later.
//
// Ori's player data is laid out like every Unity build: level file `levelN` plus `sharedassetsN.assets` (the assets
// the level brought in first: meshes, textures, materials, prefabs, data), and `resources.assets`. Later levels
// reference assets in earlier sharedassets files. Each of those files becomes one bundle, converted once, in which
// every object keeps its source path ID; levels (and other shared bundles) point into it through an external file
// entry (`archive:/CAB-<hash>/CAB-<hash>`) with the same path ID. The app loads the shared bundles before the levels.
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using AssetsTools.NET;
using AssetsTools.NET.Extra;

static partial class Program
{
    static readonly Regex SharedFile = new(@"^(sharedassets\d+|resources)\.assets$", RegexOptions.IgnoreCase);

    /// The internal file name of the bundle made from a shared file ("CAB-" + 32 hex digits, like Unity's).
    static string CabName(string sharedName) =>
        "CAB-" + Convert.ToHexString(MD5.HashData(Encoding.UTF8.GetBytes("oriport/" + sharedName.ToLowerInvariant()))).ToLowerInvariant();

    // A shared bundle's path ID for a source object: the same, except 1, which is the bundle's own AssetBundle object
    // (resources.assets has a Material there; the clash made Unity refuse the bundle as "not compatible").
    static long StableId(long srcId) => srcId == 1 ? (1L << 41) + 1 : srcId;

    sealed partial class BundleWriter
    {
        readonly Dictionary<Ref, Ref> transformOf = new();
        readonly Dictionary<string, Out> externals = new();         // shared file name -> placeholder Out
        public string? LocalShared;                                   // shared mode: the file this bundle is made from
        public readonly SortedDictionary<string, int> ExternalUse = new();

        // Classes a shared bundle holds (so a reference into one is valid).
        bool Convertible(int cid) =>
            cid is CidGameObject or CidTransform or CidMeshFilter or CidMeshRenderer or CidMesh or CidMaterial or CidTexture2D
                or CidMonoBehaviour or CidShader or CidAudioClip or 134 or 241 or 243 or 245 || cid < 0 || ByName.Contains(cid) || CompatParticleTypes.ContainsKey(cid);

        /// A reference into another shared file: points into that file's bundle (same path ID).
        bool TryExternal(AssetExternal e, out Ref r)
        {
            r = Ref.Null;
            if (e.file == null || e.info == null) return false;
            string name = Path.GetFileName(e.file.path);
            if (!SharedFile.IsMatch(name) || string.Equals(name, LocalShared, StringComparison.OrdinalIgnoreCase)) return false;
            if (Environment.GetEnvironmentVariable("ORIPORT_NO_EXTERNAL") == "1") return true;   // diagnosis: references into other bundles become null
            if (!Convertible(e.info.TypeId)) { skipped.Add($"x: {TypeName(e.info.TypeId)} in {name} not converted"); return true; }
            ExternalUse[name] = ExternalUse.GetValueOrDefault(name) + 1;
            if (!externals.TryGetValue(name, out var o)) externals[name] = o = new Out { Label = name, Cab = CabName(Path.GetFileNameWithoutExtension(name)) };
            r = new Ref(o, StableId(e.info.PathId));
            return true;
        }

        int ExternalIndex(Out from, string cab)
        {
            var ext = from.Inst.file.Metadata.Externals;
            string path = $"archive:/{cab}/{cab}";
            int i = ext.FindIndex(x => x.PathName == path);
            if (i < 0)
            {
                ext.Add(new AssetsFileExternal { PathName = path, OriginalPathName = path, VirtualAssetPathName = "", Type = AssetsFileExternalType.Normal, Guid = default });
                i = ext.Count - 1;
            }
            return i + 1;
        }

        public void SetCab(string cab) => cabName = cab;

        /// Shared mode: converts every object of `file` the converter knows (prefab trees, assets, data).
        public void ConvertWholeFile(Source s, AssetsFileInstance file)
        {
            LocalShared = Path.GetFileName(file.path);
            assets.StablePath = file.path;
            assets.NextId = 1L << 40;          // objects that are new (MonoScripts) stay clear of the source IDs
            // ORIPORT_PARTS=trees,assets,data (default all): to find which part of a file a problem comes from.
            var parts = (Environment.GetEnvironmentVariable("ORIPORT_PARTS") ?? "trees,assets,data").Split(',');
            foreach (var info in file.file.AssetInfos)
            {
                int cid = info.TypeId;
                string part = cid switch { CidAudioClip => "assets", CidMesh => "meshes", CidMaterial => "materials", CidTexture2D => "textures", 134 => "assets", CidTransform => "trees", CidMonoBehaviour or < 0 => "data", _ => "" };
                if (parts.Contains("assets") && part is "meshes" or "materials" or "textures") part = "assets";
                if (part != "" && !parts.Contains(part)) continue;
                var e = new AssetExternal { file = file, info = info, baseField = null! };
                switch (cid)
                {
                    case CidTransform:
                        var tr = am.GetBaseField(file, info);
                        if (tr["m_Father"]["m_PathID"].AsLong == 0 && !map.ContainsKey((file.path, info.PathId)))
                            CopyTree(s, file, tr, Ref.Null, assets);
                        break;
                    case CidMesh: case CidMaterial: case CidTexture2D: case CidShader: case CidAudioClip: case 134: case 241: case 243: case 245:
                        if (map.ContainsKey((file.path, info.PathId))) break;
                        e.baseField = am.GetBaseField(file, info);
                        if (cid == CidMesh) MeshAsset(s, e); else if (cid == CidMaterial) MaterialAsset(s, e);
                        else if (cid == CidTexture2D) TextureAsset(s, e); else if (cid == CidShader) ShaderAsset(s, e); else if (cid == CidAudioClip) AudioAsset(s, e); else ConvertBuiltinAsset(s, e);
                        break;
                    case CidMonoBehaviour:
                    case < 0:
                        var mb = am.GetBaseField(file, info, AssetReadFlags.SkipMonoBehaviourFields);
                        if (mb["m_GameObject"]["m_PathID"].AsLong == 0 && HasScript(s, file, info)) QueueBehaviour(file, info, Ref.Null, assets);
                        break;
                    case CidGameObject: case CidMeshFilter: case CidMeshRenderer: break;   // with their trees
                    default:
                        if (!Convertible(cid)) counts[$"not converted: {TypeName(cid)}"] = counts.GetValueOrDefault($"not converted: {TypeName(cid)}") + 1;
                        break;
                }
            }
            WriteBehaviours(s);
        }
    }

    // usage: spike shared <classdata.tpk> <sharedassetsN.assets | resources.assets> <template bundle> <out> <game Managed dir> [compat dir]
    static int Shared(string tpk, string src, string template, string output, string managed, string? compatDir)
    {
        var s = OpenSource(tpk, src);
        s.Am.MonoTempGenerator = new FixedTempGenerator(new MonoCecilTempGenerator(managed));
        var w = new BundleWriter(s.Am, template);
        if (compatDir != null) w.CompatLayouts = new MonoCecilTempGenerator(compatDir);
        string name = Path.GetFileNameWithoutExtension(src);
        w.SetCab(CabName(name));
        w.ConvertWholeFile(s, s.Inst);
        if (name.Equals("resources", StringComparison.OrdinalIgnoreCase))
        {
            // Shaders the game finds by name: some are only in the file of its shader prewarming scene (the last level).
            var names = new[] { "Hidden/SeparableBlur", "Hidden/SeinWaterBlur", "Hidden/SeinWaterUpdate", "Hidden/DOFBlur" };
            w.AddNamedShaders(s.Inst, names);
            string dir = Path.GetDirectoryName(src)!;
            string last = Directory.GetFiles(dir, "sharedassets*.assets").OrderByDescending(f => int.Parse(Regex.Match(Path.GetFileName(f), @"\d+").Value)).First();
            w.AddNamedShaders(s.Am.LoadAssetsFile(last, false), names);
        }
        w.FinishShared(name, CabName(name));
        if (name.Equals("resources", StringComparison.OrdinalIgnoreCase))
        {
            // The Resources paths are in globalgamemanagers' ResourceManager.
            var ggm = s.Am.LoadAssetsFile(Path.Combine(Path.GetDirectoryName(src)!, "globalgamemanagers"), true);
            var rm = s.Am.GetBaseField(ggm, ggm.file.GetAssetsOfType(AssetClassID.ResourceManager).First());
            int n = w.AddContainerEntries(s, ggm, rm["m_Container"]["Array"].Children.Select(p => ("res/" + p["first"].AsString, p["second"])));
            Console.WriteLine($"resources: {n} of {rm["m_Container"]["Array"].Children.Count} paths");
        }
        w.Save(output);
        Console.WriteLine($"wrote {output} ({new FileInfo(output).Length / 1024} KB, {CabName(name)}): {w.Report()}");
        Console.WriteLine("references into other shared files: " + string.Join(", ", w.ExternalUse.Select(kv => $"{kv.Key} {kv.Value}")));
        return 0;
    }
}
