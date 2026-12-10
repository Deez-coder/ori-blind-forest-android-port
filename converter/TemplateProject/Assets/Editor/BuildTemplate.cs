using System.IO;
using UnityEditor;
using UnityEngine;

// Builds the template bundle for the on-device converter (D15). Only OriPort's own placeholder objects go in:
// one of each object type the converter writes, so the bundle carries their Unity 2022 type trees.
// v1: texture + mesh. v2: a prefab (GameObject + Transform + MeshFilter + MeshRenderer + Material, one child).
// v3: + a MonoBehaviour (OriPortTemplateBehaviour) on the root, for MonoScript / MonoBehaviour objects.
// v4: + a scene bundle (templatescene): an empty-ish scene holding one prefab instance, for the scene bundle layout.
// v7: + an audio mixer prototype.
// v6: + an audio clip prototype.
// v5: + built-in component prototypes with Unity 2022's default values (physics, line/trail renderers, particle
//     system, text mesh, animation, audio source, camera) and assets (PhysicMaterial, legacy AnimationClip).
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
        // v5 prototypes: one child per renderer type (a GameObject has at most one Renderer).
        var phys = new PhysicMaterial("tplPhysicMaterial");
        AssetDatabase.CreateAsset(phys, "Assets/Template/tplPhysicMaterial.physicMaterial");
        var clip = new AnimationClip { name = "tplClip", legacy = true };
        clip.SetCurve("", typeof(Transform), "localPosition.x", AnimationCurve.Linear(0, 0, 1, 1));
        AssetDatabase.CreateAsset(clip, "Assets/Template/tplClip.anim");
        var physics = new GameObject("tplPhysics");
        physics.transform.SetParent(root.transform, false);
        physics.AddComponent<Rigidbody>();
        physics.AddComponent<BoxCollider>().sharedMaterial = phys;
        physics.AddComponent<SphereCollider>();
        physics.AddComponent<CapsuleCollider>();
        physics.AddComponent<MeshCollider>().sharedMesh = mesh;
        physics.AddComponent<ConfigurableJoint>();
        physics.AddComponent<SpringJoint>();
        physics.AddComponent<HingeJoint>();
        void Child(string name, System.Action<GameObject> add) { var g = new GameObject(name); g.transform.SetParent(root.transform, false); add(g); }
        Child("tplLine", g => g.AddComponent<LineRenderer>().sharedMaterial = mat);
        Child("tplTrail", g => g.AddComponent<TrailRenderer>().sharedMaterial = mat);
        Child("tplParticles", g => { g.AddComponent<ParticleSystem>(); g.GetComponent<ParticleSystemRenderer>().sharedMaterial = mat; });
        Child("tplText", g => g.AddComponent<TextMesh>());
        Child("tplMisc", g =>
        {
            var anim = g.AddComponent<Animation>(); anim.AddClip(clip, clip.name); anim.clip = clip;
            g.AddComponent<AudioSource>();
            g.AddComponent<Camera>().enabled = false;
        });
        // v6: an audio clip prototype (half a second of silence), in the prefab bundle only.
        WriteSilence("Assets/Template/tplAudio.wav");
        AssetDatabase.ImportAsset("Assets/Template/tplAudio.wav");
        // v7: an audio mixer prototype (Unity's editor-only factory, reached by reflection).
        AssetDatabase.DeleteAsset("Assets/Template/tplMixer.mixer");
        var mixerType = typeof(UnityEditor.Editor).Assembly.GetType("UnityEditor.Audio.AudioMixerController", true);
        mixerType.GetMethod("CreateMixerControllerAtPath", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic)
            .Invoke(null, new object[] { "Assets/Template/tplMixer.mixer" });
        PrefabUtility.SaveAsPrefabAsset(root, "Assets/Template/tplPrefab.prefab");
        Object.DestroyImmediate(root);
        AssetDatabase.SaveAssets();

        // Scene template: Unity's scene settings objects plus one instance of the template prefab.
        var scene = UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.EmptyScene);
        var inScene = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Template/tplPrefab.prefab"));
        PrefabUtility.UnpackPrefabInstance(inScene, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        UnityEditor.SceneManagement.EditorSceneManager.SaveScene(scene, "Assets/Template/tplScene.unity");
        var sceneBuild = new AssetBundleBuild { assetBundleName = "templatescene", assetNames = new[] { "Assets/Template/tplScene.unity" } };

        var build = new AssetBundleBuild
        {
            assetBundleName = "template",
            assetNames = new[] { "Assets/Template/tplPrefab.prefab", "Assets/Template/tplTexture.asset", "Assets/Template/tplMesh.asset", "Assets/Template/tplAudio.wav", "Assets/Template/tplMixer.mixer" },
        };
        foreach (var (target, dir) in new[] { (BuildTarget.StandaloneWindows64, "Bundles/win"), (BuildTarget.Android, "Bundles/android") })
        {
            Directory.CreateDirectory(dir);
            BuildPipeline.BuildAssetBundles(dir, new[] { build }, BuildAssetBundleOptions.UncompressedAssetBundle, target);
            // The scene alone, so it depends on no other bundle (built together, it referenced the prefab bundle's
            // mesh/texture and listed that bundle as a dependency: a dangling preload on the device).
            Directory.CreateDirectory(dir + "-scene");
            BuildPipeline.BuildAssetBundles(dir + "-scene", new[] { sceneBuild }, BuildAssetBundleOptions.UncompressedAssetBundle, target);
            Debug.Log("[Template] built " + dir);
        }
    }

    static void WriteSilence(string path)
    {
        using (var w = new BinaryWriter(File.Create(path)))
        {
            int bytes = 22050 * 2 / 2;
            w.Write(System.Text.Encoding.ASCII.GetBytes("RIFF")); w.Write(36 + bytes); w.Write(System.Text.Encoding.ASCII.GetBytes("WAVEfmt "));
            w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(22050); w.Write(44100); w.Write((short)2); w.Write((short)16);
            w.Write(System.Text.Encoding.ASCII.GetBytes("data")); w.Write(bytes); w.Write(new byte[bytes]);
        }
    }
}
