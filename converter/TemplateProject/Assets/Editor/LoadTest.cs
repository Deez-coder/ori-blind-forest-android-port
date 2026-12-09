using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

// Loads a bundle written by the OriPort converter spike and dumps what it finds. Prefabs are instantiated, their
// tree printed with mesh/material/texture per renderer, and rendered to a PNG next to the bundle.
public static class LoadTest
{
    public static void Run()
    {
        var args = System.Environment.GetCommandLineArgs();
        string path = args[System.Array.IndexOf(args, "-bundle") + 1];
        var b = AssetBundle.LoadFromFile(path);
        if (b == null) { Debug.LogError("[LoadTest] bundle failed to load"); EditorApplication.Exit(1); return; }
        string dir = Path.GetDirectoryName(path);
        foreach (var n in b.GetAllAssetNames()) Debug.Log("[LoadTest] asset " + n);
        foreach (var t in b.LoadAllAssets<Texture2D>())
        {
            Debug.Log($"[LoadTest] texture {t.name} {t.width}x{t.height} {t.format} readable={t.isReadable}");
            if (t.isReadable) File.WriteAllBytes(Path.Combine(dir, t.name + ".png"), t.EncodeToPNG());
        }
        foreach (var m in b.LoadAllAssets<Mesh>())
            Debug.Log($"[LoadTest] mesh {m.name} {m.vertexCount} vertices, {m.subMeshCount} submeshes, bounds {m.bounds}");
        foreach (var name in b.GetAllAssetNames().Where(n => n.EndsWith(".prefab")))
        {
            var prefab = b.LoadAsset<GameObject>(name);
            if (prefab == null) { Debug.LogError("[LoadTest] prefab did not load: " + name); continue; }
            var go = Object.Instantiate(prefab);
            int objects = 0, renderers = 0;
            foreach (var tr in go.GetComponentsInChildren<Transform>(true))
            {
                objects++;
                var mr = tr.GetComponent<MeshRenderer>();
                var mf = tr.GetComponent<MeshFilter>();
                string info = "";
                if (mr != null)
                {
                    renderers++;
                    var mat = mr.sharedMaterial;
                    info = $" mesh={(mf && mf.sharedMesh ? mf.sharedMesh.name + "/" + mf.sharedMesh.vertexCount + "v" : "none")}" +
                           $" material={(mat ? mat.name : "none")} shader={(mat && mat.shader ? mat.shader.name : "none")}" +
                           $" texture={(mat && mat.mainTexture ? mat.mainTexture.name + " " + mat.mainTexture.width + "x" + mat.mainTexture.height : "none")}";
                }
                if (objects <= 40) Debug.Log($"[LoadTest] {Depth(tr, go.transform)}{tr.name} pos={tr.localPosition}{info}");
            }
            Debug.Log($"[LoadTest] prefab {name}: {objects} objects, {renderers} renderers");
            int saved = 0;
            foreach (var t in go.GetComponentsInChildren<Renderer>().Select(r => r.sharedMaterial ? r.sharedMaterial.mainTexture as Texture2D : null)
                         .Where(t => t != null && t.isReadable).Distinct())
            {
                if (saved++ >= 4) break;
                File.WriteAllBytes(Path.Combine(dir, "tex-" + t.name + ".png"), t.EncodeToPNG());
                Debug.Log($"[LoadTest] saved texture {t.name} {t.width}x{t.height} {t.format}");
            }
            Render(go, Path.Combine(dir, Path.GetFileNameWithoutExtension(name) + "-render.png"));
        }
        b.Unload(true);
        EditorApplication.Exit(0);
    }

    static string Depth(Transform t, Transform root)
    {
        int d = 0;
        for (var p = t; p != root && p != null; p = p.parent) d++;
        return new string(' ', d * 2);
    }

    // Frames the instance's bounds with an orthographic camera and saves one frame.
    static void Render(GameObject go, string file)
    {
        var rs = go.GetComponentsInChildren<Renderer>();
        if (rs.Length == 0) return;
        var bounds = rs[0].bounds;
        foreach (var r in rs) bounds.Encapsulate(r.bounds);
        var cam = new GameObject("cam").AddComponent<Camera>();
        cam.orthographic = true;
        cam.orthographicSize = Mathf.Max(bounds.extents.y, bounds.extents.x * 9f / 16f) * 1.1f + 0.01f;
        cam.transform.position = bounds.center - Vector3.forward * (bounds.extents.z + 10f);
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.2f, 0.2f, 0.25f);
        cam.nearClipPlane = 0.01f; cam.farClipPlane = bounds.size.z + 100f;
        var rt = new RenderTexture(1280, 720, 24);
        cam.targetTexture = rt;
        cam.Render();
        RenderTexture.active = rt;
        var shot = new Texture2D(1280, 720, TextureFormat.RGB24, false);
        shot.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0);
        RenderTexture.active = null;
        File.WriteAllBytes(file, shot.EncodeToPNG());
        Debug.Log($"[LoadTest] rendered {file} (bounds {bounds})");
    }
}
