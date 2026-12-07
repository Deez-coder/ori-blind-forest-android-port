// OriPort platform layer. GPL-3.0-or-later.
// Reads the launcher's settings files (the launcher kit's Ini format: "key = value" lines, ';' comments, keys
// without regard to case; a missing key means the default both sides agree on).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

public sealed class OriPortSettings
{
    readonly Dictionary<string, string> m_Values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

    public static OriPortSettings Load(string fileName)
    {
        var s = new OriPortSettings();
        string dir = OriPortPaths.ConfigDir;
        if (dir == null) return s;
        string path = Path.Combine(dir, fileName);
        if (!File.Exists(path)) return s;
        foreach (var raw in File.ReadAllLines(path))
        {
            string line = raw;
            int c = line.IndexOf(';');
            if (c >= 0) line = line.Substring(0, c);
            int eq = line.IndexOf('=');
            if (eq <= 0) continue;
            string key = line.Substring(0, eq).Trim();
            string value = line.Substring(eq + 1).Trim();
            if (key.Length > 0) s.m_Values[key] = value;
        }
        return s;
    }

    public string Get(string key, string fallback) => m_Values.TryGetValue(key, out var v) && v.Length > 0 ? v : fallback;

    public float GetFloat(string key, float fallback) =>
        float.TryParse(Get(key, null), NumberStyles.Float, CultureInfo.InvariantCulture, out var f) ? f : fallback;

    public bool GetOn(string key, bool fallback)
    {
        string v = Get(key, null);
        if (v == null) return fallback;
        return v.Equals("on", StringComparison.OrdinalIgnoreCase) || v == "1" || v.Equals("true", StringComparison.OrdinalIgnoreCase);
    }
}
