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

    // usage: spike preloadres <classdata.tpk> <resources bundle> <dir of shared bundles> <out>
    // Per Resources path: the list of everything the asset reaches (other bundles included), in the AssetBundle object.
    static int PreloadResources(string tpk, string resPath, string sharedDir, string output)
    {
        var am = new AssetsManager();
        am.LoadClassPackage(tpk);
        var files = new Dictionary<string, (AssetsFileInstance inst, Dictionary<long, AssetFileInfo> infos)>(StringComparer.OrdinalIgnoreCase);
        BundleFileInstance? res = null; string resName = "";
        foreach (var p in Directory.GetFiles(sharedDir, "*.bundle"))
        {
            bool isRes = Path.GetFileName(p).Equals(Path.GetFileName(resPath), StringComparison.OrdinalIgnoreCase);
            var b = am.LoadBundleFile(isRes ? resPath : p, true);
            for (int i = 0; i < b.file.BlockAndDirInfo.DirectoryInfos.Count; i++)
            {
                if (!b.file.IsAssetsFile(i)) continue;
                var f = am.LoadAssetsFileFromBundle(b, i, false);
                string n = b.file.BlockAndDirInfo.DirectoryInfos[i].Name;
                files[n] = (f, f.file.AssetInfos.ToDictionary(x => x.PathId));
                if (isRes) { res = b; resName = n; }
            }
        }
        if (res == null) { Console.Error.WriteLine("resources bundle not in the shared folder"); return 1; }
        var cache = new Dictionary<(string, long), List<(string, long)>>();
        List<(string file, long id)> Refs((string file, long id) at)
        {
            if (cache.TryGetValue(at, out var l)) return l;
            cache[at] = l = new();
            var (inst, infos) = files[at.file]; var info = infos[at.id];
            if (info.TypeId is CidTexture2D or CidMesh or CidMonoScript or CidAudioClip or 48 or 134) return l;
            void Walk(AssetTypeValueField f)
            {
                foreach (var c in f.Children)
                    if (c.TypeName.StartsWith("PPtr<", StringComparison.Ordinal))
                    {
                        long id = c["m_PathID"].AsLong; int fid = c["m_FileID"].AsInt; var ext = inst.file.Metadata.Externals;
                        if (id == 0 || fid < 0 || fid > ext.Count) continue;
                        string to = fid == 0 ? at.file : ext[fid - 1].PathName.Split('/')[^1];
                        if (files.TryGetValue(to, out var t) && t.infos.ContainsKey(id)) l.Add((to, id));
                    }
                    else if (c.Children.Count > 0 && c.Value?.ValueType != AssetValueType.ByteArray) Walk(c);
            }
            Walk(am.GetBaseField(inst, info));
            return l;
        }
        static int Rank(int cid) => cid switch { CidMonoScript => 0, 48 => 1, CidTexture2D or CidMesh or CidAudioClip or 134 => 2, CidMaterial => 3, _ => 4 };
        var rf = files[resName].inst;
        var abInfo = rf.file.AssetInfos.First(x => x.TypeId == 142);
        var ab = am.GetBaseField(rf, abInfo);
        var preArr = ab["m_PreloadTable"]["Array"]; var pre = new List<AssetTypeValueField>();
        var extIndex = new Dictionary<string, int>(); int biggest = 0;
        foreach (var entry in ab["m_Container"]["Array"].Children)
        {
            var asset = entry["second"]["asset"]; int fid = asset["m_FileID"].AsInt;
            string f0 = fid == 0 ? resName : rf.file.Metadata.Externals[fid - 1].PathName.Split('/')[^1];
            var start = (f0, asset["m_PathID"].AsLong);
            if (!files.TryGetValue(f0, out var sf) || !sf.infos.ContainsKey(start.Item2)) { Console.WriteLine($"resource missing: {entry["first"].AsString}"); continue; }
            var seen = new HashSet<(string, long)> { start }; var q = new Queue<(string file, long id)>(); q.Enqueue(start);
            while (q.Count > 0) foreach (var r in Refs(q.Dequeue())) if (seen.Add(r)) q.Enqueue(r);
            entry["second"]["preloadIndex"].AsInt = pre.Count; entry["second"]["preloadSize"].AsInt = seen.Count;
            biggest = Math.Max(biggest, seen.Count);
            foreach (var (f, id) in seen.OrderBy(x => Rank(files[x.Item1].infos[x.Item2].TypeId)))
            {
                var e = ValueBuilder.DefaultValueFieldFromArrayTemplate(preArr);
                if (!f.Equals(resName, StringComparison.OrdinalIgnoreCase))
                {
                    if (!extIndex.TryGetValue(f, out int idx)) extIndex[f] = idx = ExternalOf(rf, f);
                    e["m_FileID"].AsInt = idx;
                }
                e["m_PathID"].AsLong = id; pre.Add(e);
            }
        }
        preArr.Children = pre;
        abInfo.SetNewData(ab);
        res.file.BlockAndDirInfo.DirectoryInfos[0].SetNewData(rf.file);
        using (var w = new AssetsFileWriter(output)) res.file.Write(w);
        am.UnloadAll();
        Console.WriteLine($"resources: {ab["m_Container"]["Array"].Children.Count} paths, {pre.Count} preload entries (largest {biggest})");
        return 0;
    }

    static int ExternalOf(AssetsFileInstance f, string name)
    {
        var ext = f.file.Metadata.Externals; string path = $"archive:/{name}/{name}";
        int i = ext.FindIndex(e => e.PathName == path);
        if (i < 0) { ext.Add(new AssetsFileExternal { PathName = path, OriginalPathName = path, VirtualAssetPathName = "", Type = AssetsFileExternalType.Normal, Guid = default }); i = ext.Count - 1; }
        return i + 1;
    }
}
