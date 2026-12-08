// OriPort editor tools. GPL-3.0-or-later.
// Android player build, runnable from the command line:
//   Unity.exe -batchmode -quit -projectPath <proj> -buildTarget Android -setDefaultPlatformTextureFormat astc
//             -executeMethod OriPortBuild.BuildAndroid
// Pass -setDefaultPlatformTextureFormat astc on the first switch to Android: otherwise Unity converts every texture
// to its default format on the switch and then a second time when this script selects ASTC (hours on this game).
//             [-oriApk <file.apk>] [-oriScenes first|all|<name,name,...>] [-oriDev]
// first (default): the scenes from boot to the first playable areas, embedded in the APK (milestone 1 test build;
//   the launcher sees a marker file and unlocks Play without a data pack).
// all: every scene in the build settings (the real game; far too big for one APK, used later with the data pack).
// Settings follow DECISIONS D12/D13: IL2CPP, arm64, Vulkan then GLES3, minSdk 26, target 35, ASTC textures.
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.Rendering;

public static class OriPortBuild
{
    // Boot, title and prologue up to the first playable sections (the order the game streams them in).
    static readonly string[] FirstScenes =
    {
        "loadBootstrap", "shaderPrewarm", "introLogos", "titleScreenSwallowsNest",
        "sunkenGladesRunaway", "sunkenGladesIntroBackground", "swallowsNestStartOfLeafJourney",
        "swallowsNestLeafBackground", "swallowsNestTheGift", "swallowsNestCaveBefore", "swallowsNestGettingBerries",
    };

    const string EmbeddedMarker = "Assets/StreamingAssets/oriport-embedded.txt";

    public static void BuildAndroid()
    {
        string apk = Arg("-oriApk", Path.GetFullPath("Builds/OriPort-test.apk"));
        string which = Arg("-oriScenes", "first");
        bool dev = Environment.GetCommandLineArgs().Contains("-oriDev");

        var all = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToList();
        string[] scenes;
        if (which == "all") scenes = all.ToArray();
        else
        {
            var names = which == "first" ? FirstScenes : which.Split(',').Select(s => s.Trim()).ToArray();
            scenes = names.Select(n => all.FirstOrDefault(p => Path.GetFileNameWithoutExtension(p) == n)
                                       ?? throw new Exception($"scene not in build settings: {n}")).ToArray();
        }
        Debug.Log($"[OriPortBuild] {scenes.Length} scenes -> {apk}");

        ConfigureAndroid();

        bool embedded = which != "all";
        if (embedded)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(EmbeddedMarker));
            File.WriteAllText(EmbeddedMarker, "OriPort test build: scenes are inside the APK.\n");
            AssetDatabase.ImportAsset(EmbeddedMarker);
        }
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(apk));
            var options = new BuildPlayerOptions
            {
                scenes = scenes,
                locationPathName = apk,
                target = BuildTarget.Android,
                targetGroup = BuildTargetGroup.Android,
                options = dev ? BuildOptions.Development : BuildOptions.None,
            };
            BuildReport report = BuildPipeline.BuildPlayer(options);
            var s = report.summary;
            Debug.Log($"[OriPortBuild] result {s.result}, {s.totalSize / (1024 * 1024)} MB, {s.totalTime}, " +
                      $"{s.totalErrors} errors, {s.totalWarnings} warnings");
            foreach (var step in report.steps)
                foreach (var m in step.messages.Where(m => m.type == LogType.Error || m.type == LogType.Exception))
                    Debug.Log($"[OriPortBuild] error in {step.name}: {m.content}");
            if (s.result != BuildResult.Succeeded) EditorApplication.Exit(1);
        }
        finally
        {
            if (embedded) AssetDatabase.DeleteAsset(EmbeddedMarker);
        }
    }

    static void ConfigureAndroid()
    {
        PlayerSettings.SetScriptingBackend(BuildTargetGroup.Android, ScriptingImplementation.IL2CPP);
        PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
        PlayerSettings.Android.minSdkVersion = (AndroidSdkVersions)26;
        PlayerSettings.Android.targetSdkVersion = (AndroidSdkVersions)35;
        PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, false);
        PlayerSettings.SetGraphicsAPIs(BuildTarget.Android, new[] { GraphicsDeviceType.Vulkan, GraphicsDeviceType.OpenGLES3 });
        PlayerSettings.SetApplicationIdentifier(BuildTargetGroup.Android, "com.oriport.android");
        PlayerSettings.productName = "Ori DE (OriPort)";
        // The PC game never had an Android version code; Gradle refuses 0.
        PlayerSettings.Android.bundleVersionCode = Math.Max(1, PlayerSettings.Android.bundleVersionCode);
        PlayerSettings.bundleVersion = "0.1.0";
        PlayerSettings.companyName = "OriPort";
        PlayerSettings.defaultInterfaceOrientation = UIOrientation.LandscapeLeft;
        PlayerSettings.allowedAutorotateToPortrait = false;
        PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
        // Changing this re-imports every texture, so only touch it when it differs.
        if (EditorUserBuildSettings.androidBuildSubtarget != MobileTextureSubtarget.ASTC)
        {
            Debug.LogWarning("[OriPortBuild] texture format was not ASTC: every texture re-imports now " +
                             "(use -setDefaultPlatformTextureFormat astc when switching to Android)");
            EditorUserBuildSettings.androidBuildSubtarget = MobileTextureSubtarget.ASTC;
        }
        EditorUserBuildSettings.buildAppBundle = false;
    }

    static string Arg(string name, string fallback)
    {
        var args = Environment.GetCommandLineArgs();
        int i = Array.IndexOf(args, name);
        return i >= 0 && i + 1 < args.Length ? args[i + 1] : fallback;
    }
}
