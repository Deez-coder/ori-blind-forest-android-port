// OriPort editor tool. GPL-3.0-or-later.
// Checks a converter-written bundle (converter `prefab`) against the game's real classes in this project: loads it,
// instantiates every prefab and reports each game component with its serialized data (JsonUtility), plus the data
// assets. A component whose script did not bind shows as "MISSING SCRIPT".
//   Unity -batchmode -quit -projectPath <P> -buildTarget Android -executeMethod OriPortBundleCheck.Run -oriBundle <file> [-oriOut <txt>]
// RunScene: a converted scene bundle (converter `scene`), loaded in play mode the way the game loads levels
// (Application.LoadLevelAdditiveAsync by name), then counts objects, components, missing scripts and logged errors.
//   ... -executeMethod OriPortBundleCheck.RunScene -oriBundle <file> -oriSceneName <name> [-oriShared <dir>] [-oriSeconds 5] [-oriOut <txt>]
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

    static StringBuilder s_sb; static string s_out, s_sceneName, s_bundle, s_shared; static float s_seconds;
    static double s_start; static AsyncOperation s_op; static int s_stage;
    static readonly Dictionary<string, int> s_errors = new Dictionary<string, int>();

    public static void RunScene()
    {
        var args = Environment.GetCommandLineArgs();
        string Arg(string n, string d = null) { int i = Array.IndexOf(args, n); return i >= 0 && i + 1 < args.Length ? args[i + 1] : d; }
        s_bundle = Arg("-oriBundle"); s_sceneName = Arg("-oriSceneName"); s_out = Arg("-oriOut"); s_shared = Arg("-oriShared");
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
            if (s_shared != null)       // shared bundles (converter `shared`) the level points into, loaded first
                foreach (var f in Directory.GetFiles(s_shared, "*.bundle"))
                    Log(AssetBundle.LoadFromFile(f) != null ? $"shared bundle {System.IO.Path.GetFileName(f)} loaded" : $"FAIL shared bundle {System.IO.Path.GetFileName(f)} did not load");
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
        int gos = 0, missing = 0; var byType = new Dictionary<string, int>(); var samples = new List<string>();
        foreach (var root in sc.GetRootGameObjects())
            foreach (var tr in root.GetComponentsInChildren<Transform>(true))
            {
                gos++;
                foreach (var c in tr.GetComponents<Component>())
                {
                    if (c == null) { missing++; continue; }
                    string n = c.GetType().Name;
                    byType[n] = byType.TryGetValue(n, out int k) ? k + 1 : 1;
                    // One sample of each built-in (non-script) component besides the basic three, to check its values.
                    if (k == 0 && !(c is MonoBehaviour) && !(c is Transform) && !(c is MeshFilter) && !(c is MeshRenderer))
                        samples.Add($"  {n} on {tr.name}: {Describe(c)}");
                }
            }
        Log($"{gos} GameObjects, {missing} missing scripts");
        // Objects loaded from other bundles (prefabs the level references, in the shared bundles).
        int pgos = 0, pmissing = 0; var pnames = new List<string>();
        foreach (var go in Resources.FindObjectsOfTypeAll<GameObject>())
        {
            if (go.scene.IsValid()) continue;       // scene objects and editor objects with a scene
            pgos++;
            foreach (var c in go.GetComponents<Component>())
                if (c == null) { pmissing++; if (pnames.Count < 12 && !pnames.Contains(go.name)) pnames.Add(go.name); }
        }
        Log($"loaded from shared bundles: {pgos} GameObjects, {pmissing} missing scripts {string.Join(", ", pnames)}");
        Log("components: " + string.Join(", ", byType.OrderByDescending(kv => kv.Value).Select(kv => $"{kv.Value} {kv.Key}")));
        Log("built-in component samples:");
        foreach (var x in samples) Log(x.Length > 1500 ? x.Substring(0, 1500) + "..." : x);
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
    // Key values of a built-in component (ParticleSystem through its module API, others as JSON).
    static string Describe(Component c)
    {
        if (c is ParticleSystem ps)
        {
            var m = ps.main; var e = ps.emission; var sh = ps.shape;
            string Curve(ParticleSystem.MinMaxCurve k) => $"{k.mode}:{k.constantMin}..{k.constantMax}x{k.curveMultiplier}";
            return $"duration {m.duration} loop {m.loop} lifetime {Curve(m.startLifetime)} speed {Curve(m.startSpeed)} size {Curve(m.startSize)} " +
                   $"color {m.startColor.mode}:{m.startColor.colorMin}/{m.startColor.colorMax} gravity {Curve(m.gravityModifier)} space {m.simulationSpace} " +
                   $"max {m.maxParticles} | emission {e.enabled} rate {Curve(e.rateOverTime)} dist {Curve(e.rateOverDistance)} bursts {e.burstCount} | " +
                   $"shape {sh.enabled} {sh.shapeType} radius {sh.radius} angle {sh.angle} arc {sh.arc} scale {sh.scale} thickness {sh.radiusThickness} | " +
                   $"colorOverLife {ps.colorOverLifetime.enabled} sizeOverLife {ps.sizeOverLifetime.enabled} velocity {ps.velocityOverLifetime.enabled} " +
                   $"uv {ps.textureSheetAnimation.enabled} {ps.textureSheetAnimation.numTilesX}x{ps.textureSheetAnimation.numTilesY}";
        }
        if (c is Animation a)
            return $"clip {(a.clip ? a.clip.name : "null")} clips {a.GetClipCount()} play {a.playAutomatically} wrap {a.wrapMode}";
        string j = EditorJsonUtility.ToJson(c);
        return j.Length > 700 ? j.Substring(0, 700) + "..." : j;
    }

    static string Short(string s) => s.Length > 600 ? s.Substring(0, 600) + "..." : s;

    static void Finish(StringBuilder sb, string outPath, int code)
    {
        if (outPath != null) File.WriteAllText(outPath, sb.ToString());
        EditorApplication.Exit(code);
    }
}
