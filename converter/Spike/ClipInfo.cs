// OriPort converter. GPL-3.0-or-later. Development tool: the sound banks (FSB5) of named clips in shared bundles.
using AssetsTools.NET;
using AssetsTools.NET.Extra;

static partial class Program
{
    // usage: spike clipinfo <classdata.tpk> <dir of bundles> <name,name,...>
    static int ClipInfo(string tpk, string dir, string[] names)
    {
        var stats = new SortedDictionary<string, int>();
        foreach (var p in Directory.GetFiles(dir, "*.bundle"))
        {
            var am = new AssetsManager(); am.LoadClassPackage(tpk); var b = am.LoadBundleFile(p, true); var f = am.LoadAssetsFileFromBundle(b, 0, false);
            int ri = b.file.BlockAndDirInfo.DirectoryInfos.FindIndex(d => d.Name.EndsWith(".resource")); if (ri < 0) { am.UnloadAll(); continue; }
            b.file.GetFileRange(ri, out long off, out long len);
            foreach (var x in f.file.AssetInfos.Where(x => x.TypeId == CidAudioClip))
            {
                var c = am.GetBaseField(f, x); long o = (long)c["m_Resource"]["m_Offset"].AsULong, n = (long)c["m_Resource"]["m_Size"].AsULong; var r = b.file.DataReader; r.Position = off + o; var h = r.ReadBytes(64);
                int U(int i) => BitConverter.ToInt32(h, i);
                bool sizes = 60 + U(12) + U(16) + U(20) == n, inside = o + n <= len;
                string k = $"fsb v{U(4)} samples {U(8)} codec {U(24)} header ok {sizes} inside {inside} channels {c["m_Channels"].AsInt} freq {c["m_Frequency"].AsInt} bits {c["m_BitsPerSample"].AsInt}";
                stats[k] = stats.GetValueOrDefault(k) + 1;
                if (names.Contains(c["m_Name"].AsString)) Console.WriteLine($"{c["m_Name"].AsString} ({Path.GetFileName(p)}): {k}; offset {o} size {n} (file {len}); header {U(12)} names {U(16)} data {U(20)} flags {U(32)}; length {c["m_Length"].AsFloat} loadtype {c["m_LoadType"].AsInt} bg {c["m_LoadInBackground"].AsBool} subsound {c["m_SubsoundIndex"].AsInt}");
            }
            am.UnloadAll();
        }
        foreach (var kv in stats) Console.WriteLine($"{kv.Value,6} {kv.Key}");
        return 0;
    }
}
