using System.IO;
using UnityEditor;
using UnityEngine;

// Builds the template bundle for the on-device converter (D15). Only OriPort's own placeholder objects go in:
// one of each object type the converter writes, so the bundle carries their Unity 2022 type trees.
// v1: texture + mesh. v2: a prefab (GameObject + Transform + MeshFilter + MeshRenderer + Material, one child).
// v3: + a MonoBehaviour (OriPortTemplateBehaviour) on the root, for MonoScript / MonoBehaviour objects.
public static class BuildTemplate
{
    public static void Run()
    {
        Directory.CreateDirectory("Assets/Template");
        var tex = new Texture2D(4, 4, TextureFormat.RGBA32, false) { name = "tplTexture" };
        tex.SetPixels32(new Color32[16]);
        tex.Apply(false, false);
        AssetDatabase.CreateAsset(tex, "Assets/Template/tplTexture.asset");
        var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
        var mesh = Object.Instantiate(quad.GetComponent<MeshFilter>().sharedMesh);
        mesh.name = "tplMesh";
        Object.DestroyImmediate(quad);
        AssetDatabase.CreateAsset(mesh, "Assets/Template/tplMesh.asset");
        var mat = new Material(Shader.Find("Unlit/Transparent")) { name = "tplMaterial", mainTexture = tex };
        AssetDatabase.CreateAsset(mat, "Assets/Template/tplMaterial.mat");

        var root = new GameObject("tplPrefab");
        root.AddComponent<MeshFilter>().sharedMesh = mesh;
        root.AddComponent<MeshRenderer>().sharedMaterial = mat;
        root.AddComponent<OriPortTemplateBehaviour>();
        var child = new GameObject("tplChild");
        child.transform.SetParent(root.transform, false);
        child.AddComponent<MeshFilter>().sharedMesh = mesh;
        child.AddComponent<MeshRenderer>().sharedMaterial = mat;
        PrefabUtility.SaveAsPrefabAsset(root, "Assets/Template/tplPrefab.prefab");
        Object.DestroyImmediate(root);
        AssetDatabase.SaveAssets();

        var build = new AssetBundleBuild
        {
            assetBundleName = "template",
            assetNames = new[] { "Assets/Template/tplPrefab.prefab", "Assets/Template/tplTexture.asset", "Assets/Template/tplMesh.asset" },
        };
        foreach (var (target, dir) in new[] { (BuildTarget.StandaloneWindows64, "Bundles/win"), (BuildTarget.Android, "Bundles/android") })
        {
            Directory.CreateDirectory(dir);
            BuildPipeline.BuildAssetBundles(dir, new[] { build }, BuildAssetBundleOptions.UncompressedAssetBundle, target);
            Debug.Log("[Template] built " + dir);
        }
    }
}
