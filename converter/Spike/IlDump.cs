// OriPort converter spike: print a method's IL (to design IL edits). GPL-3.0-or-later.
// usage: spike ildump <dll> <Type> [method name]
using Mono.Cecil;

static partial class Program
{
    static int IlDump(string dll, string typeName, string? method)
    {
        var module = ModuleDefinition.ReadModule(dll);
        var type = module.GetTypes().FirstOrDefault(t => t.FullName == typeName || t.Name == typeName);
        if (type == null) { Console.Error.WriteLine("type not found"); return 1; }
        foreach (var m in type.Methods.Where(m => m.HasBody && (method == null || m.Name == method)))
        {
            Console.WriteLine($"== {m.FullName}  (locals: {string.Join(", ", m.Body.Variables.Select(v => v.VariableType.Name))})");
            foreach (var ins in m.Body.Instructions) Console.WriteLine("  " + ins);
        }
        return 0;
    }
}
