// OriPort converter. GPL-3.0-or-later. Development tool: what Unity keeps in memory for an open bundle (its files' tables).
using AssetsTools.NET;
using AssetsTools.NET.Extra;

static partial class Program
{
    // usage: spike metasize <dir of bundles> [every Nth]
    static int MetaSize(string dir, int step)
    {
        var paths = Directory.GetFiles(dir, "*.bundle").OrderBy(p => p).Where((_, i) => i % step == 0).ToList();
        long meta = 0, nodes = 0, strs = 0, types = 0, unusedNodes = 0, objs = 0, scripts = 0, ext = 0; int files = 0;
        foreach (var path in paths)
        {
            var am = new AssetsManager();
            var bun = am.LoadBundleFile(path, true);
            for (int i = 0; i < bun.file.BlockAndDirInfo.DirectoryInfos.Count; i++)
            {
                if (!bun.file.IsAssetsFile(i)) continue;
                var f = am.LoadAssetsFileFromBundle(bun, i, false).file; var m = f.Metadata; files++;
                meta += f.Header.MetadataSize; objs += f.AssetInfos.Count; scripts += m.ScriptTypes.Count; ext += m.Externals.Count; types += m.TypeTreeTypes.Count;
                var used = f.AssetInfos.Select(a => (a.TypeId, a.GetScriptIndex(f))).ToHashSet();
                if (m.TypeTreeEnabled) foreach (var t in m.TypeTreeTypes)
                {
                    nodes += t.Nodes?.Count ?? 0; strs += t.StringBufferBytes?.Length ?? 0;
                    if (!used.Contains((t.TypeId, t.ScriptTypeIndex))) unusedNodes += t.Nodes?.Count ?? 0;
                }
            }
            am.UnloadAll();
        }
        Console.WriteLine($"{paths.Count} bundles, {files} files: metadata {meta / 1048576.0:0.0} MB; {types} types, {nodes} nodes ({nodes * 32 / 1048576.0:0.0} MB; {unusedNodes} in unused types), strings {strs / 1048576.0:0.0} MB; {objs} objects ({objs * 24 / 1048576.0:0.0} MB), {scripts} scripts, {ext} externals");
        return 0;
    }
}
