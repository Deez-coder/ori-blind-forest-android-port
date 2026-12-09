// OriPort editor tool. GPL-3.0-or-later.
// Checks a converter-written bundle (converter `prefab`) against the game's real classes in this project: loads it,
// instantiates every prefab and reports each game component with its serialized data (JsonUtility), plus the data
// assets. A component whose script did not bind shows as "MISSING SCRIPT".
//   Unity -batchmode -quit -projectPath <P> -buildTarget Android -executeMethod OriPortBundleCheck.Run -oriBundle <file> [-oriOut <txt>]
// RunScene: a converted scene bundle (converter `scene`), loaded in play mode the way the game loads levels
// (Application.LoadLevelAdditiveAsync by name), then counts objects, components, missing scripts and logged errors.
//   ... -executeMethod OriPortBundleCheck.RunScene -oriBundle <file> -oriSceneName <name> [-oriSeconds 5] [-oriOut <txt>]
using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class OriPortBundleCheck
{
    public static void Run()
    {
        var args = Environment.GetCommandLineArgs();
        string Arg(string n) { int i = Array.IndexOf(args, n); return i >= 0 && i + 1 < args.Length ? args[i + 1] : null; }
        string path = Arg("-oriBundle"), outPath = Arg("-oriOut");
        var sb = new StringBuilder();
        void Log(string s) { sb.AppendLine(s); Debug.Log("[BundleCheck] " + s); }
        int errors = 0;
        Application.logMessageReceived += (m, st, t) => { if ((t == LogType.Error || t == LogType.Exception) && !m.StartsWith("[BundleCheck]")) { errors++; sb.AppendLine("  log error: " + m); } };

        var ab = AssetBundle.LoadFromFile(path);
        if (ab == null) { Log("FAIL bundle did not load"); Finish(sb, outPath, 1); return; }
        foreach (var asset in ab.LoadAllAssets())
        {
            if (asset is GameObject prefab)
            {
                Log($"prefab {prefab.name}");
                var inst = UnityEngine.Object.Instantiate(prefab);
                foreach (var t in inst.GetComponentsInChildren<Transform>(true))
                {
                    var comps = t.GetComponents<Component>();
                    Log($"  {Path(t)}  pos {t.localPosition}  active {t.gameObject.activeSelf}");
                    foreach (var c in comps)
                    {
                        if (c == null) { Log("    MISSING SCRIPT"); errors++; continue; }
                        if (c is Transform) continue;
                        string json = c is MonoBehaviour ? Short(JsonUtility.ToJson(c)) : "";
                        Log($"    {c.GetType().FullName} {json}");
                    }
                }
                UnityEngine.Object.DestroyImmediate(inst);
            }
            else if (asset is ScriptableObject || asset is MonoBehaviour)
                Log($"asset {asset.GetType().FullName} \"{asset.name}\" {Short(JsonUtility.ToJson(asset))}");
            else if (asset == null) { Log("asset MISSING SCRIPT"); errors++; }
        }
        ab.Unload(true);
        Log($"done; errors {errors}");
        Finish(sb, outPath, errors == 0 ? 0 : 1);
    }

    static StringBuilder s_sb; static string s_out, s_sceneName, s_bundle; static float s_seconds;
    static double s_start; static AsyncOperation s_op; static int s_stage;
    static readonly Dictionary<string, int> s_errors = new Dictionary<string, int>();

    public static void RunScene()
    {
        var args = Environment.GetCommandLineArgs();
        string Arg(string n, string d = null) { int i = Array.IndexOf(args, n); return i >= 0 && i + 1 < args.Length ? args[i + 1] : d; }
        s_bundle = Arg("-oriBundle"); s_sceneName = Arg("-oriSceneName"); s_out = Arg("-oriOut");
        s_seconds = float.Parse(Arg("-oriSeconds", "5"), System.Globalization.CultureInfo.InvariantCulture);
        s_sb = new StringBuilder();
        EditorSettings.enterPlayModeOptionsEnabled = true;
        EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
        EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
        Application.logMessageReceived += (m, st, t) =>
        {
            if ((t != LogType.Error && t != LogType.Exception) || m.StartsWith("[BundleCheck]")) return;
            string k = m.Length > 160 ? m.Substring(0, 160) : m;
            s_errors[k] = s_errors.TryGetValue(k, out int n) ? n + 1 : 1;
        };
        EditorApplication.playModeStateChanged += c => { if (c == PlayModeStateChange.EnteredPlayMode) { s_start = EditorApplication.timeSinceStartup; EditorApplication.update += SceneTick; } };
        EditorApplication.isPlaying = true;
    }

    static void SceneTick()
    {
        void Log(string s) { s_sb.AppendLine(s); Debug.Log("[BundleCheck] " + s); }
        double t = EditorApplication.timeSinceStartup - s_start;
        if (s_stage == 0)
        {
            var ab = AssetBundle.LoadFromFile(s_bundle);
            Log(ab == null ? "FAIL bundle did not load" : $"bundle loaded, scenes: {string.Join(", ", ab.GetAllScenePaths())}");
            if (ab == null) { SceneDone(1); return; }
#pragma warning disable 618
            s_op = Application.LoadLevelAdditiveAsync(s_sceneName);     // the game's own call
#pragma warning restore 618
            Log(s_op == null ? "FAIL LoadLevelAdditiveAsync returned null" : "LoadLevelAdditiveAsync started");
            if (s_op == null) { SceneDone(1); return; }
            s_stage = 1; s_start = EditorApplication.timeSinceStartup; return;
        }
        if (s_stage == 1)
        {
            if (!s_op.isDone && t < 120) return;
            var scene = SceneManager.GetSceneByName(s_sceneName);
            Log($"{(scene.isLoaded ? "ok  " : "FAIL")} scene {s_sceneName} loaded after {t:0.0} s: {scene.rootCount} roots");
            s_stage = 2; s_start = EditorApplication.timeSinceStartup; return;
        }
        if (t < s_seconds) return;      // let Awake/Start/Update run
        var sc = SceneManager.GetSceneByName(s_sceneName);
        int gos = 0, missing = 0; var byType = new Dictionary<string, int>();
        foreach (var root in sc.GetRootGameObjects())
            foreach (var tr in root.GetComponentsInChildren<Transform>(true))
            {
                gos++;
                foreach (var c in tr.GetComponents<Component>())
                {
                    if (c == null) { missing++; continue; }
                    string n = c.GetType().Name;
                    byType[n] = byType.TryGetValue(n, out int k) ? k + 1 : 1;
                }
            }
        Log($"{gos} GameObjects, {missing} missing scripts");
        Log("components: " + string.Join(", ", byType.OrderByDescending(kv => kv.Value).Select(kv => $"{kv.Value} {kv.Key}")));
        Log($"errors logged: {s_errors.Values.Sum()} ({s_errors.Count} distinct)");
        foreach (var kv in s_errors.OrderByDescending(kv => kv.Value).Take(25)) Log($"  {kv.Value,5}x {kv.Key.Replace('\n', ' ')}");
        SceneDone(missing == 0 && sc.isLoaded ? 0 : 1);
    }

    static void SceneDone(int code)
    {
        EditorApplication.update -= SceneTick;
        if (s_out != null) File.WriteAllText(s_out, s_sb.ToString());
        EditorApplication.Exit(code);
    }

    static string Path(Transform t) => t.parent == null ? t.name : Path(t.parent) + "/" + t.name;
    static string Short(string s) => s.Length > 600 ? s.Substring(0, 600) + "..." : s;

    static void Finish(StringBuilder sb, string outPath, int code)
    {
        if (outPath != null) File.WriteAllText(outPath, sb.ToString());
        EditorApplication.Exit(code);
    }
}
