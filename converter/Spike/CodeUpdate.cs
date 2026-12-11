// OriPort converter. GPL-3.0-or-later. Fixes to the game's code that a game set up earlier gets without setting it up again: the app
// runs this once after an update (OriLauncherActivity), on the code this converter patched before. A full setup makes them too.
using Mono.Cecil;
using Mono.Cecil.Cil;

static partial class Program
{
    // Goes up when CodeUpdate gets something new (InstallService.CODE says the same). Every fix must do nothing the second time.
    //   1: particle rates keep their curve (0.1.6)
    const string CodeVersion = "1";

    // usage: spike codeupdate <dir with the patched game DLLs>
    static int CodeUpdate(string dir)
    {
        string file = Path.Combine(dir, "Assembly-CSharp.dll"), mark = Path.Combine(dir, "code.txt");
        if (File.Exists(mark) && File.ReadAllText(mark).Trim() == CodeVersion) return 0;
        var resolver = new DefaultAssemblyResolver();
        resolver.AddSearchDirectory(dir);
        using (var module = ModuleDefinition.ReadModule(new MemoryStream(File.ReadAllBytes(file)), new ReaderParameters { ReadSymbols = false, AssemblyResolver = resolver }))
        {
            var runtime = module.AssemblyReferences.First(r => r.Name == "OriPort.Runtime");
            ParticleRates(module, runtime, Console.WriteLine);
            module.Write(file + ".part");
        }
        Commit(file + ".part", file);
        File.WriteAllText(mark, CodeVersion + "\n");
        return 0;
    }

    // particles.emissionRate = value only scaled the rate in Unity 5.3; in 2022 it replaces the rate's curve, so a short burst never
    // stops (enemies' gibs, once the pool used an effect again).
    static void ParticleRates(ModuleDefinition module, AssemblyNameReference runtime, Action<string> count)
    {
        MethodReference? set = null; int n = 0;
        foreach (var m in module.GetTypes().SelectMany(t => t.Methods).Where(m => m.HasBody))
            foreach (var ins in m.Body.Instructions)
                if (ins.Operand is MethodReference mr && mr.Name == "set_emissionRate" && mr.DeclaringType.FullName == "UnityEngine.ParticleSystem")
                {
                    if (set == null)
                    {
                        set = new MethodReference("SetRate", module.TypeSystem.Void, new TypeReference("", "OriPortParticles", module, runtime)) { HasThis = false };
                        set.Parameters.Add(new ParameterDefinition(mr.DeclaringType)); set.Parameters.Add(new ParameterDefinition(module.TypeSystem.Single));
                    }
                    ins.OpCode = OpCodes.Call; ins.Operand = set; n++;
                }
        if (n > 0) count($"behaviour: ParticleSystem.emissionRate -> OriPortParticles ({n} calls)");
    }
}
