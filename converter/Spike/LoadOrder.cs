// OriPort converter spike (D15), step 5c: writes the order shared bundles load in, dependencies first, read from the
// bundles' own external references. GPL-3.0-or-later.
using AssetsTools.NET.Extra;

static partial class Program
{
    // usage: spike loadorder <dir of shared bundles>   -> <dir>/load-order.txt (one file name per line)
    static int LoadOrder(string dir)
    {
        var am = new AssetsManager();
        var byCab = new Dictionary<string, string>();              // internal file name -> bundle
        var refs = new SortedDictionary<string, List<string>>(StringComparer.Ordinal);   // bundle -> internal names it references
        foreach (var path in Directory.GetFiles(dir, "*.bundle"))
        {
            string name = Path.GetFileName(path);
            var bun = am.LoadBundleFile(path, true);
            refs[name] = new();
            for (int i = 0; i < bun.file.BlockAndDirInfo.DirectoryInfos.Count; i++)
            {
                if (!bun.file.IsAssetsFile(i)) continue;
                byCab[bun.file.BlockAndDirInfo.DirectoryInfos[i].Name] = name;
                foreach (var e in am.LoadAssetsFileFromBundle(bun, i, false).file.Metadata.Externals)
                    if (e.PathName.StartsWith("archive:/")) refs[name].Add(e.PathName.Split('/')[^1]);
            }
        }
        var order = new List<string>(); var state = new Dictionary<string, int>();   // 1 = being visited, 2 = done
        void Visit(string b)
        {
            state[b] = 1;
            foreach (var cab in refs[b])
            {
                if (!byCab.TryGetValue(cab, out var d)) { Console.WriteLine($"  {b} needs {cab}, which is not in this folder"); continue; }
                int st = state.GetValueOrDefault(d);
                if (st == 1 && d != b) Console.WriteLine($"  cycle: {b} <-> {d}");
                if (st == 0) Visit(d);
            }
            state[b] = 2; order.Add(b);
        }
        foreach (var b in refs.Keys) if (!state.ContainsKey(b)) Visit(b);
        File.WriteAllLines(Path.Combine(dir, "load-order.txt"), order);
        Console.WriteLine("load order: " + string.Join(", ", order));
        return 0;
    }
}
