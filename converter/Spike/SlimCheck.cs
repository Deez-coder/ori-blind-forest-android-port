// OriPort converter. GPL-3.0-or-later. Development tool: `slim --stream` must not change a single texture or sound byte.
using AssetsTools.NET;
using AssetsTools.NET.Extra;

static partial class Program
{
    // usage: spike slimcheck <classdata.tpk> <original dir> <slimmed dir>
    static int SlimCheck(string tpk, string dirA, string dirB)
    {
        int same = 0, bad = 0, fields = 0, sounds = 0, objects = 0;
        Parallel.ForEach(Directory.GetFiles(dirA, "*.bundle"), new ParallelOptions { MaxDegreeOfParallelism = 3 }, pa =>
        {
            void Bad(string w) { Interlocked.Increment(ref bad); Console.WriteLine($"DIFFERENT {Path.GetFileName(pa)}: {w}"); }
            var am = new AssetsManager(); am.LoadClassPackage(tpk); var bm = new AssetsManager(); bm.LoadClassPackage(tpk);
            var ba = am.LoadBundleFile(pa, true); var bb = bm.LoadBundleFile(Path.Combine(dirB, Path.GetFileName(pa)), true);
            var fa = am.LoadAssetsFileFromBundle(ba, 0, false); var fb = bm.LoadAssetsFileFromBundle(bb, 0, false);
            byte[] Entry(AssetBundleFile f, int i) { f.GetFileRange(i, out long off, out long len); f.DataReader.Position = off; return f.DataReader.ReadBytes((int)len); }
            var da = ba.file.BlockAndDirInfo.DirectoryInfos; var db = bb.file.BlockAndDirInfo.DirectoryInfos;
            int rs = db.FindIndex(d => d.Name == db[0].Name + ".resS"); byte[] pix = rs < 0 ? Array.Empty<byte>() : Entry(bb.file, rs);
            int sa = da.FindIndex(d => d.Name.EndsWith(".resource")), sb = db.FindIndex(d => d.Name.EndsWith(".resource"));
            if (sa < 0 != sb < 0 || sa >= 0 && !Entry(ba.file, sa).AsSpan().SequenceEqual(Entry(bb.file, sb))) Bad("sound data"); else if (sa >= 0) Interlocked.Increment(ref sounds);
            var ib = fb.file.AssetInfos.ToDictionary(x => x.PathId);
            if (ib.Count != fa.file.AssetInfos.Count) Bad("object count");
            byte[] Raw(AssetsFileInstance f, AssetFileInfo x) { f.file.Reader.Position = x.GetAbsoluteByteOffset(f.file); return f.file.Reader.ReadBytes((int)x.ByteSize); }
            foreach (var x in fa.file.AssetInfos)
            {
                var y = ib[x.PathId]; Interlocked.Increment(ref objects);
                if (x.TypeId == CidAudioClip) continue;                       // only its preload flag may change
                if (x.TypeId != CidTexture2D) { if (x.TypeId != y.TypeId || !Raw(fa, x).AsSpan().SequenceEqual(Raw(fb, y))) Bad($"object {x.PathId} ({(AssetClassID)x.TypeId})"); continue; }
                var ta = am.GetBaseField(fa, x); var tb = bm.GetBaseField(fb, y); var want = ta["image data"].AsByteArray;
                foreach (var n in new[] { "m_Name", "m_Width", "m_Height", "m_TextureFormat", "m_MipCount", "m_CompleteImageSize" }) if (ta[n].AsString != tb[n].AsString) { Interlocked.Increment(ref fields); Bad($"texture {x.PathId} {n}"); }
                var sd = tb["m_StreamData"]; long off = (long)sd["offset"].AsULong; int size = (int)sd["size"].AsUInt;
                bool ok = want.Length == 0 ? size == 0 : size == want.Length && off + size <= pix.Length && pix.AsSpan((int)off, size).SequenceEqual(want);
                if (ok) Interlocked.Increment(ref same); else Bad($"texture {ta["m_Name"].AsString}");
            }
            am.UnloadAll(); bm.UnloadAll();
        });
        Console.WriteLine($"slim check: {same} textures identical, {sounds} sound files identical, {objects} objects compared, {bad} differences");
        return bad == 0 ? 0 : 1;
    }
}
