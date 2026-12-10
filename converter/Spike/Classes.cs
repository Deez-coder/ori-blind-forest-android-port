// OriPort converter spike (D15), step 5 exploration: object classes across the game's level files. GPL-3.0-or-later.
// usage: spike classes <classdata.tpk> <game Data dir> [file pattern, default level*]
using AssetsTools.NET;
using AssetsTools.NET.Extra;

static partial class Program
{
    static int Classes(string tpk, string dataDir, string pattern = "level*")
    {
        var am = new AssetsManager();
        am.LoadClassPackage(tpk);
        var total = new Dictionary<int, (int objects, int files)>();
        int files = 0;
        foreach (var f in Directory.GetFiles(dataDir, pattern).Where(f => !f.EndsWith(".resS") && !f.EndsWith(".resource")))
        {
            var inst = am.LoadAssetsFile(f, false);
            files++;
            foreach (var g in inst.file.AssetInfos.GroupBy(i => i.TypeId < 0 ? 114 : i.TypeId))
            {
                var t = total.GetValueOrDefault(g.Key);
                total[g.Key] = (t.objects + g.Count(), t.files + 1);
            }
            am.UnloadAssetsFile(inst);
        }
        Console.WriteLine($"{files} files ({pattern})");
        foreach (var kv in total.OrderByDescending(k => k.Value.objects))
            Console.WriteLine($"{kv.Value.objects,9} objects in {kv.Value.files,3} files  {kv.Key,4} {(AssetClassID)kv.Key}");
        return 0;
    }
}
