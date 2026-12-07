// OriPort Builder. GPL-3.0-or-later.
//
// Unity 2022 no longer has the legacy particle classes. On import it drops components of class
// 15 (EllipsoidParticleEmitter), 12 (ParticleAnimator) and 26 (ParticleRenderer), so they must be
// rewritten before Unity opens the project. This step turns each into a MonoBehaviour (class 114)
// pointing at OriPort's compatibility scripts (unity/Assets/OriPort/Compat/LegacyParticles), keeps
// the object's fileID so every reference stays valid, and renames the fields to the scripts' names.
//
// Works on the text YAML that AssetRipper writes (Unity 5 layout, components keyed by class ID).
using System.Text;
using System.Text.RegularExpressions;

namespace OriPort.Builder;

public static class LegacyParticleConverter
{
    // GUIDs fixed in the scripts' .meta files.
    const string EmitterGuid = "0f1e0a5e00000000000000000000a001";
    const string AnimatorGuid = "0f1e0a5e00000000000000000000a002";
    const string RendererGuid = "0f1e0a5e00000000000000000000a003";

    const string ColliderGuid = "0f1e0a5e00000000000000000000a006";
    const string GuiTextGuid = "0f1e0a5e00000000000000000000a007";
    const string GuiTextureGuid = "0f1e0a5e00000000000000000000a008";

    static readonly Regex Header = new(@"^--- !u!(\d+) &(-?\d+)(.*)$");
    static readonly Regex ComponentEntry = new(@"^(\s*- )(15|12|26|76|131|132)(: \{fileID: -?\d+\})");
    static readonly int[] ConvertedClasses = { 15, 12, 26, 76, 131, 132 };

    // Classes whose legacy field names already match the stand-in scripts: kept as they are.
    static readonly Dictionary<int, (string Guid, string[] Keys)> SameNameClasses = new()
    {
        [76] = (ColliderGuid, new[] { "m_BounceFactor", "m_CollisionEnergyLoss", "m_CollidesWith",
                                      "m_SendCollisionMessage", "m_MinKillVelocity" }),
        [132] = (GuiTextGuid, new[] { "m_Text", "m_Anchor", "m_Alignment", "m_PixelOffset", "m_LineSpacing",
                                      "m_TabSize", "m_Font", "m_Material", "m_FontSize", "m_FontStyle",
                                      "m_Color", "m_RichText" }),
        [131] = (GuiTextureGuid, new[] { "m_Texture", "m_Color", "m_PixelInset", "m_LeftBorder",
                                         "m_RightBorder", "m_TopBorder", "m_BottomBorder" }),
    };

    // Header fields every component keeps as they are.
    static readonly string[] CommonKeys =
        { "m_ObjectHideFlags", "m_PrefabParentObject", "m_PrefabInternal", "m_GameObject" };

    static readonly Dictionary<string, string> EmitterKeys = new()
    {
        ["m_Enabled"] = "m_Enabled",
        ["m_Emit"] = "m_Emit",
        ["minSize"] = "m_MinSize",
        ["maxSize"] = "m_MaxSize",
        ["minEnergy"] = "m_MinEnergy",
        ["maxEnergy"] = "m_MaxEnergy",
        ["minEmission"] = "m_MinEmission",
        ["maxEmission"] = "m_MaxEmission",
        ["worldVelocity"] = "m_WorldVelocity",
        ["localVelocity"] = "m_LocalVelocity",
        ["rndVelocity"] = "m_RndVelocity",
        ["emitterVelocityScale"] = "m_EmitterVelocityScale",
        ["tangentVelocity"] = "m_TangentVelocity",
        ["angularVelocity"] = "m_AngularVelocity",
        ["rndAngularVelocity"] = "m_RndAngularVelocity",
        ["rndRotation"] = "m_RndRotation",
        ["Simulate in Worldspace?"] = "m_UseWorldSpace",
        ["m_OneShot"] = "m_OneShot",
        ["m_Ellipsoid"] = "m_Ellipsoid",
        ["m_MinEmitterRange"] = "m_MinEmitterRange",
    };

    static readonly Dictionary<string, string> AnimatorKeys = new()
    {
        ["Does Animate Color?"] = "m_DoesAnimateColor",
        ["worldRotationAxis"] = "m_WorldRotationAxis",
        ["localRotationAxis"] = "m_LocalRotationAxis",
        ["sizeGrow"] = "m_SizeGrow",
        ["rndForce"] = "m_RndForce",
        ["force"] = "m_Force",
        ["damping"] = "m_Damping",
        ["stopSimulation"] = "m_StopSimulation",
        ["autodestruct"] = "m_Autodestruct",
    };

    static readonly Dictionary<string, string> RendererKeys = new()
    {
        ["m_Enabled"] = "m_Enabled",
        ["m_SortingLayerID"] = "m_SortingLayerID",
        ["m_SortingOrder"] = "m_SortingOrder",
        ["m_StretchParticles"] = "m_StretchParticles",
        ["m_LengthScale"] = "m_LengthScale",
        ["m_VelocityScale"] = "m_VelocityScale",
        ["m_CameraVelocityScale"] = "m_CameraVelocityScale",
        ["m_MaxParticleSize"] = "m_MaxParticleSize",
    };

    static readonly Dictionary<string, string> UvAnimationKeys = new()
    {
        ["x Tile"] = "m_UVAnimationXTile",
        ["y Tile"] = "m_UVAnimationYTile",
        ["cycles"] = "m_UVAnimationCycles",
    };

    public sealed class Stats
    {
        public int Files, ChangedFiles, Emitters, Animators, Renderers, Colliders, GuiTexts, GuiTextures, DroppedKeys;
    }

    static List<string> ConvertSameNames(IList<string> doc, Match header, int classId, Stats stats)
    {
        if (classId == 76) stats.Colliders++;
        else if (classId == 132) stats.GuiTexts++;
        else stats.GuiTextures++;
        var (guid, keys) = SameNameClasses[classId];
        var body = ParseBody(doc);
        var o = NewMonoBehaviour(header, body, guid, hasEnabled: classId != 76);
        CopyMapped(o, body, keys.ToDictionary(k => k, k => k), stats);
        return o;
    }

    public static int Run(string assetsDir, bool dryRun)
    {
        if (!Directory.Exists(assetsDir)) throw new DirectoryNotFoundException(assetsDir);
        var stats = new Stats();
        var files = Directory.EnumerateFiles(assetsDir, "*.*", SearchOption.AllDirectories)
            .Where(f => f.EndsWith(".unity", StringComparison.OrdinalIgnoreCase)
                     || f.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase));
        foreach (var file in files)
        {
            stats.Files++;
            string text = File.ReadAllText(file);
            if (!ConvertedClasses.Any(c => text.Contains($"\n--- !u!{c} ")))
                continue;
            string converted = ConvertText(text, stats);
            if (converted == text) continue;
            stats.ChangedFiles++;
            if (!dryRun) File.WriteAllText(file, converted, new UTF8Encoding(false));
        }
        Console.WriteLine($"files scanned {stats.Files}, changed {stats.ChangedFiles}; emitters {stats.Emitters}, " +
                          $"animators {stats.Animators}, renderers {stats.Renderers}, colliders {stats.Colliders}, " +
                          $"GUITexts {stats.GuiTexts}, GUITextures {stats.GuiTextures}; dropped keys {stats.DroppedKeys}" +
                          (dryRun ? " (dry run, nothing written)" : ""));
        return 0;
    }

    public static string ConvertText(string text, Stats stats)
    {
        string nl = text.Contains("\r\n") ? "\r\n" : "\n";
        var lines = text.Split(nl);
        var output = new StringBuilder(text.Length + 4096);
        int i = 0;

        // Preamble (%YAML / %TAG lines) up to the first document.
        while (i < lines.Length && !lines[i].StartsWith("--- !u!"))
        {
            Append(output, lines[i], nl, i == lines.Length - 1);
            i++;
        }

        while (i < lines.Length)
        {
            int start = i++;
            while (i < lines.Length && !lines[i].StartsWith("--- !u!")) i++;
            var doc = new ArraySegment<string>(lines, start, i - start);
            var m = Header.Match(doc[0]);
            int classId = m.Success ? int.Parse(m.Groups[1].Value) : -1;

            IEnumerable<string> result = classId switch
            {
                15 => ConvertEmitter(doc, m, stats),
                12 => ConvertAnimator(doc, m, stats),
                26 => ConvertRenderer(doc, m, stats),
                76 or 131 or 132 => ConvertSameNames(doc, m, classId, stats),
                1 => FixComponentList(doc),
                _ => doc,
            };
            foreach (var line in result) Append(output, line, nl, false);
        }

        // Keep the original ending (with or without a final newline).
        string s = output.ToString();
        if (!text.EndsWith(nl) && s.EndsWith(nl)) s = s[..^nl.Length];
        return s;
    }

    static void Append(StringBuilder sb, string line, string nl, bool last)
    {
        sb.Append(line);
        if (!last) sb.Append(nl);
    }

    // GameObject m_Component entries are keyed by class ID in the Unity 5 layout.
    static IEnumerable<string> FixComponentList(IList<string> doc)
    {
        foreach (var line in doc)
        {
            var m = ComponentEntry.Match(line);
            yield return m.Success ? ComponentEntry.Replace(line, "${1}114${3}") : line;
        }
    }

    // ---- Shared parsing ----

    // Top-level body entries of a document: key, inline value, and any more-indented lines under it.
    sealed record Entry(string Key, string Value, List<string> Children);

    static List<Entry> ParseBody(IList<string> doc)
    {
        var entries = new List<Entry>();
        // doc[0] = header, doc[1] = "ClassName:", body lines are indented by two spaces.
        for (int i = 2; i < doc.Count; i++)
        {
            string line = doc[i];
            if (line.Length == 0) continue;
            if (line.StartsWith("  - ") && entries.Count > 0)
            {
                entries[^1].Children.Add(line);       // list item under the previous key
                continue;
            }
            if (line.StartsWith("    ") && entries.Count > 0)
            {
                entries[^1].Children.Add(line);       // nested mapping under the previous key
                continue;
            }
            int colon = line.IndexOf(':', 2);
            // Keys may contain spaces and '?' ("Simulate in Worldspace?"); the separator is ": " or a line-ending ':'.
            int sep = line.IndexOf(": ", 2, StringComparison.Ordinal);
            if (sep < 0 && line.EndsWith(':')) sep = line.Length - 1;
            if (sep < 0) sep = colon;
            if (sep < 0) continue;
            string key = line[2..sep];
            string value = sep + 2 <= line.Length ? line[Math.Min(sep + 2, line.Length)..] : "";
            entries.Add(new Entry(key, value, new List<string>()));
        }
        return entries;
    }

    static List<string> NewMonoBehaviour(Match header, List<Entry> body, string guid, bool hasEnabled)
    {
        var o = new List<string>
        {
            $"--- !u!114 &{header.Groups[2].Value}{header.Groups[3].Value}",
            "MonoBehaviour:",
        };
        foreach (var k in CommonKeys)
        {
            var e = body.FirstOrDefault(x => x.Key == k);
            if (e != null) o.Add($"  {k}: {e.Value}");
        }
        string enabled = hasEnabled ? body.FirstOrDefault(x => x.Key == "m_Enabled")?.Value ?? "1" : "1";
        o.Add($"  m_Enabled: {enabled}");
        o.Add("  m_EditorHideFlags: 0");
        o.Add($"  m_Script: {{fileID: 11500000, guid: {guid}, type: 3}}");
        o.Add("  m_Name: ");
        o.Add("  m_EditorClassIdentifier: ");
        return o;
    }

    static void CopyMapped(List<string> o, List<Entry> body, Dictionary<string, string> map, Stats stats,
                           params string[] handledElsewhere)
    {
        foreach (var e in body)
        {
            if (CommonKeys.Contains(e.Key) || e.Key == "m_Enabled" || e.Key == "serializedVersion") continue;
            if (handledElsewhere.Any(h => e.Key.StartsWith(h, StringComparison.Ordinal))) continue;
            if (!map.TryGetValue(e.Key, out var name)) { stats.DroppedKeys++; continue; }
            o.Add($"  {name}: {e.Value}");
            o.AddRange(e.Children);
        }
    }

    // ---- Per-class conversion ----

    static List<string> ConvertEmitter(IList<string> doc, Match header, Stats stats)
    {
        stats.Emitters++;
        var body = ParseBody(doc);
        var o = NewMonoBehaviour(header, body, EmitterGuid, hasEnabled: true);
        CopyMapped(o, body, EmitterKeys, stats);
        return o;
    }

    static List<string> ConvertAnimator(IList<string> doc, Match header, Stats stats)
    {
        stats.Animators++;
        var body = ParseBody(doc);
        var o = NewMonoBehaviour(header, body, AnimatorGuid, hasEnabled: false);
        CopyMapped(o, body, AnimatorKeys, stats, "colorAnimation[");

        // colorAnimation[0..4] → one Color32 array (each entry keeps "serializedVersion: 2 / rgba: N").
        var colours = body.Where(e => e.Key.StartsWith("colorAnimation[", StringComparison.Ordinal))
                          .OrderBy(e => int.Parse(e.Key["colorAnimation[".Length..^1]))
                          .ToList();
        if (colours.Count > 0)
        {
            o.Add("  m_ColorAnimation:");
            foreach (var c in colours)
            {
                string rgba = c.Children.Select(l => l.Trim())
                                        .FirstOrDefault(l => l.StartsWith("rgba:"))?["rgba:".Length..].Trim() ?? "4294967295";
                o.Add("  - serializedVersion: 2");
                o.Add($"    rgba: {rgba}");
            }
        }
        return o;
    }

    static List<string> ConvertRenderer(IList<string> doc, Match header, Stats stats)
    {
        stats.Renderers++;
        var body = ParseBody(doc);
        var o = NewMonoBehaviour(header, body, RendererGuid, hasEnabled: true);
        CopyMapped(o, body, RendererKeys, stats, "m_Materials", "UV Animation");

        var mats = body.FirstOrDefault(e => e.Key == "m_Materials");
        if (mats != null)
        {
            o.Add($"  m_Materials: {mats.Value}".TrimEnd());
            o.AddRange(mats.Children);
        }

        var uv = body.FirstOrDefault(e => e.Key == "UV Animation");
        if (uv != null)
        {
            foreach (var child in uv.Children)
            {
                string t = child.Trim();
                int sep = t.IndexOf(": ", StringComparison.Ordinal);
                if (sep < 0) continue;
                if (UvAnimationKeys.TryGetValue(t[..sep], out var name)) o.Add($"  {name}: {t[(sep + 2)..]}");
            }
        }
        return o;
    }
}
