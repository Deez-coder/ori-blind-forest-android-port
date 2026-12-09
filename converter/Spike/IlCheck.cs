// OriPort converter spike (D15), step 3 groundwork: which references in the player's Unity 5.3 game DLL do not exist
// in Unity 2022? GPL-3.0-or-later.
//
// On the phone there is no C# compiler: the game's Assembly-CSharp.dll is loaded as it is (HybridCLR) after IL edits
// (Mono.Cecil). This lists every type and member it references in Unity's assemblies that cannot be resolved against
// the Unity 2022 engine assemblies (following type forwarders, as the runtime does), grouped by type, with the number
// of call sites: the IL patch to-do list.
//
// usage: spike ilcheck <game Managed folder> <Unity 2022 Managed folder (Editor/Data/Managed)> [more folders...]
using Mono.Cecil;
using Mono.Cecil.Cil;

static partial class Program
{
    static int IlCheck(string gameManaged, string[] unityDirs)
    {
        // A .dll argument checks that file (game-side references resolve from its folder); a folder checks its Assembly-CSharp.dll.
        string dllName = "Assembly-CSharp.dll";
        if (gameManaged.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)) { dllName = Path.GetFileName(gameManaged); gameManaged = Path.GetDirectoryName(Path.GetFullPath(gameManaged))!; }
        var resolver = new DefaultAssemblyResolver();
        foreach (var d in unityDirs) resolver.AddSearchDirectory(d);
        // Game-side assemblies (firstpass, plugins) resolve from the game folder; Unity/BCL ones must come from 2022.
        var gameSide = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            { "Assembly-CSharp-firstpass", "J2i.Net.XInputWrapper", "LibTessDotNet", "LostPolygon.SpriteSharp.Clipper", "SteamworksManaged" };
        var gameResolver = new DefaultAssemblyResolver();
        gameResolver.AddSearchDirectory(gameManaged);
        var dual = new DualResolver(resolver, gameResolver, gameSide);

        var asm = AssemblyDefinition.ReadAssembly(Path.Combine(gameManaged, dllName),
            new ReaderParameters { AssemblyResolver = dual });
        Console.WriteLine("references: " + string.Join(", ", asm.MainModule.AssemblyReferences.Select(r => $"{r.Name} {r.Version}")));
        // Every reference must come from the given dirs (Cecil's resolver also searches this tool's own .NET runtime:
        // a stray System.Private.CoreLib reference resolves here and would fail on the phone).
        var allowed = unityDirs.Append(gameManaged).Select(d => Path.GetFullPath(d).TrimEnd('\\', '/') + Path.DirectorySeparatorChar).ToList();
        int badRefs = 0;
        foreach (var r in asm.MainModule.AssemblyReferences)
        {
            string? file = null;
            try { file = dual.Resolve(r).MainModule.FileName; } catch (AssemblyResolutionException) { }
            if (file == null || !allowed.Any(a => Path.GetFullPath(file).StartsWith(a, StringComparison.OrdinalIgnoreCase)))
            { Console.WriteLine($"!! reference {r.Name} resolves outside the given dirs: {file ?? "(not found)"}"); badRefs++; }
        }
        Console.WriteLine($"\n== foreign assembly references ({badRefs})");

        var missingTypes = new Dictionary<string, int>();
        var missingMembers = new Dictionary<string, int>();
        var obsoleteErrors = new Dictionary<string, int>();
        var obsoleteWarn = new Dictionary<string, int>();
        int sites = 0;

        void CheckType(TypeReference t)
        {
            while (t is TypeSpecification ts) { if (t is GenericInstanceType git) foreach (var a in git.GenericArguments) CheckType(a); t = ts.ElementType; }
            if (t is GenericParameter || t.Scope is ModuleDefinition) return;
            if (gameSide.Contains(t.Scope.Name.Replace(".dll", ""))) return;
            TypeDefinition? def = null;
            try { def = t.Resolve(); } catch (AssemblyResolutionException) { }
            // A non-public type of another assembly doesn't count (2022's UnityEngine facade has an empty internal GUIText).
            bool visible = def != null && (def.IsPublic || def.IsNestedPublic);
            if (def == null || !visible) { string k = $"[{t.Scope.Name}] {t.FullName}{(def == null ? "" : "  (not public there)")}"; missingTypes[k] = missingTypes.GetValueOrDefault(k) + 1; }
            else if (ObsoleteError(def, out string msg))      // a removed type kept only as an error stub (GUIText in 2022)
            {
                string key = $"{def.FullName} (type)  // {msg}";
                obsoleteErrors[key] = obsoleteErrors.GetValueOrDefault(key) + 1;
            }
        }

        void CheckMember(MemberReference m)
        {
            var decl = m.DeclaringType;
            if (decl == null) return;
            // Multi-dimensional array accessors (Get/Set/Address/.ctor) are runtime-provided, not real members.
            if (decl is ArrayType at) { CheckType(at.ElementType); return; }
            CheckType(decl);
            var et = decl; while (et is TypeSpecification ts) et = ts.ElementType;
            if (et.Scope is ModuleDefinition || gameSide.Contains(et.Scope.Name.Replace(".dll", ""))) return;
            IMemberDefinition? def = null;
            try { def = m switch { MethodReference mr => mr.Resolve(), FieldReference fr => fr.Resolve(), _ => null }; } catch (AssemblyResolutionException) { }
            if (def == null)
            {
                string key = $"{et.FullName}::{m.Name}" + (m is MethodReference mr2 ? $"({string.Join(",", mr2.Parameters.Select(p => p.ParameterType.Name))})" : "");
                missingMembers[key] = missingMembers.GetValueOrDefault(key) + 1;
            }
            if (def is ICustomAttributeProvider cap && ObsoleteError(cap, out string msg))
            {
                string key = $"{et.FullName}::{m.Name}  // {msg}";
                obsoleteErrors[key] = obsoleteErrors.GetValueOrDefault(key) + 1;
            }
            else if (def is ICustomAttributeProvider cap2 && Obsolete(cap2, out string msg2))
            {
                string key = $"{et.FullName}::{m.Name}  // {msg2}";
                obsoleteWarn[key] = obsoleteWarn.GetValueOrDefault(key) + 1;
            }
            if (m is MethodReference mref) { CheckType(mref.ReturnType); foreach (var p in mref.Parameters) CheckType(p.ParameterType); }
            if (m is FieldReference f) CheckType(f.FieldType);
        }

        void CheckAttrs(ICustomAttributeProvider p)
        {
            foreach (var a in p.CustomAttributes)
            {
                CheckMember(a.Constructor);
                // System.Type values (typeof in attributes) are stored as names: check them like references.
                foreach (var arg in a.ConstructorArguments.Concat(a.Fields.Select(f => f.Argument)).Concat(a.Properties.Select(f => f.Argument)))
                    CheckArg(arg);
            }
        }
        void CheckArg(CustomAttributeArgument arg)
        {
            if (arg.Value is TypeReference tr) CheckType(tr);
            else if (arg.Value is CustomAttributeArgument inner) CheckArg(inner);
            else if (arg.Value is CustomAttributeArgument[] arr) foreach (var x in arr) CheckArg(x);
        }

        foreach (var type in asm.MainModule.GetTypes())
        {
            CheckAttrs(type);
            foreach (var f in type.Fields) CheckAttrs(f);
            foreach (var pr in type.Properties) CheckAttrs(pr);
            foreach (var mt in type.Methods) CheckAttrs(mt);
            if (type.BaseType != null) CheckType(type.BaseType);
            foreach (var i in type.Interfaces) CheckType(i.InterfaceType);
            foreach (var f in type.Fields) CheckType(f.FieldType);
            foreach (var method in type.Methods)
            {
                CheckType(method.ReturnType);
                foreach (var p in method.Parameters) CheckType(p.ParameterType);
                if (!method.HasBody) continue;
                foreach (var v in method.Body.Variables) CheckType(v.VariableType);
                foreach (var ins in method.Body.Instructions)
                {
                    sites++;
                    switch (ins.Operand)
                    {
                        case MethodReference mr: CheckMember(mr); break;
                        case FieldReference fr: CheckMember(fr); break;
                        case TypeReference tr: CheckType(tr); break;
                    }
                }
            }
        }

        Console.WriteLine($"\n{asm.MainModule.Types.Count} top-level types, {sites} instructions scanned");
        Console.WriteLine($"\n== missing types ({missingTypes.Count}, {missingTypes.Values.Sum()} uses)");
        foreach (var kv in missingTypes.OrderByDescending(k => k.Value)) Console.WriteLine($"{kv.Value,6}  {kv.Key}");
        Console.WriteLine($"\n== missing members ({missingMembers.Count}, {missingMembers.Values.Sum()} uses)");
        foreach (var kv in missingMembers.OrderBy(k => k.Key)) Console.WriteLine($"{kv.Value,6}  {kv.Key}");
        Console.WriteLine($"\n== obsolete with error: exist only to fail ({obsoleteErrors.Count}, {obsoleteErrors.Values.Sum()} uses)");
        foreach (var kv in obsoleteErrors.OrderBy(k => k.Key)) Console.WriteLine($"{kv.Value,6}  {kv.Key}");
        Console.WriteLine($"\n== obsolete, still working ({obsoleteWarn.Count}, {obsoleteWarn.Values.Sum()} uses)");
        foreach (var kv in obsoleteWarn.OrderBy(k => k.Key)) Console.WriteLine($"{kv.Value,6}  {kv.Key}");
        return 0;
    }

    static bool Obsolete(ICustomAttributeProvider p, out string msg)
    {
        msg = "";
        var a = p.CustomAttributes.FirstOrDefault(c => c.AttributeType.FullName == "System.ObsoleteAttribute");
        if (a == null) return false;
        msg = a.ConstructorArguments.Count > 0 ? (a.ConstructorArguments[0].Value as string ?? "") : "";
        if (msg.Length > 90) msg = msg.Substring(0, 90) + "...";
        return true;
    }

    static bool ObsoleteError(ICustomAttributeProvider p, out string msg)
    {
        if (!Obsolete(p, out msg)) return false;
        var a = p.CustomAttributes.First(c => c.AttributeType.FullName == "System.ObsoleteAttribute");
        return a.ConstructorArguments.Count > 1 && a.ConstructorArguments[1].Value is bool b && b;
    }

    sealed class DualResolver : IAssemblyResolver
    {
        readonly IAssemblyResolver unity, game; readonly HashSet<string> gameSide;
        public DualResolver(IAssemblyResolver unity, IAssemblyResolver game, HashSet<string> gameSide) { this.unity = unity; this.game = game; this.gameSide = gameSide; }
        public AssemblyDefinition Resolve(AssemblyNameReference name) => Resolve(name, new ReaderParameters { AssemblyResolver = this });
        readonly Dictionary<string, AssemblyDefinition> cache = new(StringComparer.OrdinalIgnoreCase);
        public AssemblyDefinition Resolve(AssemblyNameReference name, ReaderParameters p)
        {
            // Cecil's (name, parameters) overload does not cache: without this every reference re-read the assembly.
            if (cache.TryGetValue(name.Name, out var hit)) return hit;
            p.AssemblyResolver = this;
            // Unity 2022 / .NET: match by name only (the game references mscorlib 2.0, UnityEngine 0.0.0.0).
            var a = gameSide.Contains(name.Name) ? game.Resolve(name, p) : unity.Resolve(new AssemblyNameReference(name.Name, null), p);
            return cache[name.Name] = a;
        }
        public void Dispose() { unity.Dispose(); game.Dispose(); }
    }
}
