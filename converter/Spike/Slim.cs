// OriPort converter (D15). GPL-3.0-or-later. Smaller tables in the converted bundles: Unity keeps each open bundle's
// type list in memory, so types no object uses go, and (notree) the type trees, which only matter when the app's Unity
// version differs from the bundle's. With --stream (shared bundles), quality stays exactly the same:
//   - texture pixels move to a .resS file in the bundle, so Unity streams them to the GPU through its small upload
//     buffer instead of reading whole objects into its heap (which then stays big);
//   - the soundtracks of the extras videos (audio clips named like StreamingAssets/*.avi) are not loaded up front:
//     no game code plays them (MultiplatformVideoPlayer.AudioTrack is only an Xbox leftover; the videos have sound).
using AssetsTools.NET;
using AssetsTools.NET.Extra;

static partial class Program
{
    // usage: spike slim <in dir> <out dir> <tree|notree> [--stream <classdata.tpk> <StreamingAssets dir>]
    static int Slim(string inDir, string outDir, bool tree, string? tpk = null, string? videoDir = null)
    {
        var videos = videoDir == null ? new HashSet<string>() : Directory.GetFiles(videoDir, "*.avi").Select(v => Path.GetFileNameWithoutExtension(v)!).ToHashSet(StringComparer.OrdinalIgnoreCase);
        int streamed = 0, quiet = 0; long streamedBytes = 0;
        Directory.CreateDirectory(outDir);
        long before = 0, after = 0;
        Parallel.ForEach(Directory.GetFiles(inDir, "*.bundle"), new ParallelOptions { MaxDegreeOfParallelism = 4 }, path =>
        {
            var am = new AssetsManager(); if (tpk != null) am.LoadClassPackage(tpk);
            var bun = am.LoadBundleFile(path, true);
            var dirs = bun.file.BlockAndDirInfo.DirectoryInfos;
            for (int i = 0, n = dirs.Count; i < n; i++)
            {
                if (!bun.file.IsAssetsFile(i)) continue;
                var inst = am.LoadAssetsFileFromBundle(bun, i, false); var f = inst.file;
                Interlocked.Add(ref before, f.Header.MetadataSize);
                SlimFile(f, tree);
                if (tpk != null)
                {
                    string resName = dirs[i].Name + ".resS";
                    if (dirs.Any(d => d.Name == resName)) throw new Exception($"{path}: {resName} already exists");
                    var pixels = new MemoryStream();
                    foreach (var info in f.AssetInfos.Where(x => x.TypeId == CidTexture2D))
                    {
                        var t = am.GetBaseField(inst, info); var data = t["image data"].AsByteArray;
                        if (data.Length == 0) continue;
                        while (pixels.Position % 16 != 0) pixels.WriteByte(0);
                        t["m_StreamData"]["offset"].AsULong = (ulong)pixels.Position;
                        t["m_StreamData"]["size"].AsUInt = (uint)data.Length;
                        t["m_StreamData"]["path"].AsString = $"archive:/{dirs[i].Name}/{resName}";
                        pixels.Write(data);
                        t["image data"].AsByteArray = Array.Empty<byte>();
                        info.SetNewData(t);
                        Interlocked.Increment(ref streamed); Interlocked.Add(ref streamedBytes, data.Length);
                    }
                    foreach (var info in f.AssetInfos.Where(x => x.TypeId == CidAudioClip))
                    {
                        var c = am.GetBaseField(inst, info);
                        if (!videos.Contains(c["m_Name"].AsString) || !c["m_PreloadAudioData"].AsBool) continue;
                        c["m_PreloadAudioData"].AsBool = false; info.SetNewData(c); Interlocked.Increment(ref quiet);
                    }
                    if (pixels.Length > 0) { var res = AssetBundleDirectoryInfo.Create(resName, false); res.SetNewData(pixels.ToArray()); dirs.Add(res); }
                }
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
        if (tpk != null) Console.WriteLine($"stream: {streamed} textures ({streamedBytes / 1048576} MB) moved to .resS, {quiet} video soundtracks not preloaded");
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
