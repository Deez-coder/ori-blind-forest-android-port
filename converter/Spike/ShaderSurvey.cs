// OriPort converter. GPL-3.0-or-later. Development tool: what the game's shaders use.
using System.Text.RegularExpressions;
using AssetsTools.NET;
using AssetsTools.NET.Extra;

partial class Program
{
    // usage: spike shadersurvey <classdata.tpk> <data dir> <out dir>   (private: writes the ShaderLab skeletons and blobs)
    static int ShaderSurvey(string tpk, string dir, string outDir)
    {
        var am = new AssetsManager(); am.LoadClassPackage(tpk);
        Directory.CreateDirectory(outDir);
        var lines = new SortedDictionary<string, int>(); var seen = new HashSet<string>(); int total = 0;
        foreach (var f in Directory.GetFiles(dir, "*", SearchOption.AllDirectories).Where(f => f.EndsWith(".assets") || Path.GetFileName(f).StartsWith("unity") || Regex.IsMatch(Path.GetFileName(f), @"^level\d+$")).OrderBy(f => f))
        {
            AssetsFileInstance inst; try { inst = am.LoadAssetsFile(f, false); am.LoadClassDatabaseFromPackage(inst.file.Metadata.UnityVersion); } catch { continue; }
            foreach (var i in inst.file.GetAssetsOfType(48))
            {
                total++;
                var b = am.GetBaseField(inst, i); string s = b["m_Script"].AsString;
                string name = Regex.Match(s, "Shader \"([^\"]+)\"").Groups[1].Value;
                string safe = Regex.Replace(Path.GetFileName(f) + "_" + i.PathId + "_" + name, @"[^\w.-]", "_");
                File.WriteAllText(Path.Combine(outDir, safe + ".txt"), s);
                var blob = b["m_SubProgramBlob"]["Array"]; byte[] raw = blob.Value?.ValueType == AssetValueType.ByteArray ? blob.AsByteArray : Array.Empty<byte>();
                int size = b["decompressedSize"].AsInt;
                File.WriteAllBytes(Path.Combine(outDir, safe + ".bin"), BitConverter.GetBytes(size).Concat(raw).ToArray());
                if (!seen.Add(s)) continue;
                foreach (var l in s.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0 && !l.StartsWith("_") && !l.StartsWith("Shader ") && !l.StartsWith("GpuProgram")))
                { string k = Regex.Match(l, @"^[^\s""{]+").Value; if (!l.StartsWith("Tags")) k = Regex.Replace(l, @"\[\w+\]", "[..]"); lines[k] = lines.GetValueOrDefault(k) + 1; }
            }
            am.UnloadAssetsFile(f);
        }
        Console.WriteLine($"{total} shaders, {seen.Count} different");
        foreach (var kv in lines.OrderByDescending(k => k.Value).Take(110)) Console.WriteLine($"{kv.Value,6} {(kv.Key.Length > 100 ? kv.Key[..100] : kv.Key)}");
        return 0;
    }
}
partial class Program
{
    // usage: spike shaderblob <classdata.tpk> <bundle> <out prefix>   (2022 shaders: the decompressed program blob per platform)
    static int ShaderBlob(string tpk, string bundle, string prefix)
    {
        var am = new AssetsManager(); am.LoadClassPackage(tpk);
        var b = am.LoadBundleFile(bundle, true); var f = am.LoadAssetsFileFromBundle(b, 0, false);
        foreach (var i in f.file.GetAssetsOfType(48))
        {
            var s = am.GetBaseField(f, i); string name = s["m_ParsedForm"]["m_Name"].AsString;
            byte[] blob = s["compressedBlob"]["Array"].AsByteArray; int p = 0;
            foreach (var plat in s["platforms"]["Array"].Children)
            {
                for (int seg = 0; seg < s["offsets"]["Array"][p]["Array"].Children.Count; seg++)
                {
                    int off = s["offsets"]["Array"][p]["Array"][seg].AsInt, cl = s["compressedLengths"]["Array"][p]["Array"][seg].AsInt, dl = s["decompressedLengths"]["Array"][p]["Array"][seg].AsInt;
                    var raw = Lz4.Decompress(blob.AsSpan(off, cl), dl);
                    if (Lz4.Decompress(Lz4.Compress(raw), dl).SequenceEqual(raw)) Console.WriteLine($"{name}: platform {plat.AsInt} segment {seg}: {cl} -> {dl} bytes; our LZ4: {Lz4.Compress(raw).Length}");
                    File.WriteAllBytes($"{prefix}{Regex.Replace(name, @"\W", "_")}-{plat.AsInt}-{seg}.bin", raw);
                }
                p++;
            }
            string D(AssetTypeValueField x, int d) => string.Join(", ", x.Children.Select(c => c.Children.Count > 0 ? $"{c.FieldName}[{D(c, d + 1)}]" : $"{c.FieldName}={c.AsString}"));
            var subs = s["m_ParsedForm"]["m_SubShaders"]["Array"][0]["m_Passes"]["Array"][0];
            foreach (var pn in new[] { "progVertex", "progFragment" }) Console.WriteLine(pn + ": " + D(subs[pn], 0));
            Console.WriteLine("names: " + D(subs["m_NameIndices"], 0) + " kw: " + D(s["m_ParsedForm"]["m_KeywordNames"], 0) + " flags " + D(s["m_ParsedForm"]["m_KeywordFlags"], 0));
            Console.WriteLine("stages: " + D(s["stageCounts"], 0));
        }
        return 0;
    }
}
partial class Program
{
    // usage: spike glsltest <dir from shadersurvey> <out dir>: translates every shader; GLSL files for a validator
    static int GlslTest(string dir, string outDir)
    {
        Directory.CreateDirectory(outDir); int ok = 0, pairs = 0; var fail = new SortedDictionary<string, (int n, string ex)>(); var uniforms = new SortedDictionary<string, int>(); var distinct = new HashSet<string>(); var index = new List<string>();
        foreach (var f in Directory.GetFiles(dir, "*.bin"))
        {
            string name = Path.GetFileNameWithoutExtension(f);
            try
            {
                var sl = new ShaderLab(File.ReadAllText(Path.ChangeExtension(f, ".txt"))); var raw = File.ReadAllBytes(f);
                var progs = ShaderProgram.Read(Lz4.Decompress(raw.AsSpan(4), BitConverter.ToInt32(raw)));
                int made = 0;
                foreach (var v in ShaderVariants(sl, progs).Values.SelectMany(x => x))
                {
                    made++; pairs++;
                    foreach (Match m in Regex.Matches(v.Glsl, @"uniform \w+ \w+ (\w+)")) if (!m.Groups[1].Value.StartsWith("_") || m.Groups[1].Value is "_ProjectionParams" or "_ScreenParams" or "_ZBufferParams" or "_CameraDepthTexture") uniforms[m.Groups[1].Value] = uniforms.GetValueOrDefault(m.Groups[1].Value) + 1;
                    if (v.Glsl.Contains("gl_FragCoord")) uniforms["(gl_FragCoord) " + name] = 1;
                    if (!distinct.Add(v.Glsl)) continue;
                    string V(string d) { int a = v.Glsl.IndexOf("#ifdef " + d) + 8 + d.Length; return v.Glsl[a..v.Glsl.IndexOf("#endif", a)]; }
                    string at = Path.Combine(outDir, $"{distinct.Count:00000}");
                    File.WriteAllText(at + ".vert", V("VERTEX")); File.WriteAllText(at + ".frag", V("FRAGMENT")); index.Add($"{distinct.Count:00000} {name}");
                }
                if (made == 0) throw new ShaderException("no programs");
                ok++;
            }
            catch (Exception e) { string k = e is ShaderException s ? s.Message : e.ToString().Split('\n')[0]; var o = fail.GetValueOrDefault(k); fail[k] = (o.n + 1, o.ex ?? name); }
        }
        File.WriteAllLines(Path.Combine(outDir, "index.txt"), index);
        Console.WriteLine($"{ok} shaders translated, {pairs} program pairs ({distinct.Count} different)");
        foreach (var kv in fail) Console.WriteLine($"  failed {kv.Value.n}x {kv.Key} (e.g. {kv.Value.ex})");
        foreach (var kv in uniforms) Console.WriteLine($"  uniform {kv.Key} {kv.Value}");
        return 0;
    }
}
