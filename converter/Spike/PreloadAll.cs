// OriPort converter (D15): preload lists for many scene bundles in one run. GPL-3.0-or-later.
// The same list `preload` writes (see Preload.cs), but shared bundles are opened only when a scene reaches into them, and
// what each of their objects references is read once for all scenes.
using AssetsTools.NET;
using AssetsTools.NET.Extra;

static partial class Program
{
    // usage: spike preloadall <classdata.tpk> <dir of uncompressed scene bundles> <dir of uncompressed shared bundles> <out dir>
    static int PreloadAll(string tpk, string sceneDir, string sharedDir, string outDir, IEnumerable<string>? paths = null, Action<string, string>? done = null)
    {
        Directory.CreateDirectory(outDir);
        var am = new AssetsManager();
        am.LoadClassPackage(tpk);
        var byCab = Directory.GetFiles(sharedDir, "*.bundle").ToDictionary(p => CabName(Path.GetFileNameWithoutExtension(p)), StringComparer.OrdinalIgnoreCase);
        var files = new Dictionary<string, (AssetsFileInstance inst, Dictionary<long, AssetFileInfo> infos)?>(StringComparer.OrdinalIgnoreCase);
        (AssetsFileInstance inst, Dictionary<long, AssetFileInfo> infos)? Shared(string cab)
        {
            if (files.TryGetValue(cab, out var f)) return f;
            if (!byCab.TryGetValue(cab, out var path)) return files[cab] = null;
            var b = am.LoadBundleFile(path, true);
            int i = b.file.BlockAndDirInfo.DirectoryInfos.FindIndex(d => d.Name.Equals(cab, StringComparison.OrdinalIgnoreCase));
            var inst = am.LoadAssetsFileFromBundle(b, i, false);
            return files[cab] = (inst, inst.file.AssetInfos.ToDictionary(x => x.PathId));
        }
        var cache = new Dictionary<(string, long), List<(string, long)>>();
        static int Rank(int cid) => cid switch { CidMonoScript => 0, 48 => 1, CidTexture2D or CidMesh or CidAudioClip or 134 => 2, CidMaterial => 3, _ => 4 };
        int scenes = 0, bad = 0;

        foreach (var path in paths ?? Directory.GetFiles(sceneDir, "*.bundle").OrderBy(p => p))
        {
            var sb = am.LoadBundleFile(path, true);
            var dirs = sb.file.BlockAndDirInfo.DirectoryInfos;
            int sharedIdx = dirs.FindIndex(d => d.Name.EndsWith(".sharedAssets")), sceneIdx = dirs.FindIndex(d => !d.Name.EndsWith(".sharedAssets"));
            string sharedName = dirs[sharedIdx].Name, sceneName = dirs[sceneIdx].Name;
            var own = new Dictionary<string, (AssetsFileInstance inst, Dictionary<long, AssetFileInfo> infos)>();
            foreach (int i in new[] { sharedIdx, sceneIdx })
            {
                var inst = am.LoadAssetsFileFromBundle(sb, i, false);
                own[dirs[i].Name] = (inst, inst.file.AssetInfos.ToDictionary(x => x.PathId));
            }
            (AssetsFileInstance inst, Dictionary<long, AssetFileInfo> infos)? File(string n) => own.TryGetValue(n, out var o) ? o : Shared(n);
            var missing = new SortedSet<string>(); int dangling = 0;

            List<(string, long)> Refs(string file, long id)
            {
                bool isOwn = own.ContainsKey(file);
                if (!isOwn && cache.TryGetValue((file, id), out var l)) return l;
                l = new();
                var (inst, infos) = File(file)!.Value; var info = infos[id];
                if (info.TypeId is not (CidTexture2D or CidMesh or CidMonoScript or CidAudioClip or 48 or 134 or 142 or 150)) Walk(am.GetBaseField(inst, info));
                if (!isOwn) cache[(file, id)] = l;
                return l;

                void Walk(AssetTypeValueField f)
                {
                    foreach (var c in f.Children)
                        if (c.TypeName.StartsWith("PPtr<", StringComparison.Ordinal))
                        {
                            long pid = c["m_PathID"].AsLong; int fid = c["m_FileID"].AsInt; var ext = inst.file.Metadata.Externals;
                            if (pid == 0) continue;
                            if (fid < 0 || fid > ext.Count) { dangling++; continue; }
                            string to = fid == 0 ? file : ext[fid - 1].PathName.Split('/')[^1];
                            var t = File(to);
                            if (t == null) { if (fid != 0 && ext[fid - 1].PathName.StartsWith("archive:/")) missing.Add(to); continue; }
                            if (t.Value.infos.ContainsKey(pid)) l!.Add((to, pid)); else dangling++;
                        }
                        else if (c.Children.Count > 0 && c.Value?.ValueType != AssetValueType.ByteArray) Walk(c);
                }
            }

            var seen = new HashSet<(string, long)>(); var queue = new Queue<(string file, long id)>(); var found = new List<(string file, long id, int cid)>();
            foreach (var info in own[sceneName].infos.Values) { seen.Add((sceneName, info.PathId)); queue.Enqueue((sceneName, info.PathId)); }
            while (queue.Count > 0)
            {
                var (file, id) = queue.Dequeue();
                int cid = File(file)!.Value.infos[id].TypeId;
                if (file != sceneName && cid is not (142 or 150)) found.Add((file, id, cid));
                foreach (var r in Refs(file, id)) if (seen.Add(r)) queue.Enqueue(r);
            }

            var shared = own[sharedName].inst;
            var pInfo = shared.file.AssetInfos.First(i => i.TypeId == 150);
            var pre = am.GetBaseField(shared, pInfo);
            var arr = pre["m_Assets"]["Array"]; var list = new List<AssetTypeValueField>(); var ids = new Dictionary<string, int> { [sharedName] = 0 };
            foreach (var x in found.OrderBy(x => Rank(x.cid)))
            {
                if (!ids.TryGetValue(x.file, out int fid)) ids[x.file] = fid = ExternalOf(shared, x.file);
                var e = ValueBuilder.DefaultValueFieldFromArrayTemplate(arr);
                e["m_FileID"].AsInt = fid; e["m_PathID"].AsLong = x.id; list.Add(e);
            }
            arr.Children = list;
            pInfo.SetNewData(pre);
            dirs[sharedIdx].SetNewData(shared.file);
            using (var w = new AssetsFileWriter(Path.Combine(outDir, Path.GetFileName(path)))) sb.file.Write(w);
            scenes++;
            if (dangling > 0 || missing.Count > 0) { bad++; Console.WriteLine($"{Path.GetFileName(path)}: {dangling} dangling, missing bundles {string.Join(", ", missing)}"); }
            am.UnloadAssetsFile(own[sceneName].inst); am.UnloadAssetsFile(shared); am.UnloadBundleFile(sb);
            done?.Invoke(path, Path.Combine(outDir, Path.GetFileName(path)));
        }
        am.UnloadAll();
        Console.WriteLine($"preload lists: {scenes} scenes, {bad} with problems, {files.Count(f => f.Value != null)} shared bundles read");
        return 0;
    }
}
