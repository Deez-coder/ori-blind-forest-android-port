// OriPort editor tool. GPL-3.0-or-later.
// Checks a converter-written bundle (converter `prefab`) against the game's real classes in this project: loads it,
// instantiates every prefab and reports each game component with its serialized data (JsonUtility), plus the data
// assets. A component whose script did not bind shows as "MISSING SCRIPT".
//   Unity -batchmode -quit -projectPath <P> -buildTarget Android -executeMethod OriPortBundleCheck.Run -oriBundle <file> [-oriOut <txt>]
using System;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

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

    static string Path(Transform t) => t.parent == null ? t.name : Path(t.parent) + "/" + t.name;
    static string Short(string s) => s.Length > 600 ? s.Substring(0, 600) + "..." : s;

    static void Finish(StringBuilder sb, string outPath, int code)
    {
        if (outPath != null) File.WriteAllText(outPath, sb.ToString());
        EditorApplication.Exit(code);
    }
}
