// OriPort converter (D15). GPL-3.0-or-later. Which shared bundles each scene bundle needs (OriPortScenes opens them).
using AssetsTools.NET.Extra;

static partial class Program
{
    // usage: spike scenedeps <dir of scene bundles> <dir of shared bundles>   -> <shared dir>/scene-deps.txt
    static int SceneDeps(string sceneDir, string sharedDir)
    {
        var byCab = Directory.GetFiles(sharedDir, "*.bundle").ToDictionary(p => CabName(Path.GetFileNameWithoutExtension(p)), p => Path.GetFileName(p), StringComparer.OrdinalIgnoreCase);
        // Preload lists reach through shared files, so a file's own externals are everything its objects can reach.
        string Needs(string path)
        {
            var am = new AssetsManager(); var bun = am.LoadBundleFile(path, true); var l = new SortedSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < bun.file.BlockAndDirInfo.DirectoryInfos.Count; i++)
                if (bun.file.IsAssetsFile(i))
                    foreach (var e in am.LoadAssetsFileFromBundle(bun, i, false).file.Metadata.Externals)
                        if (e.PathName.StartsWith("archive:/") && byCab.TryGetValue(e.PathName.Split('/')[^1], out var b)) l.Add(b);
            am.UnloadAll(true);
            l.Remove("resources.bundle");
            return string.Join(" ", l);
        }
        var lines = new List<string> { "@resources:" + Needs(Path.Combine(sharedDir, "resources.bundle")) };
        foreach (var p in Directory.GetFiles(sceneDir, "*.bundle").OrderBy(p => p)) lines.Add(Path.GetFileNameWithoutExtension(p) + ":" + Needs(p));
        File.WriteAllLines(Path.Combine(sharedDir, "scene-deps.txt"), lines);
        var n = lines.Select(l => l.Count(c => c == ' ') + 1).ToList();
        Console.WriteLine($"scene deps: {lines.Count - 1} scenes; resources needs {n[0]}; a scene needs {n.Skip(1).Average():0} on average, at most {n.Skip(1).Max()}");
        return 0;
    }
}
