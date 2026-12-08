// OriPort Builder. GPL-3.0-or-later.
// fix-bool-lists: AssetRipper (2.0) writes serialized List<bool> / bool[] fields in the compact hex form Unity
// uses for byte arrays ("LoopsToPlay: 0001"). Unity 2022 doesn't read that back as bools, so the list loads
// short and the game indexes past its end (SoundCompositionPlayer, the dynamic music: ArgumentOutOfRange).
// This step finds the bool list/array fields declared in the game scripts and rewrites their hex values in
// .asset/.prefab/.unity files as normal YAML lists ("- 0" / "- 1" per byte).
using System.Text;
using System.Text.RegularExpressions;

namespace OriPort.Builder;

public static class BoolListFixer
{
    public static int Run(string assets, bool dryRun)
    {
        var scripts = Path.Combine(assets, "Scripts");
        if (!Directory.Exists(scripts)) throw new Exception($"not found: {scripts}");

        // Field names declared as List<bool> or bool[] (static fields aren't serialized; skip them).
        var decl = new Regex(@"^\s*(?:\[[^\]]*\]\s*)*(public|private|protected|internal)?\s*(?!static)(?:readonly\s+)?(?:List<bool>|bool\[\])\s+(\w+)\s*[;=]", RegexOptions.Multiline);
        var names = new SortedSet<string>();
        foreach (var cs in Directory.EnumerateFiles(scripts, "*.cs", SearchOption.AllDirectories))
            foreach (Match m in decl.Matches(File.ReadAllText(cs)))
                names.Add(m.Groups[2].Value);
        Console.WriteLine($"bool list fields: {string.Join(", ", names)}");
        if (names.Count == 0) return 0;

        var field = new Regex(@"^(?<ind>[ \t]*(?:- )?)(?<name>" + string.Join("|", names) + @"): (?<hex>(?:[0-9a-fA-F]{2})+)[ \t]*\r?$", RegexOptions.Multiline);
        int files = 0, fields = 0;
        foreach (var path in Directory.EnumerateFiles(assets, "*.*", SearchOption.AllDirectories))
        {
            var ext = Path.GetExtension(path);
            if (ext != ".asset" && ext != ".prefab" && ext != ".unity") continue;
            var text = File.ReadAllText(path);
            if (!field.IsMatch(text)) continue;
            int n = 0;
            var fixedText = field.Replace(text, m =>
            {
                n++;
                string ind = m.Groups["ind"].Value;
                // Items sit at the field's own indent ("- " of a list item counts as indent for its fields).
                string itemIndent = new string(' ', ind.Length);
                string nl = m.Value.EndsWith("\r") ? "\r\n" : "\n";
                var sb = new StringBuilder();
                sb.Append(ind).Append(m.Groups["name"].Value).Append(':');
                string hex = m.Groups["hex"].Value;
                for (int i = 0; i < hex.Length; i += 2)
                    sb.Append(nl).Append(itemIndent).Append("- ").Append(Convert.ToInt32(hex.Substring(i, 2), 16) != 0 ? 1 : 0);
                if (m.Value.EndsWith("\r")) sb.Append('\r');
                return sb.ToString();
            });
            files++; fields += n;
            Console.WriteLine($"{(dryRun ? "would fix" : "fixed")} {n} field(s) in {Path.GetRelativePath(assets, path)}");
            if (!dryRun) File.WriteAllText(path, fixedText);
        }
        Console.WriteLine($"{(dryRun ? "would fix" : "fixed")} {fields} field(s) in {files} file(s)");
        return 0;
    }
}
