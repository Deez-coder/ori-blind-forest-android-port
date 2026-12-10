// OriPort converter spike (D15), step 5c: fills a scene bundle's PreloadData with everything the scene reaches outside
// its scene file (its .sharedAssets and the shared bundles), as Unity's builds do. GPL-3.0-or-later.
//
// Without it, objects in other files load one by one when a reference is followed, and MonoBehaviours among them come
// up with "The referenced script is missing": their MonoScript is not loaded yet. MonoScripts go first in the list.
using AssetsTools.NET;
using AssetsTools.NET.Extra;

static partial class Program
{
    // usage: spike preload <classdata.tpk> <scene bundle> <dir of shared bundles> <out>
    static int Preload(string tpk, string scenePath, string sharedDir, string output)
    {
        var am = new AssetsManager();
        am.LoadClassPackage(tpk);
        var files = new Dictionary<string, (AssetsFileInstance inst, Dictionary<long, AssetFileInfo> infos)>(StringComparer.OrdinalIgnoreCase);
        void AddFile(BundleFileInstance b, int i)
        {
            var inst = am.LoadAssetsFileFromBundle(b, i, false);
            files[b.file.BlockAndDirInfo.DirectoryInfos[i].Name] = (inst, inst.file.AssetInfos.ToDictionary(x => x.PathId));
        }
        foreach (var p in Directory.GetFiles(sharedDir, "*.bundle"))
        {
            var b = am.LoadBundleFile(p, true);
            for (int i = 0; i < b.file.BlockAndDirInfo.DirectoryInfos.Count; i++) if (b.file.IsAssetsFile(i)) AddFile(b, i);
        }
        var sb = am.LoadBundleFile(scenePath, true);
        var dirs = sb.file.BlockAndDirInfo.DirectoryInfos;
        for (int i = 0; i < dirs.Count; i++) if (sb.file.IsAssetsFile(i)) AddFile(sb, i);
        int sharedIdx = dirs.FindIndex(d => d.Name.EndsWith(".sharedAssets"));
        string sharedName = dirs[sharedIdx].Name, sceneName = dirs.First(d => !d.Name.EndsWith(".sharedAssets")).Name;

        var seen = new HashSet<(string, long)>();
        var queue = new Queue<(string file, long id)>();
        var found = new List<(string file, long id, int cid)>();
        int dangling = 0; var missingBy = new Dictionary<string, int>(); var unknown = new SortedSet<string>();
        foreach (var info in files[sceneName].inst.file.AssetInfos) { seen.Add((sceneName, info.PathId)); queue.Enqueue((sceneName, info.PathId)); }

        void Follow(string from, AssetTypeValueField f)
        {
            foreach (var c in f.Children)
            {
                if (c.TypeName.StartsWith("PPtr<", StringComparison.Ordinal))
                {
                    long id = c["m_PathID"].AsLong; int fid = c["m_FileID"].AsInt;
                    if (id == 0) continue;
                    var ext = files[from].inst.file.Metadata.Externals;
                    if (fid < 0 || fid > ext.Count) { dangling++; continue; }
                    string to = fid == 0 ? from : ext[fid - 1].PathName.Split('/')[^1];
                    if (!files.TryGetValue(to, out var t)) { if (fid != 0 && ext[fid - 1].PathName.StartsWith("archive:/")) unknown.Add(to); continue; }
                    if (!t.infos.ContainsKey(id)) { dangling++; string k = $"{c.TypeName} in {to}"; missingBy[k] = missingBy.GetValueOrDefault(k) + 1; continue; }
                    if (seen.Add((to, id))) queue.Enqueue((to, id));
                }
                else if (c.Children.Count > 0 && c.Value?.ValueType != AssetValueType.ByteArray) Follow(from, c);
            }
        }
        while (queue.Count > 0)
        {
            var (file, id) = queue.Dequeue();
            var (inst, infos) = files[file]; var info = infos[id];
            if (file != sceneName && info.TypeId is not (142 or 150)) found.Add((file, id, info.TypeId));   // not AssetBundle / PreloadData
            if (info.TypeId is CidTexture2D or CidMesh or CidMonoScript or 48 or 134) continue;              // nothing to follow
            Follow(file, am.GetBaseField(inst, info));
        }

        // Scripts, then plain assets, then objects: what others need comes first.
        static int Rank(int cid) => cid switch { CidMonoScript => 0, 48 => 1, CidTexture2D or CidMesh or 134 => 2, CidMaterial => 3, _ => 4 };
        var order = found.OrderBy(x => Rank(x.cid)).ToList();
        var shared = files[sharedName].inst;
        int FileId(string name)
        {
            if (name == sharedName) return 0;
            var ext = shared.file.Metadata.Externals; string path = $"archive:/{name}/{name}";
            int i = ext.FindIndex(e => e.PathName == path);
            if (i < 0) { ext.Add(new AssetsFileExternal { PathName = path, OriginalPathName = path, VirtualAssetPathName = "", Type = AssetsFileExternalType.Normal, Guid = default }); i = ext.Count - 1; }
            return i + 1;
        }
        var pInfo = shared.file.AssetInfos.First(i => i.TypeId == 150);
        var pre = am.GetBaseField(shared, pInfo);
        var arr = pre["m_Assets"]["Array"]; var list = new List<AssetTypeValueField>();
        foreach (var x in order)
        {
            var e = ValueBuilder.DefaultValueFieldFromArrayTemplate(arr);
            e["m_FileID"].AsInt = FileId(x.file); e["m_PathID"].AsLong = x.id;
            list.Add(e);
        }
        arr.Children = list;
        pInfo.SetNewData(pre);
        dirs[sharedIdx].SetNewData(shared.file);
        using (var w = new AssetsFileWriter(output)) sb.file.Write(w);
        Console.WriteLine($"preload list: {list.Count} objects ({string.Join(", ", found.GroupBy(x => x.cid < 0 ? "?" : ((AssetClassID)x.cid).ToString()).OrderByDescending(g => g.Count()).Take(8).Select(g => $"{g.Count()} {g.Key}"))}); {dangling} dangling references" + (unknown.Count > 0 ? "; not in the folder: " + string.Join(", ", unknown) : ""));
        foreach (var kv in missingBy.OrderByDescending(kv => kv.Value).Take(15)) Console.WriteLine($"  dangling: {kv.Value} {kv.Key}");
        return 0;
    }
}
