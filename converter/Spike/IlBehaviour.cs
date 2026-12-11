// OriPort converter spike (D15), step 3d: the builder's behaviour fixes (builder/OriPort.Builder/ScriptPatcher.cs,
// applied to C# source on PC) as IL edits on the player's game DLL, for phones (no C# compiler there).
// GPL-3.0-or-later.
//
// Each edit checks the exact IL it expects and fails loudly if it isn't there (another game version), like the
// builder's ExpectedMatches. Hooks into OriPort's own code go to the OriPort runtime assembly (plain types only);
// what needs game types (the video adapter, a list guard) is written into the game DLL itself.
//
// Source rules that need no IL edit: FindChild, SetRevertBackfacing, Particle.lifetime, solverIterationCount
// (the old members still work in 2022; only the editor's API updater asked). Profiler, CaptureScreenshot,
// isWebPlayer and SerializePrivateVariables are API gaps, handled in IlPatch.cs.
using Mono.Cecil;
using Mono.Cecil.Cil;
using Mono.Cecil.Rocks;

static partial class Program
{
    static int BehaviourFixes(ModuleDefinition module, AssemblyNameReference unityRef, string runtimeName, Action<string> count)
    {
        var rtRef = module.AssemblyReferences.FirstOrDefault(r => r.Name == runtimeName);
        if (rtRef == null) { rtRef = new AssemblyNameReference(runtimeName, new Version(0, 0, 0, 0)); module.AssemblyReferences.Add(rtRef); }
        var ts = module.TypeSystem;
        int failures = 0;
        void Fail(string what) { Console.Error.WriteLine("FAILED " + what); failures++; }

        TypeReference Rt(string name) => new TypeReference("", name, module, rtRef);
        TypeReference Unity(string name, bool valueType = false) => new TypeReference("UnityEngine", name, module, unityRef) { IsValueType = valueType };
        MethodReference Static(TypeReference decl, string name, TypeReference ret, params TypeReference[] ps)
        {
            var r = new MethodReference(name, ret, decl) { HasThis = false };
            foreach (var p in ps) r.Parameters.Add(new ParameterDefinition(p));
            return r;
        }
        MethodReference Inst(TypeReference decl, string name, TypeReference ret, params TypeReference[] ps)
        {
            var r = Static(decl, name, ret, ps); r.HasThis = true; return r;
        }
        MethodDefinition? Method(string type, string name, int parameters = -1)
        {
            var t = module.GetTypes().FirstOrDefault(x => x.FullName == type);
            var ms = t?.Methods.Where(m => m.Name == name && m.HasBody && (parameters < 0 || m.Parameters.Count == parameters)).ToList();
            if (ms == null || ms.Count != 1) { Fail($"{type}::{name} not found (or not unique)"); return null; }
            ms[0].Body.SimplifyMacros();        // long branch forms: inserted code can't overflow a short branch
            return ms[0];
        }
        // `if (cond) return ...;` in front of the original body. `head` ends with a branch to `first` (null in the list).
        void Prepend(MethodDefinition m, params Instruction[] head)
        {
            var il = m.Body.GetILProcessor();
            var first = m.Body.Instructions[0];
            foreach (var ins in head)
            {
                if (ins.Operand == null && (ins.OpCode == OpCodes.Brtrue || ins.OpCode == OpCodes.Brfalse)) ins.Operand = first;
                il.InsertBefore(first, ins);
            }
        }
        List<Instruction> Calls(MethodDefinition m, string declType, string name) =>
            m.Body.Instructions.Where(i => (i.OpCode == OpCodes.Call || i.OpCode == OpCodes.Callvirt) &&
                i.Operand is MethodReference r && r.Name == name && r.DeclaringType.FullName == declType).ToList();
        // Guard a static void() call: `if (!Exclusive) Call();`. The call instruction itself becomes the check, so
        // branches that targeted the call still run the guard.
        void GuardCall(MethodDefinition m, Instruction call, MethodReference skipIfTrue)
        {
            var il = m.Body.GetILProcessor();
            var original = call.Operand; var next = call.Next;
            call.OpCode = OpCodes.Call; call.Operand = skipIfTrue;
            var br = il.Create(OpCodes.Brtrue, next);
            il.InsertAfter(call, br);
            il.InsertAfter(br, il.Create(OpCodes.Call, (MethodReference)original));
        }

        var paths = Rt("OriPortPaths");
        var pad = Rt("OriPortVirtualPad");
        var app = Unity("Application");
        var padExclusive = Static(pad, "get_Exclusive", ts.Boolean);

        // Resources.Load (all three forms) -> OriPortResources.Load: the game's resources are in a converted bundle.
        {
            var res = Rt("OriPortResources"); int n = 0;
            foreach (var m in module.GetTypes().SelectMany(t => t.Methods).Where(m => m.HasBody))
                foreach (var ins in m.Body.Instructions)
                {
                    if (ins.Operand is not MethodReference mr || mr.Name != "Load" || mr.DeclaringType.FullName != "UnityEngine.Resources") continue;
                    if (mr is GenericInstanceMethod gi)
                    {
                        var open = new MethodReference("Load", ts.Void, res) { HasThis = false };
                        var gp = new GenericParameter("T", open); open.GenericParameters.Add(gp); open.ReturnType = gp;
                        open.Parameters.Add(new ParameterDefinition(ts.String));
                        var inst = new GenericInstanceMethod(open); inst.GenericArguments.Add(gi.GenericArguments[0]);
                        ins.Operand = inst;
                    }
                    else ins.Operand = Static(res, "Load", mr.ReturnType, mr.Parameters.Select(p => p.ParameterType).ToArray());
                    n++;
                }
            if (n < 15) Fail($"Resources.Load: {n} calls, expected about 20");
            else count($"behaviour: Resources.Load -> OriPortResources ({n} calls)");
        }

        // trail.time = 0 wiped a trail in Unity 5.3 (the game does it when a pooled shot moves to a new place); 2022 needs Clear().
        {
            var trails = Rt("OriPortTrails"); int n = 0;
            foreach (var m in module.GetTypes().SelectMany(t => t.Methods).Where(m => m.HasBody))
                foreach (var ins in m.Body.Instructions)
                    if (ins.Operand is MethodReference mr && mr.Name == "set_time" && mr.DeclaringType.FullName == "UnityEngine.TrailRenderer")
                    { ins.OpCode = OpCodes.Call; ins.Operand = Static(trails, "SetTime", ts.Void, mr.DeclaringType, ts.Single); n++; }
            if (n > 0) count($"behaviour: TrailRenderer.time -> OriPortTrails ({n} calls)");
        }

        ParticleRates(module, rtRef, count);

        // Shader.Find -> OriPortResources.FindShader: shaders in bundles are not found by name.
        {
            var res = Rt("OriPortResources"); int n = 0;
            foreach (var m in module.GetTypes().SelectMany(t => t.Methods).Where(m => m.HasBody))
                foreach (var ins in m.Body.Instructions)
                    if (ins.Operand is MethodReference mr && mr.Name == "Find" && mr.DeclaringType.FullName == "UnityEngine.Shader")
                    { ins.Operand = Static(res, "FindShader", mr.ReturnType, ts.String); n++; }
            if (n > 0) count($"behaviour: Shader.Find -> OriPortResources ({n} calls)");
        }

        // Scene loads by name -> OriPortScenes: opens the scene's bundles first.
        {
            var scenes = Rt("OriPortScenes"); int n = 0;
            string[] names = { "LoadLevel", "LoadLevelAsync", "LoadLevelAdditive", "LoadLevelAdditiveAsync", "CanStreamedLevelBeLoaded" };
            foreach (var m in module.GetTypes().SelectMany(t => t.Methods).Where(m => m.HasBody))
                foreach (var ins in m.Body.Instructions)
                    if (ins.Operand is MethodReference mr && names.Contains(mr.Name) && mr.DeclaringType.FullName == "UnityEngine.Application" &&
                        mr.Parameters.Count == 1 && mr.Parameters[0].ParameterType.FullName == "System.String")
                    { ins.Operand = Static(scenes, mr.Name, mr.ReturnType, ts.String); n++; }
            if (n < 8) Fail($"scene loads: {n} calls, expected about 12"); else count($"behaviour: scene loads -> OriPortScenes ({n} calls)");
        }

        // The title screen's scene (about 90 MB) unloads like any other once the player is elsewhere; the game kept it
        // for a faster return. Exiting to the title loads it through the normal path (GoToSceneController).
        if (Method("ScenesManager", "UnloadScenesAtPosition") is { } unload)
        {
            var calls = Calls(unload, "SceneManagerScene", "get_IsTitleScreen");
            if (calls.Count != 1) Fail($"ScenesManager.UnloadScenesAtPosition: {calls.Count} IsTitleScreen reads, expected 1");
            else
            {
                calls[0].OpCode = OpCodes.Pop; calls[0].Operand = null;
                unload.Body.GetILProcessor().InsertAfter(calls[0], Instruction.Create(OpCodes.Ldc_I4_0));
                count("behaviour: title screen scene unloads during play");
            }
        }

        // Shader prewarming (a scene listing all 3,800 shaders, drawn one by one at startup): skipped. Loading every
        // shader would cost memory and minutes of driver compiling on a phone.
        if (Method("UberShaderPrewarmer", "Load") is { } warm && Method("UberShaderPrewarmer", "get_IsLoaded") is { } warmLoaded)
        {
            var il = warm.Body.GetILProcessor();
            Prepend(warm, il.Create(OpCodes.Ldc_I4_1), il.Create(OpCodes.Stsfld, warm.DeclaringType.Fields.First(x => x.Name == "IsComplete")), il.Create(OpCodes.Ret));
            il = warmLoaded.Body.GetILProcessor();
            Prepend(warmLoaded, il.Create(OpCodes.Ldc_I4_1), il.Create(OpCodes.Ret));
            count("behaviour: shader prewarming skipped");
        }

        // EnvironmentLight.ClearBind: the two SetColor calls on texture slots become no-ops (pop their 3 arguments).
        if (Method("EnvironmentLight", "ClearBind") is { } clearBind)
        {
            var sets = Calls(clearBind, "UnityEngine.Material", "SetColor");
            if (sets.Count != 2) Fail($"EnvironmentLight.ClearBind: {sets.Count} SetColor calls, expected 2");
            else
            {
                var il = clearBind.Body.GetILProcessor();
                foreach (var s in sets)
                {
                    s.OpCode = OpCodes.Pop; s.Operand = null;
                    il.InsertAfter(s, il.Create(OpCodes.Pop)); il.InsertAfter(s, il.Create(OpCodes.Pop));
                }
                count("behaviour: EnvironmentLight.ClearBind SetColor x2 -> no-op");
            }
        }

        // SoundCompositionPlayer: wrap the loop counter with >=, and skip layers whose LoopsToPlay is too short.
        var scp = module.GetTypes().FirstOrDefault(t => t.FullName == "SoundCompositionPlayer");
        if (scp == null) Fail("SoundCompositionPlayer not found");
        else
        {
            int wraps = 0, guards = 0;
            MethodDefinition? listGet = null;
            foreach (var m in scp.Methods.Where(m => m.HasBody))
            {
                m.Body.SimplifyMacros();
                foreach (var ins in m.Body.Instructions.ToList())
                {
                    // m_loop == LoopCount  (ldfld LoopCount; bne.un skip)  ->  m_loop >= LoopCount  (blt skip)
                    if (ins.Operand is FieldReference f && f.Name == "LoopCount" && ins.Next.OpCode == OpCodes.Bne_Un &&
                        ins.Previous?.Previous?.Previous?.Operand is FieldReference f2 && f2.Name == "m_loop")
                    { ins.Next.OpCode = OpCodes.Blt; wraps++; }
                    // LoopsToPlay[m_loop]  ->  OriPortPatched.ListGet(LoopsToPlay, m_loop)  (false when out of range)
                    if (ins.OpCode == OpCodes.Callvirt && ins.Operand is MethodReference get && get.Name == "get_Item" &&
                        ins.Previous?.Operand is FieldReference lf && lf.Name == "m_loop" &&
                        ins.Previous.Previous?.Previous?.Operand is FieldReference pf && pf.Name == "LoopsToPlay")
                    {
                        listGet ??= ListGetHelper(module, get);
                        ins.OpCode = OpCodes.Call; ins.Operand = listGet; guards++;
                    }
                }
            }
            if (wraps != 1 || guards != 1) Fail($"SoundCompositionPlayer: {wraps} loop wraps / {guards} list reads, expected 1/1");
            else count("behaviour: SoundCompositionPlayer loop >= and LoopsToPlay range guard");
        }

        // AchievementsLogic (end-of-game coroutine): StoreStats only when Steam is there.
        {
            int n = 0;
            foreach (var m in module.GetTypes().Where(t => t.FullName.StartsWith("AchievementsLogic", StringComparison.Ordinal))
                         .SelectMany(t => t.Methods).Where(m => m.HasBody))
            {
                m.Body.SimplifyMacros();
                foreach (var store in Calls(m, "ManagedSteam.IStats", "StoreStats"))
                {
                    var getStats = store.Previous; var getSteam = getStats?.Previous; var pop = store.Next;
                    if (getSteam?.Operand is not MethodReference gs || gs.Name != "get_SteamInterface" || pop.OpCode != OpCodes.Pop)
                    { Fail("AchievementsLogic: StoreStats call not in the expected shape"); continue; }
                    var il = m.Body.GetILProcessor();
                    // get_SteamInterface; dup; brtrue stats; pop; br after; stats: get_Stats; StoreStats; pop; after:
                    var dup = il.Create(OpCodes.Dup); var brt = il.Create(OpCodes.Brtrue, getStats);
                    var pop2 = il.Create(OpCodes.Pop); var br = il.Create(OpCodes.Br, pop.Next);
                    il.InsertAfter(getSteam, dup); il.InsertAfter(dup, brt); il.InsertAfter(brt, pop2); il.InsertAfter(pop2, br);
                    n++;
                }
            }
            if (n != 1) Fail($"AchievementsLogic: {n} unguarded StoreStats calls patched, expected 1");
            else count("behaviour: AchievementsLogic StoreStats null guard");
        }

        // MultiplatformVideoPlayer.Perform: GetComponent<WindowsVideoPlayer>() -> new OriPortVideoAdapter(OriPortVideoPlayer.For(go)).
        if (Method("MultiplatformVideoPlayer", "Perform") is { } perform)
        {
            var gets = perform.Body.Instructions.Where(i => i.Operand is GenericInstanceMethod g && g.Name == "GetComponent" &&
                g.GenericArguments.Count == 1 && g.GenericArguments[0].Name == "WindowsVideoPlayer").ToList();
            if (gets.Count != 1) Fail($"MultiplatformVideoPlayer.Perform: {gets.Count} GetComponent<WindowsVideoPlayer>, expected 1");
            else
            {
                var player = Rt("OriPortVideoPlayer");
                var adapter = VideoAdapter(module, player);
                var il = perform.Body.GetILProcessor();
                gets[0].OpCode = OpCodes.Call; gets[0].Operand = Static(player, "For", player, Unity("GameObject"));
                il.InsertAfter(gets[0], il.Create(OpCodes.Newobj, adapter.Methods.First(m => m.IsConstructor)));
                count("behaviour: MultiplatformVideoPlayer -> OriPortVideoAdapter(OriPortVideoPlayer)");
            }
        }

        // OutputFolder: saves in the app's folder; AppData and the build output folder writable on phones.
        if (Method("OutputFolder", "get_PlayerDataFolderPath") is { } pdf)
        {
            var il = pdf.Body.GetILProcessor();
            Prepend(pdf, il.Create(OpCodes.Call, Static(paths, "get_Saves", ts.String)), il.Create(OpCodes.Ret));
            count("behaviour: OutputFolder.PlayerDataFolderPath -> OriPortPaths.Saves");
        }
        if (Method("OutputFolder", "get_AppData") is { } appData)
        {
            var il = appData.Body.GetILProcessor();
            Prepend(appData, il.Create(OpCodes.Call, Static(app, "get_isMobilePlatform", ts.Boolean)),
                Instruction.Create(OpCodes.Brfalse, appData.Body.Instructions[0]),
                il.Create(OpCodes.Call, Static(app, "get_persistentDataPath", ts.String)), il.Create(OpCodes.Ret));
            count("behaviour: OutputFolder.AppData -> persistentDataPath on phones");
        }
        if (Method("OutputFolder", "get_BuildOutputPath") is { } bop)
        {
            var dp = Calls(bop, "UnityEngine.Application", "get_dataPath");
            if (dp.Count != 1) Fail($"OutputFolder.BuildOutputPath: {dp.Count} dataPath reads, expected 1");
            else { dp[0].Operand = Static(paths, "get_WritableDataPath", ts.String); count("behaviour: OutputFolder.BuildOutputPath -> OriPortPaths.WritableDataPath"); }
        }

        // WindowManager.Update: Win32 window checks only on Windows.
        if (Method("WindowManager", "Update") is { } wmUpdate)
        {
            var il = wmUpdate.Body.GetILProcessor();
            Prepend(wmUpdate, il.Create(OpCodes.Call, Static(paths, "get_IsWindows", ts.Boolean)),
                Instruction.Create(OpCodes.Brtrue, wmUpdate.Body.Instructions[0]), il.Create(OpCodes.Ret));
            count("behaviour: WindowManager.Update only on Windows");
        }

        // XboxControllerInput.GetAxis/GetButton: `if (OriPortVirtualPad.TryGetX(i, out v)) return v;` first.
        foreach (var (name, valueType, hook) in new[] { ("GetAxis", ts.Single, "TryGetAxis"), ("GetButton", ts.Boolean, "TryGetButton") })
            if (Method("SmartInput.XboxControllerInput", name) is { } get)
            {
                var v = new VariableDefinition(valueType); get.Body.Variables.Add(v);
                var il = get.Body.GetILProcessor();
                Prepend(get, il.Create(OpCodes.Ldarg, get.Parameters[0]), il.Create(OpCodes.Ldloca, v),
                    il.Create(OpCodes.Call, Static(pad, hook, ts.Boolean, ts.Int32, new ByReferenceType(valueType))),
                    Instruction.Create(OpCodes.Brfalse, get.Body.Instructions[0]),
                    il.Create(OpCodes.Ldloc, v), il.Create(OpCodes.Ret));
                count($"behaviour: XboxControllerInput.{name} reads OriPortVirtualPad first");
            }

        // The finger as the mouse (menus, map): the game's mouse reads -> OriPortPointer.
        {
            var pointer = Rt("OriPortPointer"); var v3 = Unity("Vector3", valueType: true);
            void Mouse(string type, string method, string from, string to, TypeReference ret, int expected, params TypeReference[] ps)
            {
                if (Method(type, method, ps.Length > 0 && type == "MoonInput" ? 1 : -1) is not { } m) return;
                var calls = Calls(m, "UnityEngine.Input", from);
                if (calls.Count != expected) { Fail($"{type}.{method}: {calls.Count} Input.{from} calls, expected {expected}"); return; }
                foreach (var c in calls) c.Operand = Static(pointer, to, ret, ps);
                count($"behaviour: {type}.{method} {from} -> OriPortPointer");
            }
            Mouse("PlayerInput", "FixedUpdate", "get_mousePosition", "get_MousePosition", v3, 1);
            Mouse("MoonInput", "get_anyKey", "get_anyKey", "get_AnyKey", ts.Boolean, 1);
            Mouse("MoonInput", "GetKey", "GetKey", "GetKey", ts.Boolean, 1, Unity("KeyCode", valueType: true));
            Mouse("ResumeGameController", "PCFixedUpdate", "get_anyKey", "get_AnyKey", ts.Boolean, 1);
            Mouse("GameMapTransitionManager", "Update", "GetAxis", "GetAxis", ts.Single, 1, ts.String);
        }
        // The Resolution option -> OriPortScreen: the phone's own sizes.
        {
            var screen = Rt("OriPortScreen");
            void To(string type, string method, string from, string to, TypeReference ret, params TypeReference[] ps)
            {
                if (Method(type, method) is not { } m) return;
                var calls = Calls(m, "UnityEngine.Screen", from);
                if (calls.Count != 1) { Fail($"{type}.{method}: {calls.Count} Screen.{from} calls, expected 1"); return; }
                calls[0].Operand = Static(screen, to, ret, ps);
                count($"behaviour: {type}.{method} {from} -> OriPortScreen");
            }
            To("ResolutionOptions", "Awake", "get_resolutions", "get_Resolutions", new ArrayType(Unity("Resolution", valueType: true)));
            To("GameSettings", "set_Resolution", "SetResolution", "Set", ts.Void, ts.Int32, ts.Int32, ts.Boolean);
            To("GameSettings", "set_Fullscreen", "set_fullScreen", "SetFullScreen", ts.Void, ts.Boolean);
            if (Method("ResolutionOptions", "GetAspectRatio") is { } label)
            {
                var il = label.Body.GetILProcessor();
                Prepend(label, il.Create(OpCodes.Call, Static(screen, "get_Phone", ts.Boolean)), Instruction.Create(OpCodes.Brfalse, label.Body.Instructions[0]),
                    il.Create(OpCodes.Ldarg, label.Parameters[0]), il.Create(OpCodes.Call, Static(screen, "Label", ts.String, Unity("Vector2", valueType: true))), il.Create(OpCodes.Ret));
                count("behaviour: ResolutionOptions.GetAspectRatio -> OriPortScreen on a phone");
            }
        }
        // Application.runInBackground = ... : not on a phone (losing focus froze the game).
        {
            int n = 0;
            foreach (var m in module.GetTypes().SelectMany(t => t.Methods).Where(m => m.HasBody))
                foreach (var ins in m.Body.Instructions)
                    if (ins.Operand is MethodReference mr && mr.Name == "set_runInBackground" && mr.DeclaringType.FullName == "UnityEngine.Application")
                    { ins.Operand = Static(Rt("OriPortScreen"), "SetRunInBackground", ts.Void, ts.Boolean); n++; }
            if (n != 3 && module.GetType("GameController") != null) Fail($"runInBackground: {n} writes, expected 3"); else count($"behaviour: runInBackground left alone on a phone ({n} writes)");
        }
        // Prompts show the touch controls: ProcessString(s) starts with s = OriPortTouchUi.Prompt(s).
        if (Method("MessageParserUtility", "ProcessString") is { } prompt)
        {
            var il = prompt.Body.GetILProcessor();
            Prepend(prompt, il.Create(OpCodes.Ldarg, prompt.Parameters[0]), il.Create(OpCodes.Call, Static(Rt("OriPortTouchUi"), "Prompt", ts.String, ts.String)),
                il.Create(OpCodes.Starg, prompt.Parameters[0]));
            count("behaviour: prompts name the touch controls");
        }

        // XboxControllerManager: no XInput polling where the virtual pad is the only source; rumble goes to it.
        foreach (var (method, call) in new[] { ("Awake", "StartPolling"), ("OnDestroy", "StopPolling") })
            if (Method("Core.Devices.XboxControllerManager", method) is { } m)
            {
                var calls = Calls(m, "J2i.Net.XInputWrapper.XboxController", call);
                if (calls.Count != 1) Fail($"XboxControllerManager.{method}: {calls.Count} {call} calls, expected 1");
                else { GuardCall(m, calls[0], padExclusive); count($"behaviour: XboxControllerManager.{method} {call} skipped when the pad is exclusive"); }
            }
        if (Method("Core.Devices.XboxControllerManager", "SetCurrentMotorVibration") is { } vib)
        {
            var il = vib.Body.GetILProcessor();
            Prepend(vib, il.Create(OpCodes.Call, padExclusive), Instruction.Create(OpCodes.Brfalse, vib.Body.Instructions[0]),
                il.Create(OpCodes.Ldarg, vib.Parameters[1]),
                il.Create(OpCodes.Call, Static(pad, "Vibrate", ts.Void, Unity("Vector2", valueType: true))), il.Create(OpCodes.Ret));
            count("behaviour: XboxControllerManager rumble -> OriPortVirtualPad.Vibrate when exclusive");
        }

        foreach (var t in module.GetTypes())
            foreach (var m in t.Methods.Where(m => m.HasBody)) m.Body.OptimizeMacros();
        return failures;
    }

    // static bool OriPortPatched.ListGet(List<bool> list, int i) => i < list.Count && list[i];
    static MethodDefinition ListGetHelper(ModuleDefinition module, MethodReference getItem)
    {
        var ts = module.TypeSystem;
        var host = module.GetType("OriPortPatched");
        if (host == null)
        {
            host = new TypeDefinition("", "OriPortPatched", TypeAttributes.Public | TypeAttributes.Abstract | TypeAttributes.Sealed |
                TypeAttributes.Class | TypeAttributes.BeforeFieldInit, ts.Object);
            module.Types.Add(host);
        }
        var listType = getItem.DeclaringType;
        var m = new MethodDefinition("ListGet", MethodAttributes.Public | MethodAttributes.Static | MethodAttributes.HideBySig, ts.Boolean);
        m.Parameters.Add(new ParameterDefinition("list", ParameterAttributes.None, listType));
        m.Parameters.Add(new ParameterDefinition("i", ParameterAttributes.None, ts.Int32));
        var il = m.Body.GetILProcessor();
        var no = il.Create(OpCodes.Ldc_I4_0);
        il.Emit(OpCodes.Ldarg_1); il.Emit(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Callvirt, new MethodReference("get_Count", ts.Int32, listType) { HasThis = true });
        il.Emit(OpCodes.Bge, no);
        il.Emit(OpCodes.Ldarg_0); il.Emit(OpCodes.Ldarg_1); il.Emit(OpCodes.Callvirt, getItem); il.Emit(OpCodes.Ret);
        il.Append(no); il.Emit(OpCodes.Ret);
        m.Body.OptimizeMacros();
        host.Methods.Add(m);
        return m;
    }

    // The game's IVideoPlayer forwarding to OriPortVideoPlayer. Same class as unity/Assets/OriPort/GameGlue/
    // OriPortVideoAdapter.cs (the PC project compiles that one); keep the two in step.
    static TypeDefinition VideoAdapter(ModuleDefinition module, TypeReference player)
    {
        var ts = module.TypeSystem;
        var iface = module.GetType("IVideoPlayer") ?? throw new InvalidOperationException("IVideoPlayer not in the game DLL");
        var onDelegate = module.GetType("OnDelegate") ?? throw new InvalidOperationException("OnDelegate not in the game DLL");
        var action = new TypeReference("System", "Action", module, ts.CoreLibrary);
        var t = new TypeDefinition("", "OriPortVideoAdapter", TypeAttributes.Public | TypeAttributes.Class | TypeAttributes.BeforeFieldInit, ts.Object);
        t.Interfaces.Add(new InterfaceImplementation(iface));
        module.Types.Add(t);
        var fPlayer = new FieldDefinition("m_Player", FieldAttributes.Private | FieldAttributes.InitOnly, player);
        var fFinished = new FieldDefinition("m_Finished", FieldAttributes.Private, onDelegate);
        t.Fields.Add(fPlayer); t.Fields.Add(fFinished);

        MethodReference P(string name, TypeReference ret, params TypeReference[] ps)
        {
            var r = new MethodReference(name, ret, player) { HasThis = true };
            foreach (var p in ps) r.Parameters.Add(new ParameterDefinition(p));
            return r;
        }
        MethodDefinition Def(string name, TypeReference ret, MethodAttributes extra, Action<ILProcessor, MethodDefinition> body, params TypeReference[] ps)
        {
            var m = new MethodDefinition(name, MethodAttributes.HideBySig | extra, ret);
            foreach (var p in ps) m.Parameters.Add(new ParameterDefinition(p));
            body(m.Body.GetILProcessor(), m);
            t.Methods.Add(m);
            return m;
        }
        const MethodAttributes Impl = MethodAttributes.Public | MethodAttributes.Final | MethodAttributes.Virtual | MethodAttributes.NewSlot;

        var fire = Def("Fire", ts.Void, MethodAttributes.Private, (il, _) =>
        {
            var invoke = il.Create(OpCodes.Callvirt, new MethodReference("Invoke", ts.Void, onDelegate) { HasThis = true });
            il.Emit(OpCodes.Ldarg_0); il.Emit(OpCodes.Ldfld, fFinished); il.Emit(OpCodes.Dup);
            il.Emit(OpCodes.Brtrue_S, invoke); il.Emit(OpCodes.Pop); il.Emit(OpCodes.Ret);
            il.Append(invoke); il.Emit(OpCodes.Ret);
        });
        Def(".ctor", ts.Void, MethodAttributes.Public | MethodAttributes.SpecialName | MethodAttributes.RTSpecialName, (il, _) =>
        {
            il.Emit(OpCodes.Ldarg_0); il.Emit(OpCodes.Call, new MethodReference(".ctor", ts.Void, ts.Object) { HasThis = true });
            il.Emit(OpCodes.Ldarg_0); il.Emit(OpCodes.Ldarg_1); il.Emit(OpCodes.Stfld, fPlayer);
            var actionCtor = new MethodReference(".ctor", ts.Void, action) { HasThis = true };
            actionCtor.Parameters.Add(new ParameterDefinition(ts.Object)); actionCtor.Parameters.Add(new ParameterDefinition(ts.IntPtr));
            il.Emit(OpCodes.Ldarg_1); il.Emit(OpCodes.Ldarg_0); il.Emit(OpCodes.Ldftn, fire); il.Emit(OpCodes.Newobj, actionCtor);
            il.Emit(OpCodes.Callvirt, P("set_OnPlaybackFinished", ts.Void, action));
            il.Emit(OpCodes.Ret);
        }, player);
        Def("get_OnPlaybackFinished", onDelegate, Impl | MethodAttributes.SpecialName, (il, _) =>
        { il.Emit(OpCodes.Ldarg_0); il.Emit(OpCodes.Ldfld, fFinished); il.Emit(OpCodes.Ret); });
        Def("set_OnPlaybackFinished", ts.Void, Impl | MethodAttributes.SpecialName, (il, _) =>
        { il.Emit(OpCodes.Ldarg_0); il.Emit(OpCodes.Ldarg_1); il.Emit(OpCodes.Stfld, fFinished); il.Emit(OpCodes.Ret); }, onDelegate);
        Def("set_Filename", ts.Void, Impl | MethodAttributes.SpecialName, (il, _) =>
        { il.Emit(OpCodes.Ldarg_0); il.Emit(OpCodes.Ldfld, fPlayer); il.Emit(OpCodes.Ldarg_1); il.Emit(OpCodes.Callvirt, P("set_Filename", ts.Void, ts.String)); il.Emit(OpCodes.Ret); }, ts.String);
        foreach (var (name, ret) in new[] { ("get_IsPlaying", ts.Boolean), ("get_IsPaused", ts.Boolean), ("Play", ts.Void), ("Pause", ts.Void), ("Stop", ts.Void) })
            Def(name, ret, Impl | (name.StartsWith("get_") ? MethodAttributes.SpecialName : 0), (il, _) =>
            { il.Emit(OpCodes.Ldarg_0); il.Emit(OpCodes.Ldfld, fPlayer); il.Emit(OpCodes.Callvirt, P(name, ret)); il.Emit(OpCodes.Ret); });
        return t;
    }
}
