using System.IO;
using HybridCLR;
using HybridCLR.Commands;
using HybridCLR.Installer;
using HybridCLR.Settings;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// HybridCLR spike for OriPort (D15): can a script DLL loaded at runtime drive MonoBehaviours inside asset bundles
// in an IL2CPP Android build of Unity 2022.3.62f3?
public static class HclrBuild
{
    // Step 1: install HybridCLR's modified il2cpp runtime into the project (HybridCLRData/).
    public static void Install()
    {
        var c = new InstallerController();
        Debug.Log($"[HCLR] installed before: {c.HasInstalledHybridCLR()}, package {c.PackageVersion}");
        if (!c.HasInstalledHybridCLR()) c.InstallDefaultHybridCLR();
        Debug.Log($"[HCLR] installed after: {c.HasInstalledHybridCLR()}");
    }

    // Step 2: settings, scene, prefab, generate, bundle, hot DLL, APK.
    public static void Build()
    {
        var target = BuildTarget.Android;
        var s = SettingsUtil.HybridCLRSettings;
        s.enable = true;
        s.hotUpdateAssemblies = new[] { "Hot" };
        HybridCLRSettings.Save();

        PlayerSettings.SetScriptingBackend(BuildTargetGroup.Android, ScriptingImplementation.IL2CPP);
        PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
        PlayerSettings.SetApplicationIdentifier(BuildTargetGroup.Android, "com.oriport.hclrspike");
        PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel26;
        PlayerSettings.SetManagedStrippingLevel(BuildTargetGroup.Android, ManagedStrippingLevel.Minimal);
        PlayerSettings.productName = "HCLR spike";

        // Scene with the boot object.
        Directory.CreateDirectory("Assets/Scenes");
        var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
        new GameObject("Boot").AddComponent<Boot>();
        EditorSceneManager.SaveScene(scene, "Assets/Scenes/Main.unity");
        EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene("Assets/Scenes/Main.unity", true) };

        // Prefab with the hot MonoBehaviour and non-default serialized values.
        Directory.CreateDirectory("Assets/Bundle");
        var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
        cube.name = "HotCube";
        var type = System.Type.GetType("HotSpinner, Hot");
        var comp = cube.AddComponent(type);
        var so = new SerializedObject(comp);
        so.FindProperty("Speed").intValue = 42;
        so.FindProperty("Label").stringValue = "from-bundle";
        so.ApplyModifiedPropertiesWithoutUndo();
        PrefabUtility.SaveAsPrefabAsset(cube, "Assets/Bundle/HotCube.prefab");
        Object.DestroyImmediate(cube);

        Directory.CreateDirectory("Assets/StreamingAssets");
        Directory.CreateDirectory("Temp/bundles");
        BuildPipeline.BuildAssetBundles("Temp/bundles", new[] { new AssetBundleBuild
        {
            assetBundleName = "hotbundle", assetNames = new[] { "Assets/Bundle/HotCube.prefab" },
        } }, BuildAssetBundleOptions.None, target);
        File.Copy("Temp/bundles/hotbundle", "Assets/StreamingAssets/hotbundle", true);

        PrebuildCommand.GenerateAll();
        CompileDllCommand.CompileDll(target);
        string hot = Path.Combine(SettingsUtil.GetHotUpdateDllsOutputDirByTarget(target), "Hot.dll");
        File.Copy(hot, "Assets/StreamingAssets/Hot.dll.bytes", true);
        AssetDatabase.Refresh();
        Debug.Log($"[HCLR] hot dll {new FileInfo(hot).Length} bytes, bundle {new FileInfo("Temp/bundles/hotbundle").Length} bytes");

        var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
        {
            scenes = new[] { "Assets/Scenes/Main.unity" },
            locationPathName = "Builds/hclr-spike.apk",
            target = target,
            options = BuildOptions.None,
        });
        Debug.Log($"[HCLR] build {report.summary.result}, {report.summary.totalErrors} errors, {report.summary.totalSize / 1048576} MB");
        EditorApplication.Exit(report.summary.result == UnityEditor.Build.Reporting.BuildResult.Succeeded ? 0 : 1);
    }

    // Step 3e: the player's IL-patched game DLLs (Assets/StreamingAssets/game/*.dll.bytes, copied in by sync-game-test.sh)
    // loaded as hot-update assemblies next to OriPort.Runtime / OriPort.Compat compiled into the app.
    // -oriGameDlls <dir> : folder with the patched DLLs (HybridCLR reads them to generate method bridges and link.xml).
    static readonly string[] GameAssemblies =
    {
        "LibTessDotNet", "LostPolygon.SpriteSharp.Clipper", "J2i.Net.XInputWrapper", "SteamworksManaged",
        "Assembly-CSharp-firstpass", "Assembly-CSharp", "OriPort.Glue",
    };

    static readonly string[] AotMetadata = { "mscorlib", "System", "System.Core", "UnityEngine.CoreModule" };

    // The app's icon (unity/Assets/OriPort/Android/icon, copied to Assets/AppIcon by sync-game-test.sh).
    static void SetIcon()
    {
        Texture2D Load(string n)
        {
            string p = "Assets/AppIcon/" + n + ".png";
            var imp = (TextureImporter)AssetImporter.GetAtPath(p);
            imp.textureType = TextureImporterType.GUI; imp.mipmapEnabled = false; imp.textureCompression = TextureImporterCompression.Uncompressed;
            imp.isReadable = true; imp.npotScale = TextureImporterNPOTScale.None; imp.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(p);
        }
        Texture2D back = Load("background"), front = Load("foreground"), whole = Load("icon");
        foreach (var kind in PlayerSettings.GetSupportedIconKindsForPlatform(BuildTargetGroup.Android))
        {
            var icons = PlayerSettings.GetPlatformIcons(BuildTargetGroup.Android, kind);
            foreach (var i in icons) if (i.maxLayerCount >= 2) i.SetTextures(back, front); else i.SetTexture(whole);
            PlayerSettings.SetPlatformIcons(BuildTargetGroup.Android, kind, icons);
        }
    }

    public static void BuildGameTest()
    {
        var args = System.Environment.GetCommandLineArgs();
        int i = System.Array.IndexOf(args, "-oriGameDlls");
        if (i < 0) { Debug.LogError("[HCLR] -oriGameDlls <dir> missing"); EditorApplication.Exit(2); return; }
        string dlls = Path.GetFullPath(args[i + 1]);
        var target = BuildTarget.Android;

        var s = SettingsUtil.HybridCLRSettings;
        s.enable = true;
        s.hotUpdateAssemblies = GameAssemblies;
        s.hotUpdateAssemblyDefinitions = new UnityEditorInternal.AssemblyDefinitionAsset[0];
        s.externalHotUpdateAssembliyDirs = new[] { dlls };
        HybridCLRSettings.Save();

        PlayerSettings.SetScriptingBackend(BuildTargetGroup.Android, ScriptingImplementation.IL2CPP);
        PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
        PlayerSettings.SetApplicationIdentifier(BuildTargetGroup.Android, "com.oriport.ori");
        // The numbers come from release/release.sh; a development build says so and can't be mistaken for one given out.
        string version = System.Environment.GetEnvironmentVariable("ORIPORT_VERSION"), code = System.Environment.GetEnvironmentVariable("ORIPORT_CODE");
        PlayerSettings.bundleVersion = string.IsNullOrEmpty(version) ? "development" : version;
        PlayerSettings.Android.bundleVersionCode = string.IsNullOrEmpty(code) ? 1 : int.Parse(code);
        // Every APK given out must be signed with the same key, or it can't be installed over the one before: a private
        // folder (ORIPORT_KEYS) with oriport.keystore and password.txt. Without it: Unity's debug key.
        string keys = System.Environment.GetEnvironmentVariable("ORIPORT_KEYS");
        bool signed = !string.IsNullOrEmpty(keys);
        PlayerSettings.Android.useCustomKeystore = signed;
        if (signed)
        {
            PlayerSettings.Android.keystoreName = keys.TrimEnd('/') + "/oriport.keystore";
            PlayerSettings.Android.keyaliasName = "oriport";
            PlayerSettings.Android.keystorePass = PlayerSettings.Android.keyaliasPass = File.ReadAllText(Path.Combine(keys, "password.txt")).Trim();
        }
        PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel26;
        PlayerSettings.SetManagedStrippingLevel(BuildTargetGroup.Android, ManagedStrippingLevel.Minimal);
        // Full generic sharing: generic code over AOT types (List<bool>, Dictionary<string, T>...) instantiated only
        // by the interpreted game code runs without supplementary AOT metadata.
        PlayerSettings.SetIl2CppCodeGeneration(UnityEditor.Build.NamedBuildTarget.Android, UnityEditor.Build.Il2CppCodeGeneration.OptimizeSize);
        PlayerSettings.productName = "Ori BF Port";
        SetIcon();
        // Keep every engine class: converted game data uses native component types this app's own scene doesn't
        // (with stripping, a converted level logged "component type that is not recognized" for every GameObject).
        PlayerSettings.stripEngineCode = false;
        PlayerSettings.enableFrameTimingStats = true;      // the performance overlay's CPU and GPU times
        // Sideways only, from the first frame: Unity applies these before any code of ours runs (the start logo), and the project allowed portrait,
        // so a phone held upright showed the logo upright, then turned, and the picture could stay stretched.
        PlayerSettings.defaultInterfaceOrientation = UIOrientation.AutoRotation;
        PlayerSettings.allowedAutorotateToPortrait = false;
        PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
        PlayerSettings.allowedAutorotateToLandscapeLeft = true;
        PlayerSettings.allowedAutorotateToLandscapeRight = true;
        PlayerSettings.SetIl2CppCompilerConfiguration(BuildTargetGroup.Android, Il2CppCompilerConfiguration.Master);
        // Unity compiles all of it with -Os (small, not fast), in Master too: also HybridCLR's interpreter, which runs the whole game. The last -O counts.
        PlayerSettings.SetAdditionalIl2CppArgs("--compiler-flags=-O3");
        // Converted shaders are GLSL ES 3.00 text.
        PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, false);
        PlayerSettings.SetGraphicsAPIs(BuildTarget.Android, new[] { UnityEngine.Rendering.GraphicsDeviceType.OpenGLES3 });

        Directory.CreateDirectory("Assets/Scenes");
        var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
        new GameObject("OriPort").AddComponent<OriPortStart>();
        Camera.main.clearFlags = CameraClearFlags.SolidColor; Camera.main.backgroundColor = Color.black;
        // Android: the converter is a program for this one CPU type, not a library to link.
        var conv = AssetImporter.GetAtPath("Assets/Plugins/Android/libs/arm64-v8a/liboriportconverter.so") as PluginImporter;
        if (conv != null) { conv.SetCompatibleWithAnyPlatform(false); conv.SetCompatibleWithPlatform(BuildTarget.Android, true); conv.SetPlatformData(BuildTarget.Android, "CPU", "ARM64"); conv.SaveAndReimport(); }
        EditorSceneManager.SaveScene(scene, "Assets/Scenes/GameTest.unity");
        EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene("Assets/Scenes/GameTest.unity", true) };
        AssetDatabase.Refresh();

        PrebuildCommand.GenerateAll();
        // The stripped AOT DLLs GenerateAll just produced, as supplementary metadata (GameDllTest.AotMetadata).
        Directory.CreateDirectory("Assets/StreamingAssets/aot");
        foreach (var n in AotMetadata)
            File.Copy(Path.Combine(SettingsUtil.GetAssembliesPostIl2CppStripDir(target), n + ".dll"), $"Assets/StreamingAssets/aot/{n}.dll.bytes", true);
        AssetDatabase.Refresh();
        var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
        {
            scenes = new[] { "Assets/Scenes/GameTest.unity" },
            locationPathName = "Builds/OriPort.apk",
            target = target,
            options = BuildOptions.None,
        });
        Debug.Log($"[HCLR] build {report.summary.result}, {report.summary.totalErrors} errors, {report.summary.totalSize / 1048576} MB");
        EditorApplication.Exit(report.summary.result == UnityEditor.Build.Reporting.BuildResult.Succeeded ? 0 : 1);
    }
}
