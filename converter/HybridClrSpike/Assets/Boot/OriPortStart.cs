// OriPort. GPL-3.0-or-later. Starts the game: loads the player's converted game code (HybridCLR), then its first scene.
// The data is in <files>/game (written by InstallService.java): dlls/, shared/, scenes/. OriPort.Glue is OriPort's own
// code that uses the game's types; it ships with the app.
using System;
using System.Collections;
using System.IO;
using System.Reflection;
using UnityEngine;
using UnityEngine.Networking;

public class OriPortStart : MonoBehaviour
{
    // Dependency order. Must match HclrBuild.GameAssemblies.
    static readonly string[] GameDlls = { "LibTessDotNet", "LostPolygon.SpriteSharp.Clipper", "J2i.Net.XInputWrapper", "SteamworksManaged", "Assembly-CSharp-firstpass", "Assembly-CSharp" };
    // Must match HclrBuild.AotMetadata.
    static readonly string[] AotMetadata = { "mscorlib", "System", "System.Core", "UnityEngine.CoreModule" };

    string m_Problem;

    IEnumerator Start()
    {
        string files = Application.persistentDataPath, dir = Path.Combine(files, "game");
        if (File.Exists(Path.Combine(files, "dll-test"))) { gameObject.AddComponent<GameDllTest>(); Destroy(this); yield break; }   // development
        DontDestroyOnLoad(gameObject);
        Screen.autorotateToPortrait = Screen.autorotateToPortraitUpsideDown = false;
        Screen.autorotateToLandscapeLeft = Screen.autorotateToLandscapeRight = true;
        Screen.orientation = ScreenOrientation.AutoRotation;     // either way sideways, as the phone is held
        if (!File.Exists(Path.Combine(dir, "installed.txt"))) { Fail("The game isn't set up yet. Go back to the launcher.", null); yield break; }

        // Generic code over the app's own types that only the game uses.
        foreach (var name in AotMetadata)
        {
            byte[] meta = null;
            yield return Read("aot/" + name + ".dll.bytes", b => meta = b);
            if (meta != null) HybridCLR.RuntimeApi.LoadMetadataForAOTAssembly(meta, HybridCLR.HomologousImageMode.SuperSet);
            else Debug.LogError("[OriPort] missing aot/" + name);
        }
        byte[] glue = null;
        yield return Read("game/OriPort.Glue.dll.bytes", b => glue = b);

        Assembly game = null;
        try
        {
            foreach (var name in GameDlls) game = Assembly.Load(File.ReadAllBytes(Path.Combine(dir, "dlls", name + ".dll")));
            Assembly.Load(glue).GetType("OriPortTouchState").GetMethod("Install").Invoke(null, null);
        }
        catch (Exception e) { Fail("The game's code couldn't be loaded. Try setting it up again.", e); yield break; }
        if (File.Exists(Path.Combine(files, "all-abilities"))) StartCoroutine(AllAbilities(game));   // development

        Physics.defaultSolverIterations = 2;
        float t = Time.realtimeSinceStartup;
        bool ok = false;
        try { ok = OriPortScenes.Init(dir); } catch (Exception e) { Debug.LogException(e); }
        if (!ok) { Fail("The game's data couldn't be opened. Try setting it up again.", null); yield break; }
        Debug.Log("[OriPort] start: " + OriPortScenes.OpenCount + " bundles open after " + (Time.realtimeSinceStartup - t).ToString("0.0") + " s");
        if (OriPortShaderWarmup.Needed(dir)) { Debug.Log("[OriPort] warming up shaders" + OriPortShaderWarmup.CacheSize()); yield return OriPortShaderWarmup.Run(dir); }
        OriPortScenes.LoadLevel("loadBootstrap");
    }

    void Fail(string what, Exception e)
    {
        m_Problem = what;
        Debug.LogError("[OriPort] start: " + what);
        if (e != null) Debug.LogException(e);
    }

    void OnGUI()
    {
        string text = m_Problem ?? (OriPortShaderWarmup.Running ? "Getting the graphics ready, only the first time (a minute or two): " + Mathf.RoundToInt(OriPortShaderWarmup.Progress * 100f) + "%\n\nTap to skip for now" : null);
        if (text == null) return;
        var style = new GUIStyle(GUI.skin.label) { fontSize = Screen.height / 24, alignment = TextAnchor.MiddleCenter, wordWrap = true };
        style.normal.textColor = Color.white;
        GUI.Label(new Rect(Screen.width * 0.1f, 0, Screen.width * 0.8f, Screen.height), text, style);
    }

    // A file named "all-abilities" gives Ori everything, to try every touch button (back up the saves first).
    static IEnumerator AllAbilities(Assembly game)
    {
        var sein = game.GetType("Game.Characters").GetField("Sein");
        while (true)
        {
            yield return new WaitForSecondsRealtime(2f);
            var s = sein.GetValue(null) as Component;
            if (s == null) continue;
            var abilities = s.GetType().GetField("PlayerAbilities").GetValue(s);
            if (abilities == null) continue;
            abilities.GetType().GetMethod("SetAllAbilitys").Invoke(abilities, new object[] { true });
            var energy = s.GetType().GetField("Energy").GetValue(s);
            energy.GetType().GetField("Max").SetValue(energy, 9f);
            energy.GetType().GetField("Current").SetValue(energy, 9f);
        }
    }

    static IEnumerator Read(string name, Action<byte[]> done)
    {
        using var req = UnityWebRequest.Get(Path.Combine(Application.streamingAssetsPath, name));
        yield return req.SendWebRequest();
        done(req.result == UnityWebRequest.Result.Success ? req.downloadHandler.data : null);
    }
}
