// OriPort converter spike (D15), step 3c: patch the player's Unity 5.3 game DLL at the IL level so it runs on
// Unity 2022 (loaded by HybridCLR on the phone, where there is no C# compiler). GPL-3.0-or-later.
//
// API gaps (found by `ilcheck`):
//   - types removed after 5.3 that OriPort re-implements (legacy particles, GUIText/GUITexture/GUILayer,
//     MovieTexture): every reference is moved from UnityEngine to the OriPort.Compat assembly (same member names,
//     so the member references follow their declaring type);
//   - UnityEngine.Profiler -> UnityEngine.Profiling.Profiler (moved namespace);
//   - Texture2D.EncodeToPNG() -> ImageConversion.EncodeToPNG(Texture2D) (became an extension method);
//   - Application.isWebPlayer -> false (removed);
//   - Application.CaptureScreenshot -> ScreenCapture.CaptureScreenshot (the old one only throws);
//   - [SerializePrivateVariables] -> [SerializeField] (removed; Unity reads it to decide what to deserialize).
// Behaviour fixes (the builder's patch-scripts rules): IlBehaviour.cs.
//
// Then (with --ref dirs) every type reference that only resolves through a type forwarder (5.3's monolithic
// UnityEngine, .NET 3.5's System.Core/System) is pointed at the assembly that defines the type in Unity 2022, so the
// runtime never has to follow forwarders (IlForward.cs).
//
// usage: spike ilpatch <in dll> <out dll> [--ref <Unity 2022 assembly dir>]... [--compat name] [--runtime name]
//   Works on Assembly-CSharp and the other game-side DLLs (firstpass, plugins); behaviour fixes only on Assembly-CSharp.
using Mono.Cecil;
using Mono.Cecil.Cil;

static partial class Program
{
    static readonly string[] CompatTypes =
    {
        "UnityEngine.ParticleEmitter", "UnityEngine.EllipsoidParticleEmitter", "UnityEngine.Particle",
        "UnityEngine.ParticleAnimator", "UnityEngine.ParticleRenderer", "UnityEngine.WorldParticleCollider",
        "UnityEngine.GUIText", "UnityEngine.GUITexture", "UnityEngine.GUILayer", "UnityEngine.MovieTexture",
    };

    static int IlPatch(string[] args)
    {
        string input = args[1], output = args[2], compatName = "OriPort.Compat", runtimeName = "OriPort.Runtime";
        var refDirs = new List<string>();
        for (int i = 3; i + 1 < args.Length; i += 2)
            switch (args[i])
            {
                case "--ref": refDirs.Add(args[i + 1]); break;
                case "--compat": compatName = args[i + 1]; break;
                case "--runtime": runtimeName = args[i + 1]; break;
                default: Console.Error.WriteLine("unknown option " + args[i]); return 2;
            }
        // On a PC Cecil also looks in the .NET that runs this; a phone has none, so the folders given are all it can use.
        var resolver = new DefaultAssemblyResolver();
        foreach (var d in refDirs.Append(Path.GetDirectoryName(Path.GetFullPath(input))!)) resolver.AddSearchDirectory(d);
        var module = ModuleDefinition.ReadModule(input, new ReaderParameters { ReadSymbols = false, AssemblyResolver = resolver });
        bool isGame = module.Assembly.Name.Name == "Assembly-CSharp";
        var unityRef = module.AssemblyReferences.FirstOrDefault(r => r.Name == "UnityEngine");
        AssemblyNameReference compatRef = null!;
        if (unityRef != null)
        {
            compatRef = module.AssemblyReferences.FirstOrDefault(r => r.Name == compatName)!;
            if (compatRef == null) { compatRef = new AssemblyNameReference(compatName, new Version(0, 0, 0, 0)); module.AssemblyReferences.Add(compatRef); }
        }
        var counts = new Dictionary<string, int>();
        void Count(string k) => counts[k] = counts.GetValueOrDefault(k) + 1;

        // 1. Type references: retarget in place; member references point at these objects, so they follow.
        foreach (var t in unityRef == null ? Enumerable.Empty<TypeReference>() : module.GetTypeReferences())
        {
            if (t.Scope != unityRef) continue;
            if (Array.IndexOf(CompatTypes, t.FullName) >= 0)
            {
                Count("type -> " + compatName + ": " + t.Name);
                t.Namespace = "";               // OriPort's stand-ins are in the global namespace
                t.Scope = compatRef;
            }
            else if (t.FullName == "UnityEngine.Profiler") { t.Namespace = "UnityEngine.Profiling"; Count("type -> UnityEngine.Profiling.Profiler"); }
        }

        // 2. Call-site rewrites.
        var tex2d = module.GetTypeReferences().FirstOrDefault(t => t.FullName == "UnityEngine.Texture2D" && t.Scope == unityRef);
        MethodReference? encodePng = null;
        foreach (var type in module.GetTypes())
            foreach (var m in type.Methods.Where(m => m.HasBody))
            {
                var il = m.Body.GetILProcessor();
                foreach (var ins in m.Body.Instructions.ToList())
                {
                    if (ins.Operand is not MethodReference mr) continue;
                    var decl = mr.DeclaringType.FullName;
                    if (decl == "UnityEngine.Texture2D" && mr.Name == "EncodeToPNG" && mr.Parameters.Count == 0 && mr.HasThis)
                    {
                        if (encodePng == null)
                        {
                            var conv = new TypeReference("UnityEngine", "ImageConversion", module, unityRef);
                            encodePng = new MethodReference("EncodeToPNG", new ArrayType(module.TypeSystem.Byte), conv) { HasThis = false };
                            encodePng.Parameters.Add(new ParameterDefinition(mr.DeclaringType));
                        }
                        ins.OpCode = OpCodes.Call; ins.Operand = encodePng;    // same stack: (tex) -> byte[]
                        Count("EncodeToPNG -> ImageConversion.EncodeToPNG");
                    }
                    else if (decl == "UnityEngine.Application" && mr.Name == "CaptureScreenshot")
                    {
                        var sc = new TypeReference("UnityEngine", "ScreenCapture", module, unityRef);
                        var cap = new MethodReference("CaptureScreenshot", mr.ReturnType, sc) { HasThis = false };
                        foreach (var p in mr.Parameters) cap.Parameters.Add(new ParameterDefinition(p.ParameterType));
                        ins.Operand = cap;
                        Count("Application.CaptureScreenshot -> ScreenCapture.CaptureScreenshot");
                    }
                    else if (decl == "UnityEngine.Application" && mr.Name == "get_isWebPlayer")
                    {
                        ins.OpCode = OpCodes.Ldc_I4_0; ins.Operand = null;
                        Count("Application.isWebPlayer -> false");
                    }
                }
            }

        // 3. Attributes: [SerializePrivateVariables] (on fields or classes) becomes [SerializeField].
        var serializeField = unityRef == null ? null! : new MethodReference(".ctor", module.TypeSystem.Void,
            new TypeReference("UnityEngine", "SerializeField", module, unityRef)) { HasThis = true };
        foreach (var type in unityRef == null ? Enumerable.Empty<TypeDefinition>() : module.GetTypes())
            foreach (var p in new ICustomAttributeProvider[] { type }.Concat(type.Fields))
                foreach (var a in p.CustomAttributes.ToList())
                    if (a.AttributeType.FullName == "UnityEngine.SerializePrivateVariables")
                    {
                        p.CustomAttributes.Remove(a);
                        if (p is FieldDefinition) p.CustomAttributes.Add(new CustomAttribute(serializeField));
                        else foreach (var f in ((TypeDefinition)p).Fields.Where(f => !f.IsStatic && !f.IsPublic))
                            f.CustomAttributes.Add(new CustomAttribute(serializeField));   // on a class: all private fields
                        Count("[SerializePrivateVariables] -> [SerializeField] on " + type.Name);
                    }

        // 4. Behaviour fixes.
        if (isGame)
        {
            int failed = BehaviourFixes(module, unityRef!, runtimeName, Count);
            if (failed > 0) { Console.Error.WriteLine($"{failed} behaviour fixes failed; nothing written"); return 1; }
        }

        // 5. Forwarded types -> defining assemblies. Re-read first: GetTypeReferences only lists the table as read.
        if (refDirs.Count > 0)
        {
            var ms = new MemoryStream(); module.Write(ms); ms.Position = 0;
            module = ModuleDefinition.ReadModule(ms, new ReaderParameters { ReadSymbols = false, AssemblyResolver = resolver });
            // OriPort's own assemblies stay; so do game-side ones (not in the 2022 dirs: firstpass, plugins).
            var skip = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { compatName, runtimeName };
            if (!RetargetForwarded(module, refDirs, skip, compatName, Count)) return 1;
        }

        module.Write(output);
        foreach (var kv in counts.OrderBy(k => k.Key)) Console.WriteLine($"{kv.Value,5}  {kv.Key}");
        Console.WriteLine($"wrote {output}");
        return 0;
    }
}
