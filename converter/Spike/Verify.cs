// OriPort converter spike (D15): reads every object of a written bundle back through its own type tree and checks
// that it uses exactly its bytes (Unity reports a mismatch only as "file 'MemoryStream' is corrupted"). GPL-3.0-or-later.
using AssetsTools.NET;
using AssetsTools.NET.Extra;

static partial class Program
{
    // usage: spike verify <classdata.tpk> <bundle>
    static int Verify(string tpk, string bundle)
    {
        var am = new AssetsManager();
        am.LoadClassPackage(tpk);
        var bun = am.LoadBundleFile(bundle, true);
        int bad = 0, total = 0;
        var byType = new Dictionary<string, int>();
        for (int i = 0; i < bun.file.BlockAndDirInfo.DirectoryInfos.Count; i++)
        {
            if (!bun.file.IsAssetsFile(i)) continue;
            var f = am.LoadAssetsFileFromBundle(bun, i, false);
            foreach (var g in f.file.AssetInfos.GroupBy(x => x.PathId).Where(g => g.Count() > 1))
            {
                bad++; Console.WriteLine($"  {bun.file.BlockAndDirInfo.DirectoryInfos[i].Name}: path ID {g.Key} used {g.Count()} times");
            }
            foreach (var info in f.file.AssetInfos)
            {
                total++;
                string what;
                try
                {
                    var bf = am.GetBaseField(f, info);
                    int len = bf.WriteToByteArray().Length;
                    if (len == info.ByteSize) continue;
                    what = $"{len} bytes read of {info.ByteSize}";
                }
                catch (Exception ex) { what = ex.GetType().Name + ": " + ex.Message.Split('\n')[0]; }
                bad++;
                string type = info.TypeId == 114 ? $"MonoBehaviour#{info.ScriptTypeIndex}" : ((AssetClassID)info.TypeId).ToString();
                byType[type] = byType.GetValueOrDefault(type) + 1;
                if (byType[type] <= 2) Console.WriteLine($"  {bun.file.BlockAndDirInfo.DirectoryInfos[i].Name} {info.PathId} {type}: {what}");
            }
        }
        Console.WriteLine($"{total} objects, {bad} not matching their type tree" + (bad > 0 ? ": " + string.Join(", ", byType.Select(kv => $"{kv.Value} {kv.Key}")) : ""));
        return bad == 0 ? 0 : 1;
    }
}
