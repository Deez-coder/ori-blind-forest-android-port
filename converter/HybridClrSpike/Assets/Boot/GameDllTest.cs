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
        "Assembly-CSharp-firstpass", "Assembly-CSharp",
    };

    // Must match HclrBuild.AotMetadata.
    static readonly string[] AotMetadata = { "mscorlib", "System", "System.Core", "UnityEngine.CoreModule" };

    readonly StringBuilder m_Report = new StringBuilder();
    int m_Errors;
    Vector2 m_Scroll;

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
    {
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
