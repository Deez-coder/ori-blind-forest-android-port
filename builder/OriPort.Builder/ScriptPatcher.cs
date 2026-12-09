// OriPort Builder. GPL-3.0-or-later.
//
// Source fixes for the player's own decompiled game scripts, expressed as rules (file + pattern +
// replacement) rather than copies or diffs of the game's code. Each rule says why it exists.
// A rule that no longer matches is reported, so a different game build is noticed instead of being
// silently half-patched.
using System.Text;
using System.Text.RegularExpressions;

namespace OriPort.Builder;

public static class ScriptPatcher
{
    // Guard: text that is only present once the rule has been applied (for rules whose pattern still
    // matches afterwards), so running the patcher twice is harmless.
    sealed record Rule(string File, string Pattern, string Replacement, string Why, int ExpectedMatches = 1,
                       string? Guard = null);

    // A renamed API: the replacement text doubles as the "already applied" guard.
    // Without a guard, a rerun counts as "already applied" when the pattern no longer matches and the
    // replacement text is present.
    static Rule Renamed(string file, string pattern, string replacement, int count, string why, string? guard = null) =>
        new(file, pattern, replacement, why, ExpectedMatches: count, Guard: guard);

    static readonly Rule[] Rules =
    {
        // EnvironmentLight.ClearBind writes the light *texture* slots (LightNames[.., 0]) as colours. Unity 5.3
        // accepted that silently and it changed nothing on screen (the shaders sample textures there). Unity 2022
        // records the slot as a colour and then refuses the next SetTexture on it ("already exists in the property
        // sheet with a different type"), which can leave the environment light unbound. Keep the original
        // on-screen behaviour: the two calls become no-ops.
        new("EnvironmentLight.cs",
            @"^(\s*)bindMaterial\.SetColor\(LightNames\[(0|1), num, 0\], Color\.clear\);",
            "${1}// OriPort: no-op (was SetColor on a texture slot; see builder ScriptPatcher)",
            "ClearBind sets texture slots as colours; harmless in Unity 5.3, breaks later SetTexture in 2022.",
            ExpectedMatches: 2, Guard: "// OriPort: no-op (was SetColor on a texture slot"),

        // Old calls Unity's API Updater offers to rewrite (the "Script Updating Consent" dialog). Rewriting them
        // here keeps the project identical for every player and stops the dialog. Same behaviour, new names.
        Renamed("ChangeDifficultyScreen.cs", @"\.FindChild\(", ".Find(", 1, "Transform.FindChild became Find."),
        Renamed("DoorWithSlots.cs", @"\.FindChild\(", ".Find(", 2, "Transform.FindChild became Find."),
        Renamed("GameMapTeleporter.cs", @"\.FindChild\(", ".Find(", 2, "Transform.FindChild became Find."),
        Renamed("CustomWater.cs", @"GL\.SetRevertBackfacing\((true|false)\);", "GL.invertCulling = $1;", 2, "GL.SetRevertBackfacing became GL.invertCulling.", "GL.invertCulling = "),
        Renamed("UberWaterReflection.cs", @"GL\.SetRevertBackfacing\((true|false)\);", "GL.invertCulling = $1;", 2, "GL.SetRevertBackfacing became GL.invertCulling.", "GL.invertCulling = "),
        Renamed("PrewarmParticles.cs", @"particle\.lifetime\b", "particle.remainingLifetime", 1, "ParticleSystem.Particle.lifetime became remainingLifetime."),
        Renamed("PrewarmParticles.cs", @"^(\s*)lifetime = Lifetime,", "${1}remainingLifetime = Lifetime,", 1,
            "ParticleSystem.Particle.lifetime became remainingLifetime (object initializer).", "remainingLifetime = Lifetime,"),
        Renamed("Rope.cs", @"\.solverIterationCount\b", ".solverIterations", 1, "Rigidbody.solverIterationCount became solverIterations."),

        // Music layers (SoundCompositionPlayer). The game's own data has a composition (theGift: the first playable
        // scene) with one layer but LoopCount 0 and an empty LoopsToPlay, so the original indexed an empty list on
        // every loop (ArgumentOutOfRange, logged and ignored; the layer never played). Keep that result (the layer
        // stays silent) without the exception: skip a layer whose list is too short. The counter also wraps with
        // >= instead of == so it can't run past LoopCount (same result for valid data).
        new("SoundCompositionPlayer.cs",
            @"if \(m_loop == SoundComposition\.LoopCount\)",
            "if (m_loop >= SoundComposition.LoopCount)",
            "The music layer counter wraps with >= so it can't run past LoopCount."),
        new("SoundCompositionPlayer.cs",
            @"if \(soundLayer\.LoopsToPlay\[m_loop\]\)",
            "if (m_loop < soundLayer.LoopsToPlay.Count && soundLayer.LoopsToPlay[m_loop])",
            "Skip music layers whose LoopsToPlay is shorter than the loop count (theGift's data; the original threw).",
            Guard: "m_loop < soundLayer.LoopsToPlay.Count"),

        new("InstantiateAnimator.cs",
            @"\[SerializePrivateVariables\]",
            "[SerializeField]",
            "SerializePrivateVariables was removed from Unity; on a field it meant SerializeField."),

        // Profiler moved from UnityEngine to UnityEngine.Profiling (Unity 5.5).
        ProfilingUsing("BinaryProfilerLogMaker.cs"),
        ProfilingUsing("DisplayMemoryData.cs"),
        ProfilingUsing("MemoryCounter.cs"),
        ProfilingUsing("SceneFPSTest.cs"),
        ProfilingUsing("YouCanLeaveYourHatOn.cs"),

        // Application.CaptureScreenshot became ScreenCapture.CaptureScreenshot (Unity 2017.1).
        Screenshot("BinaryProfilerLogMaker.cs"),
        Screenshot("SceneFPSTest.cs"),
        Screenshot("TestReporter.cs"),

        // Steam is never present on Android: Steam.Initialize() throws DllNotFoundException and the game's own
        // Steamworks component switches to offline (SteamInterface = null, achievements/leaderboards off).
        // Every Steam call is guarded by that, except one at the end of the game.
        new("AchievementsLogic.cs",
            @"^(\s*)Steamworks\.SteamInterface\.Stats\.StoreStats\(\);",
            "${1}if (Steamworks.SteamInterface != null) Steamworks.SteamInterface.Stats.StoreStats();",
            "The end-of-game StoreStats call has no offline guard (null reference when Steam is absent).",
            Guard: "if (Steamworks.SteamInterface != null) Steamworks.SteamInterface.Stats.StoreStats();"),

        // Video: the only AVPro user is WindowsVideoPlayer; MultiplatformVideoPlayer picks it here.
        // OriPortVideoPlayer no longer implements IVideoPlayer itself (phones: separate assembly); the adapter does.
        // The pattern also upgrades projects patched with the earlier rule (`OriPortVideoPlayer.For(...)` alone).
        new("MultiplatformVideoPlayer.cs",
            @"windowsVideoPlayer\.GetComponent<WindowsVideoPlayer>\(\)|(?<!new OriPortVideoAdapter\()OriPortVideoPlayer\.For\(windowsVideoPlayer\)",
            "new OriPortVideoAdapter(OriPortVideoPlayer.For(windowsVideoPlayer))",
            "Play videos with OriPort's VideoPlayer (through OriPortVideoAdapter) instead of AVPro (Windows only).",
            Guard: "new OriPortVideoAdapter(OriPortVideoPlayer.For(windowsVideoPlayer))"),

        // Saves: the game builds %LOCALAPPDATA%\Ori and the Blind Forest DE by hand. Return the app's own folder
        // first; the original body stays below it (unreachable).
        new("OutputFolder.cs",
            @"(public static string PlayerDataFolderPath\r?\n(\s*)\{\r?\n\s*get\r?\n(\s*)\{\r?\n)",
            "${1}${3}\treturn OriPortPaths.Saves;\n",
            "Save files go to the app's persistent data folder instead of %LOCALAPPDATA%.",
            Guard: "return OriPortPaths.Saves;"),
        // AppData is %LOCALAPPDATA% / %USERPROFILE%, falling back to the current directory: on Android that is the
        // read-only root "/", and GameController.HandleTrialData creates its trial folder there at boot (second
        // phone run: IOException, no game controller). On phones it is the app's writable data folder.
        new("OutputFolder.cs",
            @"(public static string AppData\r?\n(\s*)\{\r?\n\s*get\r?\n(\s*)\{\r?\n)",
            "${1}${3}\tif (Application.isMobilePlatform) return Application.persistentDataPath;\n",
            "On phones OutputFolder.AppData is the app's writable data folder (Windows env vars don't exist there).",
            Guard: "if (Application.isMobilePlatform) return Application.persistentDataPath;"),
        // BuildOutputPath (performance-test output, created at boot by PerformanceTestManager) lives next to the
        // game's data. On Android Application.dataPath is the read-only APK, so creating it throws and
        // GamePlaceholder never builds the game controller (first phone run: every system null afterwards).
        new("OutputFolder.cs",
            @"Path\.Combine\(Application\.dataPath, ""output""\)",
            @"Path.Combine(Application.isMobilePlatform ? Application.persistentDataPath : Application.dataPath, ""output"")",
            "On phones the build output folder goes to the writable app data folder (dataPath is the read-only APK).",
            Guard: "Application.isMobilePlatform ? Application.persistentDataPath"),
        // WindowManager polls the Win32 window state (user32.dll) every 0.2 s; that library doesn't exist off
        // Windows (DllNotFoundException 5 times a second on the phone).
        new("WindowManager.cs",
            @"(public void Update\(\)\r?\n(\s*)\{\r?\n)",
            "${1}${2}\tif (Application.platform != RuntimePlatform.WindowsPlayer && Application.platform != RuntimePlatform.WindowsEditor) return;\n",
            "WindowManager's Win32 window checks only run on Windows.",
            Guard: "Application.platform != RuntimePlatform.WindowsPlayer && Application.platform != RuntimePlatform.WindowsEditor) return;"),

        // Input: every gamepad binding is read through XboxControllerInput. OriPortVirtualPad (touch controls +
        // Input System gamepads) answers first; on Android it is the only source, so the Windows-only XInput
        // wrapper (J2i, native XInputInterface) is never called there.
        new("XboxControllerInput.cs",
            @"(public static float GetAxis\(Axis axis\)\r?\n(\s*)\{\r?\n)",
            "${1}${2}\tif (OriPortVirtualPad.Active) { float oriPortValue = OriPortVirtualPad.GetAxis((int)axis); " +
            "if (OriPortVirtualPad.Exclusive || oriPortValue != 0f) return oriPortValue; }\n",
            "Read the virtual pad (touch + Input System gamepads) before XInput.",
            Guard: "OriPortVirtualPad.GetAxis((int)axis)"),
        new("XboxControllerInput.cs",
            @"(public static bool GetButton\(Button button, int userIndex = -1\)\r?\n(\s*)\{\r?\n)",
            "${1}${2}\tif (OriPortVirtualPad.Active) { bool oriPortPressed = OriPortVirtualPad.GetButton((int)button); " +
            "if (OriPortVirtualPad.Exclusive || oriPortPressed) return oriPortPressed; }\n",
            "Read the virtual pad (touch + Input System gamepads) before XInput.",
            Guard: "OriPortVirtualPad.GetButton((int)button)"),
        new("XboxControllerManager.cs",
            @"^(\s*)XboxController\.StartPolling\(\);",
            "${1}if (!OriPortVirtualPad.Exclusive) XboxController.StartPolling();",
            "Don't start XInput polling where the native XInput DLL doesn't exist.",
            Guard: "if (!OriPortVirtualPad.Exclusive) XboxController.StartPolling();"),
        new("XboxControllerManager.cs",
            @"^(\s*)XboxController\.StopPolling\(\);",
            "${1}if (!OriPortVirtualPad.Exclusive) XboxController.StopPolling();",
            "Don't stop XInput polling where it never started.",
            Guard: "if (!OriPortVirtualPad.Exclusive) XboxController.StopPolling();"),
        new("XboxControllerManager.cs",
            @"^(\s*)XboxController\.RetrieveController\(\(int\)controllerIndex\)\.Vibrate\(magnitude\.x, magnitude\.y\);",
            "${1}if (OriPortVirtualPad.Exclusive) OriPortVirtualPad.Vibrate(magnitude); " +
            "else XboxController.RetrieveController((int)controllerIndex).Vibrate(magnitude.x, magnitude.y);",
            "Rumble goes to the Input System gamepad on Android instead of XInput.",
            Guard: "OriPortVirtualPad.Vibrate(magnitude)"),

        new("IsWebBuildCondition.cs",
            @"Application\.isWebPlayer",
            "false",
            "The web player platform and Application.isWebPlayer were removed; it is never a web build."),
    };

    static Rule ProfilingUsing(string file) =>
        new(file, @"^using UnityEngine;\r?$", "using UnityEngine;\nusing UnityEngine.Profiling;",
            "Profiler moved to the UnityEngine.Profiling namespace.", Guard: "using UnityEngine.Profiling;");

    static Rule Screenshot(string file) =>
        new(file, @"\bApplication\.CaptureScreenshot\(", "ScreenCapture.CaptureScreenshot(",
            "Application.CaptureScreenshot moved to ScreenCapture.");

    public static int Run(string scriptsDir, bool dryRun)
    {
        if (!Directory.Exists(scriptsDir)) throw new DirectoryNotFoundException(scriptsDir);
        int failures = 0, applied = 0, already = 0;
        foreach (var group in Rules.GroupBy(r => r.File))
        {
            var path = Directory.EnumerateFiles(scriptsDir, group.Key, SearchOption.AllDirectories).FirstOrDefault();
            if (path == null)
            {
                Console.Error.WriteLine($"MISSING  {group.Key}");
                failures++;
                continue;
            }
            string text = File.ReadAllText(path);
            string original = text;
            foreach (var rule in group)
            {
                var re = new Regex(rule.Pattern, RegexOptions.Multiline);
                int n = re.Matches(text).Count;
                if (rule.Guard != null && text.Contains(rule.Guard))
                {
                    already++;
                    Console.WriteLine($"already  {rule.File}: {rule.Why}");
                }
                else if (n == rule.ExpectedMatches)
                {
                    text = re.Replace(text, rule.Replacement);
                    applied++;
                    Console.WriteLine($"applied  {rule.File}: {rule.Why}");
                }
                else if (n == 0 && text.Contains(rule.Replacement))
                {
                    already++;
                    Console.WriteLine($"already  {rule.File}: {rule.Why}");
                }
                else
                {
                    failures++;
                    Console.Error.WriteLine($"NOMATCH  {rule.File}: expected {rule.ExpectedMatches}, found {n} for /{rule.Pattern}/");
                }
            }
            if (text != original && !dryRun) File.WriteAllText(path, text, new UTF8Encoding(false));
        }
        Console.WriteLine($"rules applied {applied}, already applied {already}, failed {failures}" + (dryRun ? " (dry run)" : ""));
        return failures == 0 ? 0 : 1;
    }
}
