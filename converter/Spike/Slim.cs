// OriPort converter (D15). GPL-3.0-or-later. Smaller tables in the converted bundles: Unity keeps each open bundle's
// type list in memory, so types no object uses go, and (notree) the type trees, which only matter when the app's Unity
// version differs from the bundle's.
using AssetsTools.NET;
using AssetsTools.NET.Extra;

static partial class Program
{
    // usage: spike slim <in dir> <out dir> <tree|notree>
    static int Slim(string inDir, string outDir, bool tree)
    {
        Directory.CreateDirectory(outDir);
        long before = 0, after = 0;
        Parallel.ForEach(Directory.GetFiles(inDir, "*.bundle"), new ParallelOptions { MaxDegreeOfParallelism = 4 }, path =>
        {
            var am = new AssetsManager();
            var bun = am.LoadBundleFile(path, true);
            var dirs = bun.file.BlockAndDirInfo.DirectoryInfos;
            for (int i = 0; i < dirs.Count; i++)
            {
                if (!bun.file.IsAssetsFile(i)) continue;
                var f = am.LoadAssetsFileFromBundle(bun, i, false).file;
                Interlocked.Add(ref before, f.Header.MetadataSize);
                SlimFile(f, tree);
                dirs[i].SetNewData(f);
            }
            using var ms = new MemoryStream();
            using (var w = new AssetsFileWriter(ms)) { bun.file.Write(w); }
            am.UnloadAll();
            var am2 = new AssetsManager();
            var tmp = Path.Combine(outDir, Path.GetFileName(path));
            var b2 = new AssetBundleFile(); b2.Read(new AssetsFileReader(new MemoryStream(ms.ToArray())));
            using (var w = new AssetsFileWriter(tmp)) b2.Pack(w, AssetBundleCompressionType.LZ4);
        });
        Console.WriteLine($"slim: {Directory.GetFiles(outDir, "*.bundle").Length} bundles, tables were {before / 1048576} MB; files {Directory.GetFiles(inDir, "*.bundle").Sum(p => new FileInfo(p).Length) / 1048576} -> {Directory.GetFiles(outDir, "*.bundle").Sum(p => new FileInfo(p).Length) / 1048576} MB");
        return 0;
    }

    static void SlimFile(AssetsFile f, bool tree)
    {
        var m = f.Metadata; var old = m.TypeTreeTypes;
        var used = f.AssetInfos.Select(a => a.TypeIdOrIndex).ToHashSet();
        var map = new Dictionary<int, int>(); var keep = new List<TypeTreeType>();
        for (int i = 0; i < old.Count; i++) if (used.Contains(i)) { map[i] = keep.Count; keep.Add(old[i]); }
        foreach (var a in f.AssetInfos) a.TypeIdOrIndex = map[a.TypeIdOrIndex];
        m.TypeTreeTypes = keep;
        if (!tree) m.TypeTreeEnabled = false;
    }
}
