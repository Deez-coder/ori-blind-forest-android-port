// OriPort converter spike (D15), step 4 exploration: how a 5.3 file stores game MonoBehaviours. GPL-3.0-or-later.
// usage: spike monos <classdata.tpk> <5.3 file> <game Managed dir> [script class to dump]
//   Lists scripts by use count; with a class name, dumps the first instance's fields read through the DLL's layout.
using AssetsTools.NET;
using AssetsTools.NET.Extra;

static partial class Program
{
    static int Monos(string tpk, string src, string managed, string? dumpClass)
    {
        var s = OpenSource(tpk, src);
        s.Am.MonoTempGenerator = new FixedTempGenerator(new MonoCecilTempGenerator(managed));
        var meta = s.Inst.file.Metadata;
        Console.WriteLine($"Unity {meta.UnityVersion}, type trees in file: {meta.TypeTreeEnabled}, script types: {meta.ScriptTypes.Count}");
        foreach (var g in s.Inst.file.AssetInfos.GroupBy(i => (i.TypeId, i.ScriptTypeIndex)).OrderByDescending(g => g.Count()).Take(12))
            Console.WriteLine($"  type id {g.Key.TypeId}, script index {g.Key.ScriptTypeIndex}: {g.Count()}");
        var byScript = new Dictionary<string, int>();
        AssetFileInfo? sample = null;
        foreach (var info in s.Inst.file.AssetInfos.Where(i => i.TypeId < 0 || i.TypeId == 114))
        {
            var bf = s.Am.GetBaseField(s.Inst, info, AssetReadFlags.SkipMonoBehaviourFields);
            var script = s.Get(bf["m_Script"]).baseField;
            string name = script == null ? "(no script)" : $"{script["m_AssemblyName"].AsString}:{script["m_Namespace"].AsString}.{script["m_ClassName"].AsString}";
            byScript[name] = byScript.GetValueOrDefault(name) + 1;
            if (dumpClass != null && sample == null && script != null && script["m_ClassName"].AsString == dumpClass) sample = info;
        }
        foreach (var kv in byScript.OrderByDescending(k => k.Value).Take(dumpClass == null ? 60 : 0)) Console.WriteLine($"{kv.Value,6}  {kv.Key}");
        Console.WriteLine($"{byScript.Count} scripts, {byScript.Values.Sum()} MonoBehaviours");
        if (dumpClass != null && long.TryParse(dumpClass, out long pid)) sample = s.Inst.file.GetAssetInfo(pid);
        if (sample != null)
        {
            var bf = s.Am.GetBaseField(s.Inst, sample);
            Console.WriteLine($"-- {dumpClass} path {sample.PathId}, {sample.ByteSize} bytes");
            PrintField(bf, 0);
        }
        return 0;
    }

    static void PrintField(AssetTypeValueField f, int depth)
    {
        if (depth > 6) return;
        string v = f.Value == null ? "" : " = " + (f.Value.ValueType == AssetValueType.String ? $"\"{f.AsString}\"" : f.Value.AsObject?.ToString());
        Console.WriteLine($"{new string(' ', depth * 2)}{f.TypeName} {f.FieldName}{v}");
        if (f.TypeName == "Array" && f.Children.Count > 4) { foreach (var c in f.Children.Take(2)) PrintField(c, depth + 1); Console.WriteLine($"{new string(' ', depth * 2 + 2)}... {f.Children.Count} items"); return; }
        foreach (var c in f.Children) PrintField(c, depth + 1);
    }
}
