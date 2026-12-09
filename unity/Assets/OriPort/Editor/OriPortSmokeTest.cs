// OriPort editor tools. GPL-3.0-or-later.
// Play-mode smoke test for the converted project, runnable from the command line:
//   Unity.exe -batchmode -projectPath <proj> -executeMethod OriPortSmokeTest.Run
//             [-oriScene Assets/.../loadBootstrap.unity] [-oriSeconds 40] [-oriOut <folder>]
//             [-oriPress "15:A,18:A,22:Start,30:Left/2"]   (seconds:button[/hold seconds], through OriPortVirtualPad)
//             [-oriPressFrom titleScreenSwallowsNest]   (press times count from when that scene loads)
//             [-oriKeepPause]   (leave the pause screen open; by default a focus-loss pause is closed)
//             [-oriAudioSolo 30]   (from 30 s, mute the playing sounds one at a time for 8 s, name shown in the Game
//                                    view: a listening test to find which sound is bad)
// Opens the scene, enters play mode, records every error/exception (unique, with counts) and renders the game's
// cameras to PNG every 10 s, then writes <out>/smoke-report.txt and quits (exit code 0 = ran, not "no errors").
// Do not pass -nographics (cameras need a GPU) or -quit (play mode needs the editor loop).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class OriPortSmokeTest
{
    static string s_out;
    static double s_start, s_nextShot;
    static float s_seconds;
    static bool s_keepPause;
    static string s_pressFrom;
    static double s_pressZero = -1;
    static int s_shot;
    static double s_shotAfterPress = -1, s_pressShotAt = -1;   // -oriShotAfterPress: extra screenshot that long after each press
    static readonly Dictionary<string, int> s_errors = new Dictionary<string, int>();
    static readonly List<string> s_order = new List<string>();
    static readonly StringBuilder s_timeline = new StringBuilder();
    static readonly object s_lock = new object();

    public static void Run()
    {
        string scene = Arg("-oriScene", EditorBuildSettings.scenes.FirstOrDefault(s => s.enabled)?.path);
        s_seconds = float.Parse(Arg("-oriSeconds", "40"), System.Globalization.CultureInfo.InvariantCulture);
        s_out = Arg("-oriOut", Path.GetFullPath("Logs/OriPortSmoke"));
        Directory.CreateDirectory(s_out);
        s_presses = ParsePresses(Arg("-oriPress", ""));
        s_shotAfterPress = double.Parse(Arg("-oriShotAfterPress", "-1"), System.Globalization.CultureInfo.InvariantCulture);
        s_pressFrom = Arg("-oriPressFrom", null);   // press times count from when this scene first loads
        s_keepPause = System.Environment.GetCommandLineArgs().Contains("-oriKeepPause");
        s_soloStart = float.Parse(Arg("-oriAudioSolo", "-1"), System.Globalization.CultureInfo.InvariantCulture);
        s_abClip = Arg("-oriAudioAB", null);   // with -oriAudioSolo: alternate muting this one clip, 10 s each way
        Debug.Log($"[OriPortSmoke] scene {scene}, {s_seconds} s, out {s_out}, {s_presses.Count} presses");

        // Keep this class's state across entering play mode.
        EditorSettings.enterPlayModeOptionsEnabled = true;
        EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;

        EditorSceneManager.OpenScene(scene, OpenSceneMode.Single);
        Application.logMessageReceivedThreaded += OnLog;
        EditorApplication.playModeStateChanged += OnPlayMode;
        EditorApplication.isPlaying = true;
    }

    static void OnPlayMode(PlayModeStateChange change)
    {
        Note($"play mode: {change}");
        if (change != PlayModeStateChange.EnteredPlayMode) return;
        s_start = EditorApplication.timeSinceStartup;
        s_nextShot = s_start + 5;
        EditorApplication.update += Tick;
    }

    static string s_lastScene = "";

    static void Tick()
    {
        double t = EditorApplication.timeSinceStartup - s_start;
        string scenes = string.Join(", ", Enumerable.Range(0, UnityEngine.SceneManagement.SceneManager.sceneCount)
            .Select(i => UnityEngine.SceneManagement.SceneManager.GetSceneAt(i).name));
        if (scenes != s_lastScene) { s_lastScene = scenes; Note($"scenes loaded: {scenes}"); }

        if (EditorApplication.timeSinceStartup >= s_nextShot)
        {
            s_nextShot += 10;
            try { Shot(); } catch (Exception e) { Note("screenshot failed: " + e.Message); }
            Note($"frame {Time.frameCount}, fixed time {Time.fixedTime:0.0}, {Watch()}");
            Note("mixer: " + MixerLevels());
        }
        if (s_pressShotAt >= 0 && t >= s_pressShotAt)
        {
            s_pressShotAt = -1;
            try { Shot(); Note("screenshot after press"); } catch (Exception e) { Note("screenshot failed: " + e.Message); }
            Note("particles: " + ParticleSpeeds());
        }
        int held = 0;
        if (s_pressZero < 0 && (s_pressFrom == null || scenes.Split(new[] { ", " }, StringSplitOptions.None).Contains(s_pressFrom)))
        {
            s_pressZero = t;
            if (s_pressFrom != null) Note($"press clock starts ({s_pressFrom} loaded)");
        }
        double tp = s_pressZero < 0 ? -1 : t - s_pressZero;
        foreach (var p in s_presses)
        {
            if (tp >= p.at && tp < p.at + p.hold) held |= p.bits;
            if (tp >= p.at && !p.logged)
            {
                p.logged = true; Note($"press {p.name} for {p.hold:0.0} s");
                if (s_shotAfterPress >= 0) s_pressShotAt = t + s_shotAfterPress;
            }
        }
        OriPortVirtualPad.SetTouchState(held, Vector2.zero, Vector2.zero);
        // The game ignores menu input while its window is unfocused (GameController.IsFocused), and a test's
        // editor window usually is in the background.
        GameController.IsFocused = true;
        // Clicking another window makes the game show its pause screen (GameController.OnApplicationFocus),
        // which would stop an unattended run. Close it again, unless the test itself paused on purpose
        // (-oriKeepPause).
        if (!s_keepPause && Game.UI.Menu != null && Game.UI.Menu.ResumeScreenVisible)
        {
            Game.UI.Menu.HideResumeScreen();
            Note("pause screen from focus loss closed");
        }
        SampleAudio();
        AudioSolo(t);
        if (t >= s_seconds) Finish();
    }

    // ------------------------------------------------ audio check
    // Per frame: every playing AudioSource's clip, time and pitch. A source whose time jumps back while still
    // playing has restarted; many restarts a second sound like a robotic buzz. Odd pitches are reported too.
    sealed class AudioStat { public int restarts, frames; public float minPitch = 99f, maxPitch = -99f; public string mixer = ""; }
    static readonly Dictionary<string, AudioStat> s_audio = new Dictionary<string, AudioStat>();
    static readonly Dictionary<int, float> s_lastTime = new Dictionary<int, float>();
    static AudioSource[] s_sources = new AudioSource[0];
    static int s_sourceScan;

    static void SampleAudio()
    {
        if (s_sourceScan++ % 30 == 0) s_sources = UnityEngine.Object.FindObjectsOfType<AudioSource>();
        foreach (var src in s_sources)
        {
            if (src == null || !src.isPlaying || src.clip == null) continue;
            string key = src.clip.name;
            if (!s_audio.TryGetValue(key, out var st)) s_audio[key] = st = new AudioStat();
            st.frames++;
            st.minPitch = Mathf.Min(st.minPitch, src.pitch);
            st.maxPitch = Mathf.Max(st.maxPitch, src.pitch);
            if (src.outputAudioMixerGroup != null) st.mixer = src.outputAudioMixerGroup.name;
            int id = src.GetInstanceID();
            if (s_lastTime.TryGetValue(id, out var last) && src.time + 0.01f < last) st.restarts++;
            s_lastTime[id] = src.time;
        }
    }

    static float s_soloStart = -1;
    static int s_soloLast = -2;
    static readonly string[] s_channels = { "music", "loops", "stingers", "ambienceQuad", "ambiencePoint", "spiritTree",
        "cutscenes", "ui", "sein", "foley", "footsteps", "props", "collectibles", "doors", "attacks", "destruction",
        "enemiesAttack", "enemiesFoley", "soundEffects", "reverb", "underwater" };

    // Mutes the playing sounds one at a time, by clip, directly on their AudioSources (the game re-applies its
    // mixer volumes every frame, so muting a mixer channel from here gets overwritten). 8 s per sound, the most
    // played first, the name shown in the Game view.
    static string s_soloClip, s_abClip;
    static void AudioSolo(double t)
    {
        if (s_soloStart < 0 || t < s_soloStart) return;
        if (s_abClip != null)
        {
            int k = (int)((t - s_soloStart) / 10.0);
            bool muted = k % 2 == 0 && k < 6;
            if (k != s_soloLast)
            {
                s_soloLast = k;
                string m = k >= 6 ? "A/B test done" : (muted ? "MUTED: " : "PLAYING: ") + s_abClip + $"  ({k / 2 + 1}/3)";
                Note("audio A/B: " + m);
                var gv2 = Type.GetType("UnityEditor.GameView,UnityEditor");
                if (gv2 != null) foreach (var w in Resources.FindObjectsOfTypeAll(gv2)) (w as EditorWindow)?.ShowNotification(new GUIContent(m), 9.5);
            }
            foreach (var src in s_sources)
                if (src != null) src.mute = muted && src.clip != null && src.clip.name == s_abClip;
            return;
        }
        int i = (int)((t - s_soloStart) / 8.0);
        if (i != s_soloLast)
        {
            s_soloLast = i;
            var order = s_audio.OrderByDescending(k => k.Value.frames).Select(k => k.Key).ToList();
            s_soloClip = i < order.Count ? order[i] : null;
            string msg = s_soloClip != null ? $"MUTED: {s_soloClip}  ({i + 1}/{order.Count})" : "listening test done";
            Note("audio solo: " + msg);
            var gv = Type.GetType("UnityEditor.GameView,UnityEditor");
            if (gv != null) foreach (var w in Resources.FindObjectsOfTypeAll(gv)) (w as EditorWindow)?.ShowNotification(new GUIContent(msg), 7.5);
        }
        foreach (var src in s_sources)
            if (src != null) src.mute = src.clip != null && src.clip.name == s_soloClip;
    }

    static string MixerLevels()
    {
        var parts = new List<string>();
        foreach (var mixer in Resources.FindObjectsOfTypeAll<UnityEngine.Audio.AudioMixer>())
            foreach (var p in new[] { "underwater", "reverb", "music", "ui", "cutscenes", "ambienceQuad" })
                parts.Add(mixer.GetFloat(p, out float v) ? $"{p}={v:0.0}dB" : $"{p}=?");
        return string.Join(" ", parts);
    }

    static string AudioReport()
    {
        var sb = new StringBuilder();
        sb.AppendLine($"audio: {AudioSettings.outputSampleRate} Hz, DSP buffer {AudioSettings.GetConfiguration().dspBufferSize}, speaker {AudioSettings.speakerMode}");
        foreach (var kv in s_audio.OrderByDescending(k => k.Value.restarts).ThenByDescending(k => k.Value.frames).Take(25))
        {
            var a = kv.Value;
            string flag = (a.restarts > 5 ? " RESTARTS" : "") + (a.minPitch < 0.5f || a.maxPitch > 2f ? " ODD-PITCH" : "");
            sb.AppendLine($"  {kv.Key}: playing {a.frames} frames, restarts {a.restarts}, pitch {a.minPitch:0.00}..{a.maxPitch:0.00}, mixer '{a.mixer}'{flag}");
        }
        return sb.ToString();
    }

    sealed class Press { public double at, hold; public int bits; public string name = ""; public bool logged; }
    static List<Press> s_presses = new List<Press>();

    // Button names: A B X Y LB RB LT RT LS RS Select Start Up Down Left Right.
    static List<Press> ParsePresses(string spec)
    {
        var names = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
        {
            ["A"] = OriPortVirtualPad.ButtonA, ["B"] = OriPortVirtualPad.ButtonB, ["X"] = OriPortVirtualPad.ButtonX,
            ["Y"] = OriPortVirtualPad.ButtonY, ["LB"] = OriPortVirtualPad.LeftShoulder, ["RB"] = OriPortVirtualPad.RightShoulder,
            ["LT"] = OriPortVirtualPad.LeftTrigger, ["RT"] = OriPortVirtualPad.RightTrigger, ["LS"] = OriPortVirtualPad.LeftStick,
            ["RS"] = OriPortVirtualPad.RightStick, ["Select"] = OriPortVirtualPad.Select, ["Start"] = OriPortVirtualPad.Start,
            ["Up"] = OriPortVirtualPad.TouchDpadUp, ["Down"] = OriPortVirtualPad.TouchDpadDown,
            ["Left"] = OriPortVirtualPad.TouchDpadLeft, ["Right"] = OriPortVirtualPad.TouchDpadRight,
        };
        var list = new List<Press>();
        foreach (var item in spec.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = item.Trim().Split(':');
            var bh = parts[1].Split('/');
            list.Add(new Press
            {
                at = double.Parse(parts[0], System.Globalization.CultureInfo.InvariantCulture),
                hold = bh.Length > 1 ? double.Parse(bh[1], System.Globalization.CultureInfo.InvariantCulture) : 0.25,
                bits = 1 << names[bh[0]], name = bh[0],
            });
        }
        return list;
    }

    static void Shot()
    {
        const int w = 1280, h = 720;
        var rt = RenderTexture.GetTemporary(w, h, 24, RenderTextureFormat.ARGB32);
        var prevActive = RenderTexture.active;
        RenderTexture.active = rt; GL.Clear(true, true, Color.black); RenderTexture.active = prevActive;
        var cams = Camera.allCameras.Where(c => c.enabled && c.gameObject.activeInHierarchy && c.targetTexture == null)
                                    .OrderBy(c => c.depth).ToArray();
        foreach (var c in cams) { c.targetTexture = rt; c.Render(); c.targetTexture = null; }
        RenderTexture.active = rt;
        var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, w, h), 0, 0); tex.Apply();
        RenderTexture.active = prevActive;
        RenderTexture.ReleaseTemporary(rt);
        string file = Path.Combine(s_out, $"shot-{s_shot:00}.png");
        // In a windowed editor also save the Game view as the player would see it (written at the end of the frame).
        if (!Application.isBatchMode) ScreenCapture.CaptureScreenshot(Path.Combine(s_out, $"gameview-{s_shot:00}.png"));
        s_shot++;
        File.WriteAllBytes(file, tex.EncodeToPNG());
        UnityEngine.Object.DestroyImmediate(tex);
        Note($"screenshot {Path.GetFileName(file)} ({cams.Length} cameras: {string.Join(", ", cams.Select(c => c.name))})");
    }

    // Messages that only exist because the game runs inside the editor; listed apart in the report.
    // "Destroying assets": DestroyManager frees an unloaded scene's textures/meshes with Object.Destroy, which a
    // player build allows (in-memory copies) but the editor refuses for project assets.
    static readonly string[] s_editorOnly = { "Destroying assets is not permitted to avoid data loss" };
    static readonly Dictionary<string, int> s_editorNoise = new Dictionary<string, int>();

    static void OnLog(string message, string stack, LogType type)
    {
        if (type != LogType.Error && type != LogType.Exception && type != LogType.Assert) return;
        string firstFrame = (stack ?? "").Split('\n').FirstOrDefault(l => l.Trim().Length > 0) ?? "";
        string key = $"{type}: {message.Split('\n')[0]}\n    at {firstFrame.Trim()}";
        lock (s_lock)
        {
            if (s_editorOnly.Any(e => message.StartsWith(e)))
            {
                s_editorNoise.TryGetValue(key, out int m);
                s_editorNoise[key] = m + 1;
                return;
            }
            if (s_errors.TryGetValue(key, out int n)) s_errors[key] = n + 1;
            else { s_errors[key] = 1; s_order.Add(key); }
        }
    }

    static void Note(string s)
    {
        double t = s_start > 0 ? EditorApplication.timeSinceStartup - s_start : 0;
        string line = $"[{t,6:0.0}s] {s}";
        lock (s_lock) s_timeline.AppendLine(line);
        Debug.Log("[OriPortSmoke] " + line);
    }

    static void Finish()
    {
        EditorApplication.update -= Tick;
        Application.logMessageReceivedThreaded -= OnLog;
        var sb = new StringBuilder();
        lock (s_lock)
        {
            sb.AppendLine($"OriPort smoke test, {DateTime.Now:yyyy-MM-dd HH:mm}, Unity {Application.unityVersion}");
            sb.AppendLine($"unique errors: {s_order.Count}, total: {s_errors.Values.Sum()}");
            sb.AppendLine().AppendLine("== timeline").Append(s_timeline);
            sb.AppendLine().AppendLine("== audio").Append(AudioReport());
            sb.AppendLine().AppendLine("== errors (first seen order, count)");
            foreach (var k in s_order) sb.AppendLine($"[{s_errors[k]}x] {k}");
            if (s_editorNoise.Count > 0)
            {
                sb.AppendLine().AppendLine("== editor-only messages (not errors in a build)");
                foreach (var kv in s_editorNoise) sb.AppendLine($"[{kv.Value}x] {kv.Key}");
            }
        }
        File.WriteAllText(Path.Combine(s_out, "smoke-report.txt"), sb.ToString());
        Debug.Log("[OriPortSmoke] done, report in " + s_out);
        EditorApplication.Exit(0);
    }

    // Game statics worth seeing while booting (read by reflection, so this file has no hard dependency on them).
    static readonly string[] s_watch =
    {
        "UberShaderPrewarmer.IsComplete", "UberShaderPrewarmer.WarmProgress", "UberShaderPrewarmer.LoadProgress",
    };

    // Legacy-particle stand-ins with live particles: name, count, fastest particle (units/s). Catches runaway debris.
    static readonly ParticleSystem.Particle[] s_particles = new ParticleSystem.Particle[512];
    static string ParticleSpeeds()
    {
        var parts = new List<string>();
        foreach (var e in UnityEngine.Object.FindObjectsOfType<ParticleEmitter>())
        {
            var ps = e.System;
            int n = ps.GetParticles(s_particles);
            if (n == 0) continue;
            float max = 0f;
            for (int i = 0; i < n; i++) max = Mathf.Max(max, s_particles[i].velocity.magnitude);
            parts.Add($"{e.transform.parent?.name}/{e.name} n={n} max={max:0.0}");
        }
        return parts.Count == 0 ? "none" : string.Join("; ", parts.Take(12));
    }

    static string Watch()
    {
        var parts = new List<string>();
        foreach (var w in s_watch)
        {
            int dot = w.LastIndexOf('.');
            var type = AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType(w.Substring(0, dot))).FirstOrDefault(t => t != null);
            if (type == null) continue;
            const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static;
            string name = w.Substring(dot + 1);
            object v = null;
            try { v = type.GetField(name, flags)?.GetValue(null) ?? type.GetProperty(name, flags)?.GetValue(null); }
            catch (Exception e) { v = e.GetType().Name; }
            parts.Add($"{w}={v}");
        }
        return string.Join(", ", parts);
    }

    static string Arg(string name, string fallback)
    {
        var a = Environment.GetCommandLineArgs();
        int i = Array.IndexOf(a, name);
        return i >= 0 && i + 1 < a.Length ? a[i + 1] : fallback;
    }
}
