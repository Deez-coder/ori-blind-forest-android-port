// OriPort converter (D15, D21). GPL-3.0-or-later. The whole game in one run, with little memory and storage, for phones:
//   - big data (texture pixels, sounds) goes to temporary files while a file is converted, never into memory as a whole;
//   - each bundle is compressed right after it is converted; what stays in between is small ("meta": no pixels, no sounds);
//   - with --delete, the player's big files (.resS, .resource, levels) go as soon as their converted copy is safely written.
// Stopped halfway, it carries on where it was (also with --delete): a file counts as done once it has its final name.
// Results are identical to the separate steps' (scene, shared, preloadres, preloadall, slim, fixblocks, scenedeps).
using System.Buffers.Binary;
using System.Collections.Concurrent;
using AssetsTools.NET;
using AssetsTools.NET.Extra;

static partial class Program
{
    /// Where a shared file's big data goes while it is converted.
    sealed class Spool : IDisposable
    {
        public readonly FileStream Pixels, Sound;
        public readonly HashSet<string> Videos;
        long since;
        public Spool(string basePath, HashSet<string> videos) { Pixels = File.Create(basePath + ".resS"); Sound = File.Create(basePath + ".resource"); Videos = videos; }

        /// A data file being read must belong to the file being converted: with --delete, it is deleted next.
        public void Source(string path, string owner)
        {
            if (!BigFiles(Path.GetFileNameWithoutExtension(owner)).Contains(Path.GetFileName(path), StringComparer.OrdinalIgnoreCase))
                throw new InvalidDataException($"{owner} reads {Path.GetFileName(path)}");
            if (!File.Exists(path)) throw new FileNotFoundException($"{owner} needs {Path.GetFileName(path)}, which is not there");
        }

        /// Frees big buffers early: the runtime lets them pile up.
        public void Breathe(long bytes) { since += bytes; if (since < 48 << 20) return; since = 0; GC.Collect(); }
        public void Dispose() { Pixels.Dispose(); Sound.Dispose(); }
    }

    static string[] BigFiles(string name) => new[] { name + ".assets.resS", name + ".resource", name + ".assets.resource" };

    // usage: spike install <game data dir> <kit dir> <out dir> [--delete] [--jobs n] [--icons dir] [--etc2] [--again]
    //   [--files list]: the big files are not in the data dir yet. `list` has a line "<bytes> <name>" for each; the program says
    //   "need <name>", whoever started it puts the file there and answers "ok <name>" (or "fail <name> <why>"), and the copy is deleted
    //   after use. With --delete it then says "gone <name>": the original can go.
    //   out: shared/ and scenes/ (bundles), dlls/ (patched game code), installed.txt once everything is done; work/ meanwhile
    //   kit: classdata.tpk, template, templatescene, compat-layouts/, levels.txt ("<number> <scene name>"), shared.txt (names)
    static int Install(string[] args)
    {
        var screen = Console.Out;
        try { return InstallAll(args); }
        catch (Exception e)
        {
            while (e is AggregateException a && a.InnerException != null) e = a.InnerException;
            Console.WriteLine(e); screen.WriteLine("error " + e.Message.Replace('\n', ' ')); screen.Flush();
            return 1;
        }
    }

    static readonly string[] GameDlls = { "LibTessDotNet", "LostPolygon.SpriteSharp.Clipper", "J2i.Net.XInputWrapper", "SteamworksManaged", "Assembly-CSharp-firstpass", "Assembly-CSharp" };

    // Goes up when what this makes changes, so that a game set up before is set up again (InstallService.FORMAT says the same).
    //   1: 0.1.0   2: sorting layers (0.1.1, not given out)   3: references between components (joints), 0.1.2   4: line and trail looks, ETC2, 0.1.5
    const string Format = "4";

    static int InstallAll(string[] args)
    {
        string game = args[1], kit = args[2], output = args[3];
        bool delete = args.Contains("--delete");
        ToEtc2 = args.Contains("--etc2");
        int ii = Array.IndexOf(args, "--icons"), ji = Array.IndexOf(args, "--jobs");
        long ram = GC.GetGCMemoryInfo().TotalAvailableMemoryBytes >> 20;
        int jobs = ji > 0 ? int.Parse(args[ji + 1]) : Math.Clamp(Math.Min(Environment.ProcessorCount / 2, (int)(ram / 2000)), 1, 4);
        string K(string f) => Path.Combine(kit, f);
        string G(string f) => Path.Combine(game, f);
        string Dir(string d) { string p = Path.Combine(output, d); Directory.CreateDirectory(p); return p; }
        string work = Dir("work"), meta = Dir("work/meta"), raw = Dir("work/raw"), listed = Dir("work/listed"), packed = Dir("shared"), scenes = Dir("scenes"), dlls = Dir("dlls"); string mark = Path.Combine(output, "installed.txt");
        var screen = Console.Out;
        // What an older version of this program made is thrown away: the game must be set up again.
        string made = Path.Combine(output, "format.txt");
        bool stale = args.Contains("--again") || !(File.Exists(made) && File.ReadAllText(made).Trim() == Format) && (File.Exists(mark) || Directory.EnumerateFileSystemEntries(scenes).Any() || Directory.EnumerateFileSystemEntries(packed).Any());
        var log = new StreamWriter(Path.Combine(output, "install.log"), append: true) { AutoFlush = true };
        Console.SetOut(TextWriter.Synchronized(log));
        void Say(string t) { lock (screen) { screen.WriteLine(t); screen.Flush(); } }

        string tpk = K("classdata.tpk"), template = K("template"), sceneTemplate = K("templatescene"), compat = K("compat-layouts"), managed = G("Managed");
        var levels = File.ReadAllLines(K("levels.txt")).Select(l => l.Split(' ', StringSplitOptions.RemoveEmptyEntries)).Where(l => l.Length >= 2).Select(l => (file: "level" + l[0], name: l[1])).ToList();
        int fi = Array.IndexOf(args, "--files");
        var listed_ = fi < 0 ? null : File.ReadAllLines(args[fi + 1]).Select(l => l.Split(' ', 2)).Where(l => l.Length == 2).ToDictionary(l => l[1], l => long.Parse(l[0]), StringComparer.OrdinalIgnoreCase);
        bool Have(string f) => listed_ != null ? listed_.ContainsKey(f) || File.Exists(G(f)) : File.Exists(G(f));
        long Big(string n) => BigFiles(n).Where(Have).Sum(f => listed_ != null && listed_.TryGetValue(f, out long size) ? size : new FileInfo(G(f)).Length);
        var asked = new Dictionary<string, TaskCompletionSource<string?>>();
        void Fetch(IEnumerable<string> files)
        {
            if (listed_ == null) return;
            foreach (var f in files.Where(f => listed_.ContainsKey(f) && !File.Exists(G(f))))
            {
                var t = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
                lock (asked) asked[f] = t;
                Say("need " + f);
                if (t.Task.Result is { } why) throw new IOException($"{f}: {why}");
            }
        }
        if (listed_ != null) new Thread(() =>
        {
            while (Console.In.ReadLine() is { } line)
            {
                var w = line.Split(' ', 3);
                if (w.Length < 2) continue;
                lock (asked) if (asked.Remove(w[1], out var t)) t.SetResult(w[0] == "ok" ? null : w.Length > 2 ? w[2] : "not copied");
            }
            lock (asked) foreach (var t in asked.Values) t.TrySetResult("the app stopped");
        }) { IsBackground = true }.Start();
        var shared = File.ReadAllLines(K("shared.txt")).Select(l => l.Trim()).Where(l => l != "" && l != "resources").OrderBy(Big).ToList();
        var videos = Directory.Exists(G("StreamingAssets")) ? Directory.GetFiles(G("StreamingAssets"), "*.avi").Select(v => Path.GetFileNameWithoutExtension(v)!).ToHashSet(StringComparer.OrdinalIgnoreCase) : new();
        string Packed(string n) => Path.Combine(packed, n + ".bundle");
        string Meta(string n) => Path.Combine(meta, n + ".bundle");
        string SceneOf(string n) => Path.Combine(scenes, n + ".bundle");

        // Everything must be there before the first file goes.
        var missing = shared.Append("resources").Select(n => n + ".assets").Concat(GameDlls.Select(d => "Managed/" + d + ".dll")).Append("globalgamemanagers").Where(f => !Have(f))
            .Concat(levels.Where(l => (stale || !File.Exists(SceneOf(l.name))) && !Have(l.file)).Select(l => l.file)).ToList();
        if (missing.Count > 0) { Say($"error missing game files: {string.Join(", ", missing.Take(5))}{(missing.Count > 5 ? $" and {missing.Count - 5} more" : "")}"); return 3; }

        if (stale) File.Delete(made);       // first: stopped halfway through clearing, it must clear again
        if (File.Exists(mark)) File.Delete(mark);
        if (stale)
        {
            foreach (var d in new[] { packed, scenes, dlls, meta, raw, listed }) { Directory.Delete(d, true); Directory.CreateDirectory(d); }
            foreach (var f in Directory.GetFiles(work)) File.Delete(f);
        }
        File.WriteAllText(made, Format + "\n");

        // Progress goes by how long things take: a shared file by its size, a level about as long as 12 MB.
        var weight = shared.Append("resources").ToDictionary(n => n, n => 5 + (int)(Big(n) >> 20));
        foreach (var l in levels) weight[l.name] = 12;
        weight["code"] = 20;
        int total = weight.Values.Sum(), finished = 0;
        void Progress(string what) => Say($"progress {Interlocked.Add(ref finished, weight[what])} {total} {what}");
        void Gone(IEnumerable<string> files)
        {
            foreach (var f in files)
            {
                if (delete || listed_ != null) File.Delete(G(f));        // with --files: only the copy
                if (delete && listed_ != null && listed_.ContainsKey(f)) Say("gone " + f);
            }
        }
        Say($"start {weight.Count} files, {jobs} at a time{(delete ? ", deleting originals" : "")}");
        ParallelOptions Par(int n) => new() { MaxDegreeOfParallelism = n };

        void Convert(string n)
        {
            Fetch(BigFiles(n));
            string at = Path.Combine(work, n);
            using (var spool = new Spool(at, videos)) Shared(tpk, G(n + ".assets"), template, at + ".part", managed, compat, spool);
        }

        // The game's code, and its ability icons for the touch buttons (from the files deleted later).
        foreach (var d in GameDlls)
        {
            string final = Path.Combine(dlls, d + ".dll");
            if (File.Exists(final)) continue;
            int r = IlPatch(new[] { "ilpatch", Path.Combine(managed, d + ".dll"), final + ".part", "--ref", compat });
            if (r != 0) throw new InvalidDataException($"could not patch {d}.dll");
            Commit(final + ".part", final);
        }
        CodeUpdate(dlls);
        if (ii > 0 && Have("resources.assets.resS") && !File.Exists(Path.Combine(args[ii + 1], "STOMP.png"))) try { Fetch(new[] { "resources.assets.resS" }); Icons(tpk, G("resources.assets"), args[ii + 1]); } catch (Exception e) { Console.WriteLine("icons: " + e); }
        Progress("code");

        // 1. Shared files, the smallest first: with --delete, they make room for the big ones.
        Parallel.ForEach(Partitioner.Create(shared, EnumerablePartitionerOptions.NoBuffering), Par(jobs), n =>
        {
            if (!File.Exists(Packed(n)) || !File.Exists(Meta(n)))
            {
                string at = Path.Combine(work, n);
                Convert(n);
                PackSlim(at + ".part", at + ".packed", jobs, (".resource", at + ".resource"), (".resS", at + ".resS"));
                Commit(at + ".part", Meta(n)); Commit(at + ".packed", Packed(n));
                File.Delete(at + ".resS"); File.Delete(at + ".resource");
                GC.Collect();
            }
            Gone(BigFiles(n)); Progress(n);
        });

        // 2. resources: its preload lists reach into all the others.
        if (!File.Exists(Packed("resources")))
        {
            string at = Path.Combine(work, "resources"), ready = at + ".ready", withLists = at + ".lists";
            if (!File.Exists(ready)) { Convert("resources"); Commit(at + ".part", Meta("resources")); Commit(null, ready); }
            PreloadResources(tpk, Meta("resources"), meta, withLists);
            PackSlim(withLists, at + ".packed", jobs, (".resource", at + ".resource"), (".resS", at + ".resS"));
            Commit(withLists, Meta("resources")); Commit(at + ".packed", Packed("resources"));
            File.Delete(at + ".resS"); File.Delete(at + ".resource"); File.Delete(ready);
        }
        Gone(BigFiles("resources")); Progress("resources");
        GC.Collect();

        // 3. Levels: converted several at a time; one thread adds the preload lists and compresses.
        using (var queue = new BlockingCollection<string>(8))
        using (var stop = new CancellationTokenSource())
        {
            var original = levels.ToDictionary(l => l.name, l => l.file);
            foreach (var l in levels.Where(l => File.Exists(SceneOf(l.name)))) { Gone(new[] { l.file }); Progress(l.name); }
            var producer = Task.Run(() =>
            {
                try
                {
                    Parallel.ForEach(Partitioner.Create(levels.Where(l => !File.Exists(SceneOf(l.name))).ToList(), EnumerablePartitionerOptions.NoBuffering), new ParallelOptions { MaxDegreeOfParallelism = jobs, CancellationToken = stop.Token }, l =>
                    {
                        string r = Path.Combine(raw, l.name + ".bundle");
                        Fetch(new[] { l.file });
                        Scene(tpk, G(l.file), l.name, template, sceneTemplate, r, managed, compat);
                        queue.Add(r, stop.Token);
                    });
                }
                finally { queue.CompleteAdding(); }
            });
            try
            {
                PreloadAll(tpk, raw, meta, listed, queue.GetConsumingEnumerable(), (r, l) =>
                {
                    string n = Path.GetFileNameWithoutExtension(r), done = Path.Combine(work, n + ".packed");
                    PackSlim(l, done, jobs);
                    Commit(done, SceneOf(n));
                    File.Delete(r); File.Delete(l);
                    Gone(new[] { original[n] }); Progress(n);
                });
            }
            catch { stop.Cancel(); try { producer.Wait(); } catch { } throw; }
            producer.Wait();
        }

        SceneDeps(scenes, meta);
        File.Move(Path.Combine(meta, "scene-deps.txt"), Path.Combine(packed, "scene-deps.txt"), true);
        Directory.Delete(work, true);
        File.WriteAllText(mark, Format + "\n");
        Say("done");
        return 0;
    }

    /// Gives a finished file its final name once it is really on the storage (null: an empty marker file).
    static void Commit(string? part, string final)
    {
        if (part == null) { File.Create(final).Dispose(); return; }
        using (var f = new FileStream(part, FileMode.Open, FileAccess.ReadWrite)) f.Flush(true);
        File.Move(part, final, true);
    }

    /// What `slim ... tree` and `fixblocks` do, for one bundle and from files: unused types go, `extra` files are added,
    /// all LZ4-compressed in 128 KB blocks (each checked by decompressing it again).
    static void PackSlim(string input, string output, int jobs, params (string ext, string path)[] extra)
    {
        var am = new AssetsManager();
        var bun = am.LoadBundleFile(input, true); var head = bun.file.Header;
        var dirs = bun.file.BlockAndDirInfo.DirectoryInfos;
        var parts = new List<(string name, uint flags, Stream data)>();
        for (int i = 0; i < dirs.Count; i++)
        {
            var ms = new MemoryStream();
            if (bun.file.IsAssetsFile(i))
            {
                var f = am.LoadAssetsFileFromBundle(bun, i, false).file;
                SlimFile(f, true);
                f.Write(new AssetsFileWriter(ms));
            }
            else { bun.file.GetFileRange(i, out long off, out long len); bun.file.DataReader.Position = off; ms.Write(bun.file.DataReader.ReadBytes((int)len)); }
            ms.Position = 0;
            parts.Add((dirs[i].Name, dirs[i].Flags, ms));
        }
        foreach (var (ext, path) in extra) if (new FileInfo(path).Length > 0) parts.Add((dirs[0].Name + ext, 0, File.OpenRead(path)));
        string sig = head.Signature, gen = head.GenerationVersion, engine = head.EngineVersion; uint version = head.Version;
        am.UnloadAll();

        using var o = new FileStream(output, FileMode.Create, FileAccess.ReadWrite, FileShare.None, 1 << 20);
        var w = new AssetsFileWriter(o) { BigEndian = true };
        void Header(long size, uint cl, uint ul)
        {
            w.Position = 0;
            new AssetBundleHeader { Signature = sig, Version = version, GenerationVersion = gen, EngineVersion = engine,
                FileStreamHeader = new AssetBundleFSHeader { TotalFileSize = size, CompressedSize = cl, DecompressedSize = ul, Flags = (AssetBundleFSHeaderFlags)0xC3 } }.Write(w);
            if (version >= 7) w.Align16();
        }
        Header(0, 0, 0);
        const int Block = 131072; int batch = jobs * 8;
        var blocks = new List<AssetBundleBlockInfo>(); var entries = new List<AssetBundleDirectoryInfo>(); long at = 0; bool plain = false;
        foreach (var p in parts) { entries.Add(new AssetBundleDirectoryInfo { Name = p.name, Flags = p.flags, Offset = at, DecompressedSize = p.data.Length }); at += p.data.Length; }
        var src = new byte[batch][]; var lens = new int[batch]; var cmp = new byte[batch][]; int part = 0;
        for (int i = 0; i < batch; i++) src[i] = new byte[Block];
        while (true)
        {
            int n = 0;
            for (; n < batch; n++)
            {
                int got = 0;
                while (got < Block && part < parts.Count) { int r = parts[part].data.Read(src[n], got, Block - got); if (r == 0) { parts[part].data.Dispose(); part++; } got += r; }
                lens[n] = got; if (got == 0) break;
            }
            if (n == 0) break;
            Parallel.For(0, n, new ParallelOptions { MaxDegreeOfParallelism = jobs }, i =>
            {
                var c = LZ4ps.LZ4Codec.Encode32HC(src[i], 0, lens[i]);
                if (c.Length < lens[i])
                {
                    if (!LZ4ps.LZ4Codec.Decode32(c, 0, c.Length, lens[i]).AsSpan().SequenceEqual(src[i].AsSpan(0, lens[i]))) throw new InvalidDataException($"{output}: a block did not compress correctly");
                    cmp[i] = c;
                }
                else cmp[i] = null!;                                  // stored (also at equal size: FixBlocks.cs)
                if (c.Length == lens[i]) plain = true;
            });
            for (int i = 0; i < n; i++)
            {
                var c = cmp[i]; int len = c?.Length ?? lens[i];
                o.Write(c ?? src[i], 0, len);
                blocks.Add(new AssetBundleBlockInfo { CompressedSize = (uint)len, DecompressedSize = (uint)lens[i], Flags = (ushort)(c != null ? 3 : 0) });
            }
        }
        var im = new MemoryStream();
        new AssetBundleBlockAndDirInfo { Hash = default, BlockInfos = blocks.ToArray(), DirectoryInfos = entries }.Write(new AssetsFileWriter(im) { BigEndian = true });
        var info = im.ToArray(); var ci = plain ? Lz4.Compress(info) : LZ4ps.LZ4Codec.Encode32HC(info, 0, info.Length);
        o.Write(ci);
        Header(o.Length, (uint)ci.Length, (uint)info.Length);
    }
}
