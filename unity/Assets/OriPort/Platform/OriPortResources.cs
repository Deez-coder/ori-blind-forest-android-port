// OriPort platform layer. GPL-3.0-or-later.
// The game's Resources.Load calls come here (redirected in its DLL by the converter's `ilpatch`). Converted game data
// lives in asset bundles, where the assets keep their Resources paths as names; without such a bundle (the PC project)
// this is plain Resources.Load.
using System;
using UnityEngine;

public static class OriPortResources
{
    public const string Prefix = "res/";

    /// <summary>The bundle made from the game's resources.assets; null when running from the project.</summary>
    public static AssetBundle Bundle;

    public static UnityEngine.Object Load(string path, Type type)
    {
        if (Bundle == null) return Resources.Load(path, type);
        var asset = Bundle.LoadAsset(Prefix + path.ToLowerInvariant(), type);
        if (asset == null) Debug.LogWarning("[OriPort] Resources.Load: no converted asset \"" + path + "\" (" + type.Name + ")");
        return asset;
    }

    public static UnityEngine.Object Load(string path) { return Load(path, typeof(UnityEngine.Object)); }

    public static T Load<T>(string path) where T : UnityEngine.Object { return Load(path, typeof(T)) as T; }
}
