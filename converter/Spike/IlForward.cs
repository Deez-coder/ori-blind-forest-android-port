// OriPort converter spike (D15): point type references that resolve only through type forwarders at the assembly
// that defines the type. GPL-3.0-or-later.
//
// The 5.3 game DLL references everything in the monolithic `UnityEngine` (a facade of forwarders in 2022) and some
// BCL types in .NET 3.5 places (System.Core/System). HybridCLR on IL2CPP may not have those facades or follow the
// forwarders, so the references are made direct: `UnityEngine.GameObject` -> UnityEngine.CoreModule, etc.
// Covers type references and System.Type values in custom attributes (stored as assembly-qualified names).
using Mono.Cecil;

static partial class Program
{
    static bool RetargetForwarded(ModuleDefinition module, List<string> refDirs, HashSet<string> skip, string compatName, Action<string> count)
    {
        // Assembly name -> definition, read only from the given dirs (no runtime or GAC fallback).
        var files = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var d in refDirs) foreach (var f in Directory.GetFiles(d, "*.dll")) files.TryAdd(Path.GetFileNameWithoutExtension(f), f);
        var loaded = new Dictionary<string, ModuleDefinition?>(StringComparer.OrdinalIgnoreCase);
        ModuleDefinition? Load(string name)
        {
            if (!loaded.TryGetValue(name, out var m))
                loaded[name] = m = files.TryGetValue(name, out var f) ? ModuleDefinition.ReadModule(f) : null;
            return m;
        }
        // Follow forwarders: the assembly that defines `fullName` (top-level type), or null.
        ModuleDefinition? Defining(string asm, string fullName, int depth = 0)
        {
            var m = Load(asm);
            if (m == null || depth > 8) return null;
            var local = m.GetType(fullName);
            if (local != null) return local.IsPublic ? m : null;     // an internal leftover (facade) doesn't count
            var fwd = m.ExportedTypes.FirstOrDefault(e => e.FullName == fullName && e.IsForwarder);
            return fwd?.Scope is AssemblyNameReference target ? Defining(target.Name, fullName, depth + 1) : null;
        }
        var refs = new Dictionary<string, AssemblyNameReference>(StringComparer.OrdinalIgnoreCase);
        foreach (var r in module.AssemblyReferences) refs[r.Name] = r;
        AssemblyNameReference RefTo(ModuleDefinition def)
        {
            var n = def.Assembly.Name; var token = Sha1.Token(n.PublicKey);
            if (!refs.TryGetValue(n.Name, out var r))
            {
                r = new AssemblyNameReference(n.Name, n.Version) { PublicKeyToken = token, Culture = n.Culture };
                module.AssemblyReferences.Add(r); refs[n.Name] = r;
            }
            else if (r.Version != n.Version) { r.Version = n.Version; r.PublicKeyToken = token; }   // mscorlib 2.0 -> 4.0
            return r;
        }

        int unresolved = 0;
        void Fix(TypeReference t)
        {
            while (t is TypeSpecification spec)
            {
                if (spec is GenericInstanceType git) foreach (var a in git.GenericArguments) Fix(a);
                t = spec.ElementType;
            }
            if (t is GenericParameter) return;
            var top = t; while (top.DeclaringType != null) top = top.DeclaringType;
            if (top.Scope is not AssemblyNameReference scope || skip.Contains(scope.Name)) return;
            // Removed types OriPort re-implements, also where step 1 can't see them (System.Type values in attributes:
            // [RequireComponent(typeof(GUIText))]). Unity 2022's facade still has obsolete stubs of some, so they'd resolve.
            if (scope.Name == "UnityEngine" && Array.IndexOf(CompatTypes, top.FullName) >= 0)
            {
                if (!refs.TryGetValue(compatName, out var c)) { c = new AssemblyNameReference(compatName, new Version(0, 0, 0, 0)); module.AssemblyReferences.Add(c); refs[compatName] = c; }
                top.Namespace = ""; top.Scope = c; count("type -> " + compatName + " (attribute argument): " + top.Name);
                return;
            }
            if (Load(scope.Name) == null) return;                                // game-side: not a 2022 assembly
            var def = Defining(scope.Name, top.FullName);
            if (def == null) { Console.Error.WriteLine($"unresolved: [{scope.Name}] {top.FullName}"); unresolved++; return; }
            var target = RefTo(def);
            if (top.Scope != target) { count($"forward: {scope.Name} -> {target.Name}"); top.Scope = target; }
            for (var n = t; n != top; n = n.DeclaringType) n.Scope = target;
        }

        foreach (var t in module.GetTypeReferences()) Fix(t);
        // System.Type arguments in attributes, e.g. [RequireComponent(typeof(Rigidbody))].
        void Attrs(ICustomAttributeProvider p)
        {
            foreach (var a in p.CustomAttributes)
                foreach (var arg in a.ConstructorArguments.Concat(a.Fields.Select(f => f.Argument)).Concat(a.Properties.Select(f => f.Argument)))
                    FixArg(arg);
        }
        void FixArg(CustomAttributeArgument arg)
        {
            if (arg.Value is TypeReference tr) Fix(tr);
            else if (arg.Value is CustomAttributeArgument inner) FixArg(inner);
            else if (arg.Value is CustomAttributeArgument[] arr) foreach (var x in arr) FixArg(x);
        }
        Attrs(module.Assembly); Attrs(module);
        foreach (var type in module.GetTypes())
        {
            Attrs(type);
            foreach (var f in type.Fields) Attrs(f);
            foreach (var pr in type.Properties) Attrs(pr);
            foreach (var e in type.Events) Attrs(e);
            foreach (var m in type.Methods) { Attrs(m); foreach (var p in m.Parameters) Attrs(p); }
        }

        // Drop references nothing points at any more (the old UnityEngine facade, usually).
        var used = new HashSet<IMetadataScope>(module.GetTypeReferences().Select(t => { while (t.DeclaringType != null) t = t.DeclaringType; return t.Scope; }));
        foreach (var r in module.AssemblyReferences.ToList())
            if (!used.Contains(r) && !skip.Contains(r.Name) && Load(r.Name) != null) { module.AssemblyReferences.Remove(r); count("dropped unused reference " + r.Name); }
        return unresolved == 0;
    }
}
