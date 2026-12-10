// OriPort converter. GPL-3.0-or-later. Development tool: which objects in a game file point at objects with given names.
using AssetsTools.NET;
using AssetsTools.NET.Extra;

static partial class Program
{
    // usage: spike whouses <classdata.tpk> <uncompressed bundle> <name,name,...>
    static int WhoUses(string tpk, string path, string[] names)
    {
        var am = new AssetsManager(); am.LoadClassPackage(tpk); var b = am.LoadBundleFile(path, true);
        for (int i = 0; i < b.file.BlockAndDirInfo.DirectoryInfos.Count; i++)
        {
            if (!b.file.IsAssetsFile(i)) continue;
            var f = am.LoadAssetsFileFromBundle(b, i, false); var want = new Dictionary<long, string>();
            foreach (var x in f.file.AssetInfos.Where(x => x.TypeId == CidAudioClip)) { var n = am.GetBaseField(f, x)["m_Name"].AsString; if (names.Contains(n)) want[x.PathId] = n; }
            foreach (var x in f.file.AssetInfos.Where(x => x.TypeId is not (CidTexture2D or CidMesh or 48 or CidAudioClip or 142 or 150)))
            {
                var bf = am.GetBaseField(f, x);
                void Walk(AssetTypeValueField v, string at)
                {
                    foreach (var c in v.Children)
                        if (c.TypeName.StartsWith("PPtr<")) { if (c["m_FileID"].AsInt == 0 && want.TryGetValue(c["m_PathID"].AsLong, out var n)) Console.WriteLine($"{n} <- {(AssetClassID)x.TypeId} {x.PathId} {at}.{c.FieldName}"); }
                        else if (c.Children.Count > 0 && c.Value?.ValueType != AssetValueType.ByteArray) Walk(c, at + "." + c.FieldName);
                }
                Walk(bf, bf.TypeName);
            }
        }
        return 0;
    }
}
