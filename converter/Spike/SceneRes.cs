// OriPort converter. GPL-3.0-or-later. Development tool: what SceneRoot.SceneResources lists (the game destroys these).
using AssetsTools.NET;
using AssetsTools.NET.Extra;

static partial class Program
{
    // usage: spike sceneres <classdata.tpk> <scene dir> <shared dir> <scene,...>
    static int SceneRes(string tpk, string sceneDir, string sharedDir, string[] names)
    {
        var am = new AssetsManager(); am.LoadClassPackage(tpk);
        var byCab = Directory.GetFiles(sharedDir, "*.bundle").ToDictionary(p => CabName(Path.GetFileNameWithoutExtension(p)), StringComparer.OrdinalIgnoreCase);
        var cache = new Dictionary<string, AssetsFileInstance>();
        foreach (var n in names)
        {
            var b = am.LoadBundleFile(Path.Combine(sceneDir, n + ".bundle"), true); var dirs = b.file.BlockAndDirInfo.DirectoryInfos;
            int si = dirs.FindIndex(d => !d.Name.EndsWith(".sharedAssets")); var f = am.LoadAssetsFileFromBundle(b, si, false);
            foreach (var x in f.file.AssetInfos.Where(x => x.TypeId == 114))
            {
                var m = am.GetBaseField(f, x); var r = m["SceneResources"]; if (r.IsDummy) continue;
                var list = r["Array"].Children; var kinds = new SortedDictionary<string, int>();
                foreach (var p in list)
                {
                    int fid = p["m_FileID"].AsInt; long id = p["m_PathID"].AsLong; string where = fid == 0 ? "own" : f.file.Metadata.Externals[fid - 1].PathName.Split('/')[^1]; string k = where;
                    if (id == 0) k = "null";
                    else if (byCab.TryGetValue(where, out var path))
                    {
                        if (!cache.TryGetValue(where, out var t)) cache[where] = t = am.LoadAssetsFileFromBundle(am.LoadBundleFile(path, true), 0, false);
                        var o = t.file.GetAssetInfo(id); k = Path.GetFileNameWithoutExtension(path) + " " + (o == null ? "missing" : ((AssetClassID)o.TypeId).ToString());
                    }
                    kinds[k] = kinds.GetValueOrDefault(k) + 1;
                }
                Console.WriteLine($"{n}: {list.Count} resources: {string.Join(", ", kinds.Select(k => $"{k.Key} x{k.Value}"))}");
            }
            am.UnloadAssetsFile(f);
        }
        return 0;
    }
}
