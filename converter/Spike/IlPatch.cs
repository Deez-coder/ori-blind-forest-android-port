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
// usage: spike ilpatch <in Assembly-CSharp.dll> <out dll> [compat assembly, default OriPort.Compat] [runtime assembly, default OriPort.Runtime]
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

    static int IlPatch(string input, string output, string compatName, string runtimeName = "OriPort.Runtime")
    {
        var module = ModuleDefinition.ReadModule(input, new ReaderParameters { ReadSymbols = false });
        var unityRef = module.AssemblyReferences.First(r => r.Name == "UnityEngine");
        var compatRef = module.AssemblyReferences.FirstOrDefault(r => r.Name == compatName);
        if (compatRef == null) { compatRef = new AssemblyNameReference(compatName, new Version(0, 0, 0, 0)); module.AssemblyReferences.Add(compatRef); }
        var counts = new Dictionary<string, int>();
        void Count(string k) => counts[k] = counts.GetValueOrDefault(k) + 1;

        // 1. Type references: retarget in place; member references point at these objects, so they follow.
        foreach (var t in module.GetTypeReferences())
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
        var serializeField = new MethodReference(".ctor", module.TypeSystem.Void,
            new TypeReference("UnityEngine", "SerializeField", module, unityRef)) { HasThis = true };
        foreach (var type in module.GetTypes())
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
        int failed = BehaviourFixes(module, unityRef, runtimeName, Count);
        if (failed > 0) { Console.Error.WriteLine($"{failed} behaviour fixes failed; nothing written"); return 1; }

        module.Write(output);
        foreach (var kv in counts.OrderBy(k => k.Key)) Console.WriteLine($"{kv.Value,5}  {kv.Key}");
        Console.WriteLine($"wrote {output}");
        return 0;
    }
}
