// OriPort Builder. GPL-3.0-or-later.
//
// Some exported prefabs contain two different objects with the same local file ID (e.g. in optionsScreen.prefab a
// GameObject "iconRenderer" and a GameObject "keyboardLayout" are both &195478). Unity 2022 refuses to load such a
// file ("File has multiple objects with same identifiers"), so the options, inventory, skill tree and map screens
// were missing. This step gives every extra copy a fresh ID and points each reference at the object it meant:
//   1. back-links: a reference X -> id goes to the candidate that references X too (GameObject <-> component,
//      Transform father <-> children);
//   2. otherwise the candidate nearest to X in the Transform hierarchy (deepest common ancestor);
//   3. otherwise the first one (reported).
// References from other files can't be told apart; they keep pointing at the first copy (reported).
using System.Text;
using System.Text.RegularExpressions;

namespace OriPort.Builder;

public static class DuplicateIdFixer
{
    static readonly Regex Header = new(@"^--- !u!(\d+) &(-?\d+)(.*)$", RegexOptions.Multiline);
    static readonly Regex LocalRef = new(@"\{fileID: (-?\d+)\}");
    static readonly Regex FatherRe = new(@"^\s+m_Father: \{fileID: (-?\d+)\}", RegexOptions.Multiline);
    static readonly Regex OwnerRe = new(@"^\s+m_GameObject: \{fileID: (-?\d+)\}", RegexOptions.Multiline);

    sealed class Doc
    {
        public int Index, ClassId;
        public long Id, NewId;
        public string HeaderRest = "", Body = "";
        public List<long> Refs = new();          // local refs in order of appearance
        public long[] Resolved = Array.Empty<long>();  // per ref: the NewId it should point to (0 = unchanged)
    }

    public static int Run(string assetsDir, bool dryRun)
    {
        int files = 0, fixedIds = 0, guessed = 0;
        foreach (var file in Directory.EnumerateFiles(assetsDir, "*.*", SearchOption.AllDirectories)
                                      .Where(f => f.EndsWith(".prefab") || f.EndsWith(".unity")))
        {
            string text = File.ReadAllText(file);
            var heads = Header.Matches(text);
            if (heads.Count < 2) continue;
            var seen = new HashSet<long>(); bool dup = false;
            foreach (Match h in heads) if (!seen.Add(long.Parse(h.Groups[2].Value))) { dup = true; break; }
            if (!dup) continue;

            ScriptNames ??= LoadScriptNames(assetsDir);
            var (newText, nIds, nGuess, notes) = Fix(text, heads);
            files++; fixedIds += nIds; guessed += nGuess;
            Console.WriteLine($"{(dryRun ? "would fix" : "fixed")}  {Path.GetRelativePath(assetsDir, file)}: {nIds} duplicate IDs renumbered, {nGuess} references placed by guess");
            foreach (var n in notes) Console.WriteLine("           " + n);
            if (!dryRun) File.WriteAllText(file, newText);
        }
        Console.WriteLine($"files with duplicate IDs: {files}, IDs renumbered: {fixedIds}, guessed references: {guessed}");
        return 0;
    }

    static (string, int, int, List<string>) Fix(string text, MatchCollection heads)
    {
        var notes = new List<string>();
        string preamble = text[..heads[0].Index];
        var docs = new List<Doc>();
        for (int i = 0; i < heads.Count; i++)
        {
            var h = heads[i];
            int end = i + 1 < heads.Count ? heads[i + 1].Index : text.Length;
            var d = new Doc
            {
                Index = i, ClassId = int.Parse(h.Groups[1].Value), Id = long.Parse(h.Groups[2].Value),
                HeaderRest = h.Groups[3].Value, Body = text.Substring(h.Index + h.Length, end - h.Index - h.Length),
            };
            d.Refs = LocalRef.Matches(d.Body).Select(m => long.Parse(m.Groups[1].Value)).ToList();
            d.Resolved = new long[d.Refs.Count];
            docs.Add(d);
        }

        // New IDs for every copy after the first.
        long next = docs.Max(d => d.Id) + 1;
        var byId = docs.GroupBy(d => d.Id).ToDictionary(g => g.Key, g => g.ToList());
        int renumbered = 0;
        foreach (var g in byId.Values)
        {
            g[0].NewId = g[0].Id;
            for (int k = 1; k < g.Count; k++) { g[k].NewId = next++; renumbered++; }
        }
        foreach (var d in docs) if (d.NewId == 0) d.NewId = d.Id;

        // Pass 1: back-links.
        for (int pass = 0; pass < 2; pass++)
            foreach (var d in docs)
                for (int r = 0; r < d.Refs.Count; r++)
                {
                    if (d.Resolved[r] != 0 || !byId.TryGetValue(d.Refs[r], out var cands) || cands.Count < 2) continue;
                    var back = cands.Where(c => c.Refs.Contains(d.Id)).ToList();
                    if (back.Count > 1 && byId[d.Id].Count > 1)
                        back = back.Where(c => RefsResolvedTo(c, d)).ToList();   // d's own ID is shared too
                    if (back.Count == 1) { d.Resolved[r] = back[0].NewId; continue; }
                    // The same ID listed several times by one object whose copies all link back (e.g. two child
                    // Transforms with the same ID under one parent): the k-th mention is the k-th copy.
                    var mentions = Enumerable.Range(0, d.Refs.Count).Where(i => d.Refs[i] == d.Refs[r]).ToList();
                    if (back.Count == cands.Count && mentions.Count == cands.Count)
                        for (int k = 0; k < mentions.Count; k++) d.Resolved[mentions[k]] = cands[k].NewId;
                }

        // Pass 1b: the field's name vs the candidates' types (a "MenuItem" field takes the menu-item script, not a
        // text renderer that happens to share the ID).
        foreach (var d in docs)
            for (int r = 0; r < d.Refs.Count; r++)
            {
                if (d.Resolved[r] != 0 || !byId.TryGetValue(d.Refs[r], out var cands) || cands.Count < 2) continue;
                string field = FieldNameOfRef(d, r).ToLowerInvariant().TrimStart('m', '_');
                if (field.Length < 3) continue;
                var match = cands.Where(c => { string t = TypeName(c).ToLowerInvariant(); return t.Length > 0 && (t.Contains(field.TrimEnd('s')) || field.Contains(t)); }).ToList();
                if (match.Count == 1) d.Resolved[r] = match[0].NewId;
            }

        // Pass 2: hierarchy proximity, using what pass 1 resolved.
        var byNew = docs.ToDictionary(d => d.NewId);
        int guessedRefs = 0;
        foreach (var d in docs)
            for (int r = 0; r < d.Refs.Count; r++)
            {
                if (d.Resolved[r] != 0 || !byId.TryGetValue(d.Refs[r], out var cands) || cands.Count < 2) continue;
                var mine = Ancestors(d, byId, byNew);
                Doc best = cands[0]; int bestDepth = -1; bool tie = false;
                foreach (var c in cands)
                {
                    var theirs = Ancestors(c, byId, byNew);
                    int common = 0;
                    while (common < mine.Count && common < theirs.Count && mine[mine.Count - 1 - common] == theirs[theirs.Count - 1 - common]) common++;
                    if (common > bestDepth) { best = c; bestDepth = common; tie = false; }
                    else if (common == bestDepth) tie = true;
                }
                d.Resolved[r] = best.NewId;
                if (tie) { guessedRefs++; notes.Add($"guess: &{d.Id} ({d.ClassId}) -> {d.Refs[r]} (tie, took the first)"); }
            }

        var sb = new StringBuilder(preamble);
        foreach (var d in docs)
        {
            sb.Append("--- !u!").Append(d.ClassId).Append(" &").Append(d.NewId).Append(d.HeaderRest);
            int r = 0;
            sb.Append(LocalRef.Replace(d.Body, m =>
            {
                long target = d.Resolved[r++];
                return target != 0 ? $"{{fileID: {target}}}" : m.Value;
            }));
        }
        return (sb.ToString(), renumbered, guessedRefs, notes);
    }

    // The YAML key a reference belongs to: "Field: {fileID: n}" or, for list items, the nearest "Field:" above.
    static string FieldNameOfRef(Doc d, int r)
    {
        var m = LocalRef.Matches(d.Body)[r];
        int lineStart = d.Body.LastIndexOf('\n', Math.Max(0, m.Index - 1)) + 1;
        string line = d.Body[lineStart..m.Index];
        var key = Regex.Match(line, @"(\w+):\s*$");
        if (key.Success) return key.Groups[1].Value;
        foreach (var prev in d.Body[..lineStart].Split('\n').Reverse())
        {
            var k = Regex.Match(prev, @"^\s*-?\s*(\w+):\s*(\{.*)?$");
            if (k.Success && !prev.TrimStart().StartsWith("- {")) return k.Groups[1].Value;
        }
        return "";
    }

    static readonly Dictionary<int, string> UnityClassNames = new()
    {
        [1] = "GameObject", [4] = "Transform", [224] = "RectTransform", [23] = "MeshRenderer", [33] = "MeshFilter",
        [20] = "Camera", [82] = "AudioSource", [95] = "Animator", [111] = "Animation", [198] = "ParticleSystem",
        [65] = "BoxCollider", [61] = "BoxCollider2D", [58] = "CircleCollider2D", [50] = "Rigidbody2D", [54] = "Rigidbody",
    };

    public static Dictionary<string, string>? ScriptNames;   // script GUID -> class name, set by Run

    static string TypeName(Doc c)
    {
        if (c.ClassId != 114) return UnityClassNames.GetValueOrDefault(c.ClassId, "");
        var g = Regex.Match(c.Body, @"m_Script: \{fileID: \d+, guid: ([0-9a-f]{32})");
        return g.Success && ScriptNames != null && ScriptNames.TryGetValue(g.Groups[1].Value, out var n) ? n : "";
    }

    static Dictionary<string, string> LoadScriptNames(string assetsDir)
    {
        var map = new Dictionary<string, string>();
        foreach (var meta in Directory.EnumerateFiles(assetsDir, "*.cs.meta", SearchOption.AllDirectories))
        {
            foreach (var line in File.ReadLines(meta).Take(3))
                if (line.StartsWith("guid: ")) { map[line[6..].Trim()] = Path.GetFileName(meta)[..^8]; break; }
        }
        return map;
    }

    static bool RefsResolvedTo(Doc c, Doc d)
    {
        for (int i = 0; i < c.Refs.Count; i++) if (c.Refs[i] == d.Id && (c.Resolved[i] == 0 || c.Resolved[i] == d.NewId)) return true;
        return false;
    }

    // Chain of Transform docs from this object up to the root (as NewIds), via its GameObject and m_Father.
    static List<long> Ancestors(Doc d, Dictionary<long, List<Doc>> byId, Dictionary<long, Doc> byNew)
    {
        var chain = new List<long>();
        Doc? t = TransformOf(d, byNew);
        var guard = new HashSet<long>();
        while (t != null && guard.Add(t.NewId))
        {
            chain.Add(t.NewId);
            var fm = FatherRe.Match(t.Body);
            if (!fm.Success) break;
            long father = Resolve(t, fm, byId);
            if (father == 0 || !byNew.TryGetValue(father, out t)) break;
        }
        return chain;
    }

    static Doc? TransformOf(Doc d, Dictionary<long, Doc> byNew)
    {
        if (d.ClassId == 4 || d.ClassId == 224) return d;
        Doc? go = d.ClassId == 1 ? d : null;
        if (go == null)
        {
            var om = OwnerRe.Match(d.Body);
            if (om.Success) { long o = ResolvedAt(d, om); if (o != 0) byNew.TryGetValue(o, out go); }
        }
        if (go == null) return null;
        for (int i = 0; i < go.Refs.Count; i++)
        {
            long id = go.Resolved[i] != 0 ? go.Resolved[i] : go.Refs[i];
            if (byNew.TryGetValue(id, out var c) && (c.ClassId == 4 || c.ClassId == 224)) return c;
        }
        return null;
    }

    static long Resolve(Doc d, Match m, Dictionary<long, List<Doc>> byId)
    {
        long id = ResolvedAt(d, m);
        return id;
    }

    // The resolved target of the local reference that starts inside match m of d.Body.
    static long ResolvedAt(Doc d, Match m)
    {
        int idx = 0;
        foreach (Match r in LocalRef.Matches(d.Body))
        {
            if (r.Index >= m.Index && r.Index < m.Index + m.Length)
                return d.Resolved[idx] != 0 ? d.Resolved[idx] : d.Refs[idx];
            idx++;
        }
        return 0;
    }
}
