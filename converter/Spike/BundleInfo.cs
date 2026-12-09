// OriPort converter spike: list a bundle's files, their objects, externals and script types. GPL-3.0-or-later.
// usage: spike bundleinfo <classdata.tpk> <bundle>
using AssetsTools.NET;
using AssetsTools.NET.Extra;

static partial class Program
{
    static int BundleInfo(string tpk, string path)
    {
        var am = new AssetsManager();
        am.LoadClassPackage(tpk);
        var bun = am.LoadBundleFile(path, true);
        var dirs = bun.file.BlockAndDirInfo.DirectoryInfos;
        for (int i = 0; i < dirs.Count; i++)
        {
            Console.WriteLine($"== [{i}] {dirs[i].Name} ({dirs[i].DecompressedSize} bytes, flags {dirs[i].Flags})");
            if (!bun.file.IsAssetsFile(i)) continue;
            var inst = am.LoadAssetsFileFromBundle(bun, i, false);
            am.LoadClassDatabaseFromPackage(inst.file.Metadata.UnityVersion);
            var m = inst.file.Metadata;
            Console.WriteLine($"   version {inst.file.Header.Version}, unity {m.UnityVersion}, typetrees {m.TypeTreeEnabled}, types {m.TypeTreeTypes.Count}, scripts {m.ScriptTypes.Count}");
            foreach (var e in m.Externals) Console.WriteLine($"   external: {e.PathName} ({e.OriginalPathName})");
            foreach (var info in inst.file.AssetInfos)
            {
                var bf = am.GetBaseField(inst, info);
                string name = bf?["m_Name"]?.IsDummy == false ? bf["m_Name"].AsString : "";
                Console.WriteLine($"   {info.PathId,22} {(AssetClassID)info.TypeId} {name}");
            }
        }
        return 0;
    }
}
