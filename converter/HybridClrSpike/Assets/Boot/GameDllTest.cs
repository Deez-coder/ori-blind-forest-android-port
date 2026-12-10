// OriPort converter spike (D15), step 3e: load the player's IL-patched game DLLs (Ori DE, Unity 5.3 -> 2022) with
// HybridCLR in an IL2CPP Android app whose own code is OriPort's runtime and Compat stand-ins, and exercise them.
// GPL-3.0-or-later.
//
// The DLLs come from StreamingAssets/game/<name>.dll.bytes (written by the converter's `ilpatch`; private files, not
// in the repo). Results go to the log ("[GAME]" lines), the screen and persistentDataPath/game-dll-test.txt.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;

public class GameDllTest : MonoBehaviour
{
    // Dependency order: plugins first, the game last.
    static readonly string[] Order =
    {
        "LibTessDotNet", "LostPolygon.SpriteSharp.Clipper", "J2i.Net.XInputWrapper", "SteamworksManaged",
        "Assembly-CSharp-firstpass", "Assembly-CSharp", "OriPort.Glue",
    };

    // Must match HclrBuild.AotMetadata.
    static readonly string[] AotMetadata = { "mscorlib", "System", "System.Core", "UnityEngine.CoreModule" };

    readonly StringBuilder m_Report = new StringBuilder();
    int m_Errors;
    Vector2 m_Scroll;

// Step 6: start the game itself (with a file named "boot" in persistentDataPath): load every converted bundle, then
    // the game's first scene, and report what it does.
    bool m_Boot;
    // Test only: a file named "all-abilities" gives Ori everything, to try every touch button (back up the saves first).
    IEnumerator AllAbilities(Assembly game)
    {
        var sein = game.GetType("Game.Characters").GetField("Sein");
        while (true)
        {
            yield return new WaitForSecondsRealtime(2f);
            var s = sein.GetValue(null) as Component;
            if (s == null) continue;
            var abilities = s.GetType().GetField("PlayerAbilities").GetValue(s);
            if (abilities == null) continue;
            abilities.GetType().GetMethod("SetAllAbilitys").Invoke(abilities, new object[] { true });
            var energy = s.GetType().GetField("Energy").GetValue(s);
            energy.GetType().GetField("Max").SetValue(energy, 9f);
            energy.GetType().GetField("Current").SetValue(energy, 9f);
        }
    }

    IEnumerator BootGame(Assembly game)
    {
        m_Boot = true;
        if (File.Exists(Path.Combine(Application.persistentDataPath, "all-abilities"))) StartCoroutine(AllAbilities(game));
        DontDestroyOnLoad(gameObject);
        Screen.orientation = ScreenOrientation.LandscapeLeft;
        var errors = new Dictionary<string, int>();
        Application.logMessageReceived += (m, st, ty) =>
        {
            if (ty != LogType.Error && ty != LogType.Exception || m.StartsWith("[GAME]")) return;
            string at = string.Join(" < ", (st ?? "").Split('\n').Where(l => l.Length > 1).Take(3).Select(l => l.Split('(')[0].Trim()));
            string k = (m.Length > 110 ? m.Substring(0, 110) : m).Replace('\n', ' ') + " @ " + at;
            errors[k] = errors.TryGetValue(k, out int n) ? n + 1 : 1;
        };
        Physics.defaultSolverIterations = 2;
        Log($"     settings: gravity {Physics.gravity.y}, step {Time.fixedDeltaTime:0.0000}, player layer {LayerMask.NameToLayer("player")}, hits triggers {Physics.queriesHitTriggers}, player/platform ignored {Physics.GetIgnoreLayerCollision(9, 19)}");
        string dir = Application.persistentDataPath; int count = 0;
        foreach (var l in MemoryReport.Lines().Take(1)) Log("before bundles: " + l);
        float t00 = Time.realtimeSinceStartup;
        if (!OriPortScenes.Init(dir)) { Log("FAIL no converted game data"); yield break; }
        count = OriPortScenes.OpenCount;
        foreach (var l in MemoryReport.Lines().Take(1)) Log($"after bundles ({Time.realtimeSinceStartup - t00:0.0} s): " + l);
        Log($"ok   boot: {count} bundles open");
        OriPortScenes.LoadLevel("loadBootstrap");
        var gsm = game.GetType("GameStateMachine");
        for (int i = 0; i < 30; i++)
        {
            if (i == 8) foreach (var l in MemoryReport.Lines()) Log(l);
            float until = Time.realtimeSinceStartup + 2f; int frames = 0; float t0 = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup < until) { frames++; yield return null; }
            object state = null;
            try { var inst = gsm.GetProperty("Instance", BindingFlags.Static | BindingFlags.Public)?.GetValue(null) ?? gsm.GetField("Instance", BindingFlags.Static | BindingFlags.Public)?.GetValue(null); if (inst != null) state = gsm.GetProperty("CurrentState")?.GetValue(inst) ?? gsm.GetField("CurrentState")?.GetValue(inst); } catch { }
            var loadedScenes = Enumerable.Range(0, UnityEngine.SceneManagement.SceneManager.sceneCount).Select(k => UnityEngine.SceneManagement.SceneManager.GetSceneAt(k)).Where(x => x.isLoaded).Select(x => x.name);
            Log($"     {(i + 1) * 2,3} s: scenes {string.Join("+", loadedScenes)}; state {state ?? "-"}; cameras {Camera.allCamerasCount}; objects {FindObjectsOfType<Transform>().Length}; {frames / (Time.realtimeSinceStartup - t0):0} fps; errors {errors.Values.Sum()} ({errors.Count} distinct)");
        }
        foreach (var kv in errors.OrderByDescending(kv => kv.Value).Take(25)) Log($"     error {kv.Value}x {kv.Key}");
        Log($"done; boot errors: {errors.Values.Sum()}");
        while (true)
        {
            foreach (var l in MemoryReport.Lines()) Log(l);
            // Measurement only: how much nothing uses any more (the game unloads that itself at some fades).
            for (int k = 0; k < UnityEngine.SceneManagement.SceneManager.sceneCount; k++)
            { var sc = UnityEngine.SceneManagement.SceneManager.GetSceneAt(k); Log($"  scene {sc.name}: {sc.rootCount} roots{(sc.rootCount > 0 && sc.isLoaded ? ": " + string.Join(", ", sc.GetRootGameObjects().Take(6).Select(g => g.name + (g.activeSelf ? "" : " (off)"))) : "")}"); }
            yield return Resources.UnloadUnusedAssets();
            foreach (var l in MemoryReport.Lines()) Log("after unloading unused: " + l);
            yield break;       // once: repeating it would stutter
        }
    }

    // Step 5d: converted audio clips. All must load; a few are played (very quietly) and must produce sound.
    IEnumerator AudioTest()
    {
        var clips = Resources.FindObjectsOfTypeAll<AudioClip>();
        if (clips.Length == 0) { Log("     no audio clips loaded"); yield break; }
        Array.Sort(clips, (x, y) => string.CompareOrdinal(x.name, y.name));
        int loaded = 0, failed = 0; var bad = new List<string>();
        foreach (var c in clips) if (c.loadType != AudioClipLoadType.Streaming) c.LoadAudioData();
        float end = Time.realtimeSinceStartup + 15f;
        while (Time.realtimeSinceStartup < end && Array.Exists(clips, c => c.loadState == AudioDataLoadState.Loading)) yield return null;
        foreach (var c in clips)
            if (c.loadState == AudioDataLoadState.Failed || c.loadState == AudioDataLoadState.Unloaded && c.loadType != AudioClipLoadType.Streaming) {   // FMOD refusals end as Unloaded
                failed++; if (bad.Count < 5) bad.Add(c.name); }
            else if (c.loadState == AudioDataLoadState.Loaded) loaded++;
        Log($"{(failed == 0 ? "ok  " : "FAIL")} audio clips: {clips.Length}, {loaded} loaded, {failed} failed {string.Join(", ", bad)}");
        var go = new GameObject("audioTest");
        if (FindObjectOfType<AudioListener>() == null) go.AddComponent<AudioListener>();
        var src = go.AddComponent<AudioSource>(); src.volume = 0.02f; src.spatialBlend = 0f; src.ignoreListenerPause = true;
        AudioListener.pause = false;
        var pick = new List<AudioClip>(); int streams = 0;
        foreach (var c in clips) if (c.loadType == AudioClipLoadType.Streaming && streams++ < 4) pick.Add(c);
        for (int i = 0; i < 12; i++) { var c = clips[i * clips.Length / 12]; if (!pick.Contains(c)) pick.Add(c); }
        int sounded = 0; var silent = new List<string>(); var buf = new float[1024];
        foreach (var c in pick)
        {
            src.clip = c; src.Play(); float peak = 0, until = Time.realtimeSinceStartup + 0.8f;
            while (Time.realtimeSinceStartup < until) { yield return null; src.GetOutputData(buf, 0); foreach (float x in buf) peak = Mathf.Max(peak, Mathf.Abs(x)); }
            src.Stop();
            if (peak > 1e-5f) sounded++; else silent.Add($"{c.name} ({c.length:0.0} s, {c.loadType})");
        }
        Log($"{(sounded == pick.Count ? "ok  " : "FAIL")} audio playback: {sounded} of {pick.Count} clips produced sound ({streams} streaming in total){(silent.Count > 0 ? "; silent: " + string.Join(", ", silent) : "")}");
        Destroy(go);
    }

        void Log(string line)
    {
        Debug.Log("[GAME] " + line);
        m_Report.AppendLine(line);
    }

    void OnEnable() => Application.logMessageReceived += OnLog;
    void OnDisable() => Application.logMessageReceived -= OnLog;
    void OnLog(string msg, string stack, LogType type)
    {
        if ((type == LogType.Exception || type == LogType.Error) && !msg.StartsWith("[GAME]")) m_Errors++;
    }

    IEnumerator Start()
    {
        Log($"start: {Application.platform}, {SystemInfo.deviceModel}");
        // Supplementary metadata for generic code over AOT types that only the game instantiates
        // (e.g. Dictionary<UberShaderCategory, Color>): the app's own stripped AOT DLLs, written at app build time.
        foreach (var aot in AotMetadata)
        {
            byte[] meta = null;
            yield return Read("aot/" + aot + ".dll.bytes", b => meta = b);
            if (meta == null) { Log($"FAIL missing aot/{aot}"); continue; }
            var err = HybridCLR.RuntimeApi.LoadMetadataForAOTAssembly(meta, HybridCLR.HomologousImageMode.SuperSet);
            Log($"{(err == HybridCLR.LoadImageErrorCode.OK ? "ok  " : "FAIL")} AOT metadata {aot}: {err}");
        }

        var loaded = new Dictionary<string, Assembly>();
        foreach (var name in Order)
        {
            byte[] bytes = null;
            yield return Read("game/" + name + ".dll.bytes", b => bytes = b);
            if (bytes == null) { Log($"FAIL missing {name}"); yield break; }
            try { loaded[name] = Assembly.Load(bytes); Log($"ok   loaded {name} ({bytes.Length / 1024} KB)"); }
            catch (Exception e) { Log($"FAIL load {name}: {e.GetType().Name}: {e.Message}"); yield break; }
        }
        var game = loaded["Assembly-CSharp"];
        loaded["OriPort.Glue"].GetType("OriPortTouchState").GetMethod("Install").Invoke(null, null);
        if (File.Exists(Path.Combine(Application.persistentDataPath, "boot"))) { StartCoroutine(BootGame(game)); yield break; }

        Type[] types = null;
        Check("all game types load", () =>
        {
            try { types = game.GetTypes(); }
            catch (ReflectionTypeLoadException e)
            {
                types = e.Types.Where(t => t != null).ToArray();
                foreach (var le in e.LoaderExceptions.Take(20)) Log("     loader: " + le.Message);
                throw new Exception($"{e.LoaderExceptions.Length} types failed");
            }
            return $"{types.Length} types";
        });
        if (types == null) yield break;
        Type T(string n) => game.GetType(n, true);

        // Hooks into OriPort.Runtime (behaviour fixes).
        Check("OutputFolder.PlayerDataFolderPath -> OriPortPaths.Saves", () => (string)T("OutputFolder").GetProperty("PlayerDataFolderPath").GetValue(null));
        Check("OutputFolder.AppData", () => (string)T("OutputFolder").GetProperty("AppData").GetValue(null));
        Check("OutputFolder.BuildOutputPath", () => (string)T("OutputFolder").GetProperty("BuildOutputPath").GetValue(null));
        Check("OriPortPatched.ListGet (generic AOT List<bool>)", () =>
        {
            var m = T("OriPortPatched").GetMethod("ListGet");
            var list = new List<bool> { true };
            bool a = (bool)m.Invoke(null, new object[] { list, 0 }), b = (bool)m.Invoke(null, new object[] { list, 5 });
            if (!a || b) throw new Exception($"got {a}/{b}, expected True/False");
            return "True/False";
        });
        Check("XboxControllerInput.GetButton -> OriPortVirtualPad", () =>
        {
            var t = T("SmartInput.XboxControllerInput");
            var button = Enum.ToObject(t.GetNestedType("Button"), 0);
            return t.GetMethod("GetButton").Invoke(null, new object[] { button, -1 }).ToString();
        });
        Check("OriPortVideoAdapter implements IVideoPlayer", () =>
            T("IVideoPlayer").IsAssignableFrom(T("OriPortVideoAdapter")) ? "yes" : throw new Exception("no"));
        yield return null;

        // Every static constructor in the game (static field initialisers: collections, colours, lookup tables).
        int ok = 0; var failed = new List<string>();
        foreach (var t in types)
        {
            if (t.IsGenericTypeDefinition) continue;
            try { RuntimeHelpers.RunClassConstructor(t.TypeHandle); ok++; }
            catch (Exception e) { failed.Add($"{t.FullName}: {Inner(e)}"); }
        }
        Log($"{(failed.Count == 0 ? "ok  " : "FAIL")} static constructors: {ok} ran, {failed.Count} failed");
        foreach (var f in failed.Take(30)) Log("     " + f);
        yield return null;

        // Every game MonoBehaviour added to an inactive object: Unity has to accept the interpreted type, its
        // serialized layout and its [RequireComponent] attributes (type arguments retargeted by ilpatch).
        var holder = new GameObject("holder"); holder.SetActive(false);
        var mbType = typeof(MonoBehaviour);
        var behaviours = types.Where(t => mbType.IsAssignableFrom(t) && !t.IsAbstract && !t.IsGenericTypeDefinition).ToList();
        ok = 0; failed.Clear();
        foreach (var t in behaviours)
        {
            var go = new GameObject(t.Name); go.transform.SetParent(holder.transform, false);
            try { if (go.AddComponent(t) != null) ok++; else failed.Add(t.FullName + ": AddComponent returned null"); }
            catch (Exception e) { failed.Add($"{t.FullName}: {Inner(e)}"); }
        }
        Log($"{(failed.Count == 0 ? "ok  " : "FAIL")} MonoBehaviours added: {ok} of {behaviours.Count}");
        foreach (var f in failed.Take(30)) Log("     " + f);
        Destroy(holder);
        yield return null;

        // One game behaviour live (Update runs): WindowManager returns early off Windows (behaviour fix).
        int errorsBefore = m_Errors;
        var live = new GameObject("live");
        Check("WindowManager runs (Update for 30 frames)", () => live.AddComponent(T("WindowManager")) != null ? "added" : throw new Exception("null"));
        for (int i = 0; i < 30; i++) yield return null;
        Log($"{(m_Errors == errorsBefore ? "ok  " : "FAIL")} errors logged while running: {m_Errors - errorsBefore}");

        // Step 4: a converter-written bundle with the game's own components (converter `prefab ... <Managed>`).
        byte[] bundleBytes = null;
        yield return Read("game/converted.bundle", b => bundleBytes = b);
        if (bundleBytes != null)
        {
            errorsBefore = m_Errors;
            var ab = AssetBundle.LoadFromMemory(bundleBytes);
            var prefab = ab != null ? ab.LoadAllAssets<GameObject>().FirstOrDefault() : null;
            if (prefab == null) Log("FAIL converted bundle: no prefab");
            else
            {
                var inst = Instantiate(prefab);
                int missing = 0, gameComponents = 0;
                foreach (var mb in inst.GetComponentsInChildren<MonoBehaviour>(true).Concat(new MonoBehaviour[0]))
                {
                    gameComponents++;
                    string json = JsonUtility.ToJson(mb);
                    Log($"     {mb.gameObject.name}: {mb.GetType().FullName} {(json.Length > 160 ? json.Substring(0, 160) + "..." : json)}");
                }
                foreach (var t in inst.GetComponentsInChildren<Transform>(true))
                    foreach (var c in t.GetComponents<Component>()) if (c == null) missing++;
                Log($"{(missing == 0 && gameComponents > 0 ? "ok  " : "FAIL")} converted prefab {prefab.name}: {gameComponents} game components, {missing} missing scripts");

                // Play it the way the game does: TimelineSequence.AnimatorDriver.Restart(); the squirrel should move.
                var timeline = inst.GetComponentsInChildren<MonoBehaviour>(true).FirstOrDefault(m => m.GetType().Name == "TimelineSequence");
                var moving = inst.transform.childCount > 0 ? inst.transform.GetChild(0) : inst.transform;
                if (timeline != null)
                {
                    Vector3 p0 = moving.localPosition; Quaternion r0 = moving.localRotation;
                    Check("TimelineSequence.AnimatorDriver.Restart()", () =>
                    {
                        var driver = timeline.GetType().GetProperty("AnimatorDriver").GetValue(timeline);
                        driver.GetType().GetMethod("Restart", Type.EmptyTypes).Invoke(driver, null);
                        return "started";
                    });
                    float until = Time.time + 1.5f;
                    while (Time.time < until) yield return null;
                    Log($"{(moving.localPosition != p0 || moving.localRotation != r0 ? "ok  " : "FAIL")} {moving.name} animated: moved {(moving.localPosition - p0).magnitude:0.000}, turned {Quaternion.Angle(r0, moving.localRotation):0.0} deg");
                }
            }
            Log($"{(m_Errors == errorsBefore ? "ok  " : "FAIL")} errors logged by the converted prefab: {m_Errors - errorsBefore}");
        }

        // Step 5: a converted scene bundle (converter `scene`), pushed to persistentDataPath/scene.bundle, loaded with
        // the game's own call (Application.LoadLevelAdditiveAsync by name).
        string scenePath = Path.Combine(Application.persistentDataPath, "scene.bundle");
        if (File.Exists(scenePath))
        {
            errorsBefore = m_Errors;
            var counter = new Dictionary<string, int>();
            Application.LogCallback count = (m, st, ty) =>
            {
                if (ty != LogType.Error && ty != LogType.Exception || m.StartsWith("[GAME]")) return;
                string k = m.Length > 120 ? m.Substring(0, 120) : m;
                counter[k] = counter.TryGetValue(k, out int n) ? n + 1 : 1;
            };
            Application.logMessageReceived += count;
            float t0 = Time.realtimeSinceStartup;
            // Shared bundles first (converter `shared`: sharedassetsN / resources): the level points into them.
            string sharedDir = Path.Combine(Application.persistentDataPath, "shared");
            if (Directory.Exists(sharedDir))
            {
                int sharedOk = 0, all = 0;
                // Dependencies first (converter `loadorder`).
                string orderFile = Path.Combine(sharedDir, "load-order.txt");
                var files = File.Exists(orderFile) ? Array.ConvertAll(File.ReadAllLines(orderFile), n => Path.Combine(sharedDir, n)) : Directory.GetFiles(sharedDir, "*.bundle");
                foreach (var f in files) { all++; if (AssetBundle.LoadFromFile(f) != null) sharedOk++; else Log($"FAIL shared bundle {Path.GetFileName(f)} did not load"); }
                Log($"{(sharedOk == all ? "ok  " : "FAIL")} shared bundles loaded: {sharedOk} of {all} in {Time.realtimeSinceStartup - t0:0.0} s");
            }
            var sab = AssetBundle.LoadFromFile(scenePath);
            string sceneName = sab != null && sab.GetAllScenePaths().Length > 0 ? Path.GetFileNameWithoutExtension(sab.GetAllScenePaths()[0]) : null;
            if (sceneName == null) Log("FAIL scene bundle did not load");
            else
            {
                // -oriSceneSync (intent extra "sync"): the game's synchronous call instead of the async one.
                bool sync = File.Exists(Path.Combine(Application.persistentDataPath, "scene-sync"));
                Log($"     loading {sceneName} {(sync ? "synchronously (LoadLevelAdditive)" : "asynchronously (LoadLevelAdditiveAsync)")}");
#pragma warning disable 618
                if (sync) { Application.LoadLevelAdditive(sceneName); yield return null; }
                else
                {
                    var op = Application.LoadLevelAdditiveAsync(sceneName);
                    while (op != null && !op.isDone) yield return null;
                }
#pragma warning restore 618
                var sc = UnityEngine.SceneManagement.SceneManager.GetSceneByName(sceneName);
                Log($"{(sc.isLoaded ? "ok  " : "FAIL")} scene {sceneName} loaded in {Time.realtimeSinceStartup - t0:0.0} s (bundle {new FileInfo(scenePath).Length / 1048576} MB)");
                float until = Time.realtimeSinceStartup + 3f;
                while (Time.realtimeSinceStartup < until) yield return null;
                int gos = 0, missing = 0, gameComps = 0;
                foreach (var root in sc.GetRootGameObjects())
                    foreach (var tr in root.GetComponentsInChildren<Transform>(true))
                    {
                        gos++;
                        foreach (var c in tr.GetComponents<Component>())
                        {
                            if (c == null) missing++;
                            else if (c is MonoBehaviour) gameComps++;
                        }
                    }
                Log($"{(missing == 0 ? "ok  " : "FAIL")} scene objects: {gos} GameObjects, {gameComps} game components, {missing} missing scripts");
            }
            yield return AudioTest();
            Application.logMessageReceived -= count;
            Log($"     errors logged by the scene: {m_Errors - errorsBefore} ({counter.Count} distinct)");
            foreach (var kv in counter.OrderByDescending(kv => kv.Value).Take(10)) Log($"       {kv.Value}x {kv.Key.Replace('\n', ' ')}");
        }

        Log($"done; errors logged during the whole test: {m_Errors}");
        try { File.WriteAllText(Path.Combine(Application.persistentDataPath, "game-dll-test.txt"), m_Report.ToString()); }
        catch (Exception e) { Log("could not write report: " + e.Message); }
    }

    void Check(string what, Func<string> test)
    {
        try { Log($"ok   {what}: {test()}"); }
        catch (Exception e) { Log($"FAIL {what}: {Inner(e)}"); }
    }

    static string Inner(Exception e)
    {
        while (e is TargetInvocationException || e is TypeInitializationException) { if (e.InnerException == null) break; e = e.InnerException; }
        return $"{e.GetType().Name}: {e.Message}";
    }

    void OnGUI()
    { if (m_Boot) return;
        GUI.skin.label.fontSize = Screen.height / 50;
        m_Scroll = GUILayout.BeginScrollView(m_Scroll, GUILayout.Width(Screen.width), GUILayout.Height(Screen.height));
        GUILayout.Label(m_Report.ToString());
        GUILayout.EndScrollView();
    }

    static IEnumerator Read(string name, Action<byte[]> done)
    {
        string path = Path.Combine(Application.streamingAssetsPath, name);
        if (path.Contains("://"))
        {
            using var req = UnityWebRequest.Get(path);
            yield return req.SendWebRequest();
            done(req.result == UnityWebRequest.Result.Success ? req.downloadHandler.data : null);
        }
        else done(File.Exists(path) ? File.ReadAllBytes(path) : null);
    }
}
