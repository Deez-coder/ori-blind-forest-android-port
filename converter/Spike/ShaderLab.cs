// OriPort converter. GPL-3.0-or-later. Parses the compiled ShaderLab text of Unity 5.3 shaders.
using System.Globalization;
using System.Text.RegularExpressions;

sealed class ShaderLab
{
    public sealed record Prop(string Name, string Label, string[] Attributes, string Type, float[] Values, string Texture);
    public sealed class Pass
    {
        public readonly Dictionary<string, string> Tags = new();
        public readonly List<(string cmd, string args)> State = new();
        public string Name = "";
        public readonly List<int> Vertex = new(), Fragment = new();      // GpuProgramIndex of the d3d11 programs
    }
    public sealed class Sub
    {
        public readonly Dictionary<string, string> Tags = new();
        public int Lod;
        public readonly List<Pass> Passes = new();
    }

    public readonly string Name;
    public readonly List<Prop> Props = new();
    public readonly List<Sub> Subs = new();

    static float F(string s) => float.TryParse(s.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var f) ? f : 0;

    static void ReadTags(string l, Dictionary<string, string> to)
    {
        foreach (Match m in Regex.Matches(l, "\"([^\"]+)\"\\s*=\\s*\"([^\"]*)\"")) to[m.Groups[1].Value] = m.Groups[2].Value;
    }

    public ShaderLab(string text)
    {
        Name = Regex.Match(text, "Shader \"([^\"]+)\"").Groups[1].Value;
        var stack = new Stack<string>(); Sub? sub = null; Pass? pass = null; string api = "";
        foreach (var raw in text.Split('\n'))
        {
            string l = raw.Trim();
            if (l.Length == 0 || l.StartsWith("//")) continue;
            if (l == "}")
            {
                if (stack.Count > 0) switch (stack.Pop()) { case "Pass": pass = null; break; case "SubShader": sub = null; break; }
                continue;
            }
            string where = stack.Count > 0 ? stack.Peek() : "";
            if (where == "Properties") { ReadProp(l); continue; }
            if (where == "SubProgram")
            {
                var g = Regex.Match(l, @"^GpuProgramIndex (\d+)");
                if (g.Success && api == "d3d11" && pass != null)
                {
                    string kind = stack.ElementAt(1);
                    if (kind == "vp") pass.Vertex.Add(int.Parse(g.Groups[1].Value));
                    else if (kind == "fp") pass.Fragment.Add(int.Parse(g.Groups[1].Value));
                }
                continue;
            }
            if (l.StartsWith("Properties")) { stack.Push("Properties"); continue; }
            if (l.StartsWith("Shader \"")) { stack.Push("Shader"); continue; }
            if (l.StartsWith("SubShader")) { stack.Push("SubShader"); Subs.Add(sub = new Sub()); continue; }
            if (Regex.IsMatch(l, @"^Pass\s*\{")) { stack.Push("Pass"); pass = new Pass(); sub?.Passes.Add(pass); continue; }
            if (Regex.IsMatch(l, @"^Stencil\s*\{")) { stack.Push("Stencil"); continue; }
            if (l.StartsWith("Program \"")) { stack.Push(l.Contains("\"vp\"") ? "vp" : l.Contains("\"fp\"") ? "fp" : "xp"); continue; }
            if (l.StartsWith("SubProgram \"")) { api = Regex.Match(l, "\"([^\"]*)\"").Groups[1].Value.Trim(); stack.Push("SubProgram"); continue; }
            if (l.StartsWith("Tags")) { if (pass != null) ReadTags(l, pass.Tags); else if (sub != null) ReadTags(l, sub.Tags); continue; }
            if (l.EndsWith("{")) { stack.Push(l); continue; }       // unknown block
            var m = Regex.Match(l, @"^(\w+)\s*(.*)$");
            if (!m.Success) continue;
            string cmd = m.Groups[1].Value, args = m.Groups[2].Value.Trim();
            if (pass != null)
            {
                if (cmd == "Name") pass.Name = args.Trim('"');
                else pass.State.Add(((where == "Stencil" ? "Stencil." : "") + cmd, args));
            }
            else if (sub != null && cmd == "LOD") sub.Lod = (int)F(args);
        }
    }

    void ReadProp(string l)
    {
        var m = Regex.Match(l, @"^((?:\[[^\]]*\]\s*)*)(\w+)\s*\(""([^""]*)"",\s*(\w+)\s*(?:\(([^)]*)\))?\s*\)\s*=\s*(.*)$");
        if (!m.Success) return;
        var attrs = Regex.Matches(m.Groups[1].Value, @"\[([^\]]*)\]").Select(x => x.Groups[1].Value).ToArray();
        string type = m.Groups[4].Value, v = m.Groups[6].Value, tex = ""; var vals = new float[4];
        switch (type)
        {
            case "Color": case "Vector":
                var p = v.Trim('(', ')', ' ').Split(',');
                for (int i = 0; i < 4 && i < p.Length; i++) vals[i] = F(p[i]);
                break;
            case "Range":
                var r = m.Groups[5].Value.Split(',');
                vals[0] = F(v); vals[1] = F(r[0]); vals[2] = r.Length > 1 ? F(r[1]) : 1;
                break;
            case "Float": case "Int": vals[0] = F(v); break;
            default: tex = Regex.Match(v, "\"([^\"]*)\"").Groups[1].Value; break;
        }
        Props.Add(new Prop(m.Groups[2].Value, m.Groups[3].Value, attrs, type, vals, tex));
    }
}
