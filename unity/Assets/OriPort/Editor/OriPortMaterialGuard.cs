// OriPort: keep play sessions in the editor from changing material assets.
//
// The game animates many scene objects by writing to their *shared* material (TransparencyAnimator,
// colour animators...). In a built game that change lives only in memory. In the editor the material is a
// project asset, so Unity marks it dirty and later saves it to disk: a logo that faded out once stays
// invisible in every later run (its "original" alpha is now 0). This guard throws away every material
// change made during play mode when play mode ends, and refuses to save materials while playing.
// Editor only; it does nothing in a build.
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

[InitializeOnLoad]
public static class OriPortMaterialGuard
{
    static OriPortMaterialGuard()
    {
        EditorApplication.playModeStateChanged += OnPlayModeChanged;
    }

    static void OnPlayModeChanged(PlayModeStateChange change)
    {
        if (change != PlayModeStateChange.ExitingPlayMode && change != PlayModeStateChange.EnteredEditMode)
            return;
        int reverted = 0;
        foreach (var mat in Resources.FindObjectsOfTypeAll<Material>())
        {
            if (mat == null || !EditorUtility.IsDirty(mat) || !EditorUtility.IsPersistent(mat))
                continue;
            // Unloading a persistent asset drops the in-memory changes; it reloads from disk when next used.
            Resources.UnloadAsset(mat);
            reverted++;
        }
        if (reverted > 0)
            Debug.Log($"[OriPort] Discarded play-mode changes to {reverted} material asset(s).");
    }

    // Second line of defence: never write material assets to disk while the game is running.
    class SaveFilter : AssetModificationProcessor
    {
        static string[] OnWillSaveAssets(string[] paths)
        {
            if (!EditorApplication.isPlayingOrWillChangePlaymode)
                return paths;
            var kept = paths.Where(p => !p.EndsWith(".mat")).ToArray();
            if (kept.Length != paths.Length)
                Debug.Log($"[OriPort] Not saving {paths.Length - kept.Length} material(s) changed during play.");
            return kept;
        }
    }
}
