// OriPort converter. GPL-3.0-or-later. Development tool: what a set of loaded scenes brings into memory, by kind.
using AssetsTools.NET;
using AssetsTools.NET.Extra;

static partial class Program
{
    // usage: spike scenecost <classdata.tpk> <scene dir> <shared dir> <scene,scene,...>
    static int SceneCost(string tpk, string sceneDir, string sharedDir, string[] names)
    {
        var am = new AssetsManager(); am.LoadClassPackage(tpk);
        var byCab = Directory.GetFiles(sharedDir, "*.bundle").ToDictionary(p => CabName(Path.GetFileNameWithoutExtension(p)), StringComparer.OrdinalIgnoreCase);
        var files = new Dictionary<string, (AssetsFileInstance inst, Dictionary<long, AssetFileInfo> infos)?>(StringComparer.OrdinalIgnoreCase);
        (AssetsFileInstance inst, Dictionary<long, AssetFileInfo> infos)? F(string cab)
        {
            if (files.TryGetValue(cab, out var f)) return f;
            if (!byCab.TryGetValue(cab, out var path)) return files[cab] = null;
            var b = am.LoadBundleFile(path, true); var inst = am.LoadAssetsFileFromBundle(b, 0, false);
            return files[cab] = (inst, inst.file.AssetInfos.ToDictionary(x => x.PathId));
        }
        var all = new Dictionary<(string, long), (AssetsFileInstance inst, AssetFileInfo info, string by)>();
        foreach (var n in names)
        {
            var sb = am.LoadBundleFile(Path.Combine(sceneDir, n + ".bundle"), true);
            var dirs = sb.file.BlockAndDirInfo.DirectoryInfos;
            for (int i = 0; i < dirs.Count; i++)
            {
                var inst = am.LoadAssetsFileFromBundle(sb, i, false);
                files[dirs[i].Name] = (inst, inst.file.AssetInfos.ToDictionary(x => x.PathId));
                if (!dirs[i].Name.EndsWith(".sharedAssets")) foreach (var x in inst.file.AssetInfos) all.TryAdd((dirs[i].Name, x.PathId), (inst, x, n));
            }
            string shared = dirs.First(d => d.Name.EndsWith(".sharedAssets")).Name; var si = files[shared]!.Value.inst;
            var pre = am.GetBaseField(si, si.file.AssetInfos.First(i => i.TypeId == 150));
            foreach (var p in pre["m_Assets"]["Array"].Children)
            {
                int fid = p["m_FileID"].AsInt; string cab = fid == 0 ? shared : si.file.Metadata.Externals[fid - 1].PathName.Split('/')[^1];
                var f = F(cab); long id = p["m_PathID"].AsLong;
                if (f != null && f.Value.infos.TryGetValue(id, out var info)) all.TryAdd((cab, id), (f.Value.inst, info, n));
            }
        }
        foreach (var g in all.Values.GroupBy(v => v.info.TypeId).OrderByDescending(g => g.Sum(v => (long)v.info.ByteSize)).Take(14))
            Console.WriteLine($"{(AssetClassID)g.Key,-22} {g.Count(),6}  {g.Sum(v => (long)v.info.ByteSize) / 1048576.0,7:0.0} MB");
        Console.WriteLine("-- textures by first scene"); 
        var tex = all.Values.Where(v => v.info.TypeId == CidTexture2D).Select(v => { var t = am.GetBaseField(v.inst, v.info); return (v.by, n: t["m_Name"].AsString, w: t["m_Width"].AsInt, h: t["m_Height"].AsInt, f: t["m_TextureFormat"].AsInt, mips: t["m_MipCount"].AsInt, bytes: v.info.ByteSize); }).ToList();
        foreach (var g in tex.GroupBy(t => t.by)) Console.WriteLine($"   {g.Key,-36} {g.Count(),4} {g.Sum(t => (long)t.bytes) / 1048576.0,7:0.0} MB; with mipmaps {g.Where(t => t.mips > 1).Sum(t => (long)t.bytes) / 1048576.0:0.0}");
        foreach (var t in tex.OrderByDescending(t => t.bytes).Take(40)) Console.WriteLine($"     {t.n} {t.w}x{t.h} fmt {t.f} mips {t.mips} {t.bytes / 1048576.0:0.0} MB ({t.by})");
        Console.WriteLine("-- audio");
        var au = all.Values.Where(v => v.info.TypeId == CidAudioClip).Select(v => { var t = am.GetBaseField(v.inst, v.info); return (v.by, n: t["m_Name"].AsString, len: t["m_Length"].AsFloat, load: t["m_LoadType"].AsInt, pre: t["m_PreloadAudioData"].AsBool, fmt: t["m_CompressionFormat"].AsInt, bytes: v.info.ByteSize + t["m_Resource"]["m_Size"].AsLong); }).ToList();
        foreach (var g in au.GroupBy(a => (a.load, a.pre, a.fmt))) Console.WriteLine($"   load type {g.Key.load} preload {g.Key.pre} format {g.Key.fmt}: {g.Count()}, {g.Sum(a => a.bytes) / 1048576.0:0.0} MB; longer than 10 s: {g.Count(a => a.len > 10)}, {g.Where(a => a.len > 10).Sum(a => a.bytes) / 1048576.0:0.0} MB");
        foreach (var a in au.OrderByDescending(a => a.bytes).Take(12)) Console.WriteLine($"     {a.n} {a.len:0} s load {a.load} {a.bytes / 1048576.0:0.0} MB ({a.by})");
        var sh = all.Values.Where(v => v.info.TypeId == 48).ToList();
        Console.WriteLine($"-- shaders {sh.Count}, distinct names {sh.Select(v => am.GetBaseField(v.inst, v.info)["m_ParsedForm"]["m_Name"].AsString).Distinct().Count()}");
        var me = all.Values.Where(v => v.info.TypeId == CidMesh).Select(v => am.GetBaseField(v.inst, v.info)).ToList();
        Console.WriteLine($"-- meshes {me.Count}, readable {me.Count(m => m["m_IsReadable"].AsBool)}, keep vertices {me.Count(m => m["m_KeepVertices"].AsBool)}, keep indices {me.Count(m => m["m_KeepIndices"].AsBool)}");
        return 0;
    }
}
