// OriPort platform layer. GPL-3.0-or-later.
// Where the game's external files live. On PC (editor) these are the project's own folders. On Android
// the launcher imports the data pack into the app's external files folder and passes its location to the
// game process; until that exists, Unity's defaults are used.
using System.IO;
using UnityEngine;

public static class OriPortPaths
{
    static string s_dataRoot;

    /// <summary>Root of the imported data pack (Android) or null when running from the project.</summary>
    public static string DataRoot
    {
        get => s_dataRoot;
        set => s_dataRoot = string.IsNullOrEmpty(value) ? null : value;
    }

    static string s_configDir;

    /// <summary>The launcher's settings folder (graphics.ini, controls.ini); null when running from the project.</summary>
    public static string ConfigDir
    {
        get => s_configDir;
        set => s_configDir = string.IsNullOrEmpty(value) ? null : value;
    }

    /// <summary>Folder holding the converted videos (.mp4) and other streamed files.</summary>
    public static string StreamingAssets =>
        s_dataRoot != null ? Path.Combine(s_dataRoot, "StreamingAssets") : Application.streamingAssetsPath;

    /// <summary>Folder for save files (replaces %LOCALAPPDATA%\Ori and the Blind Forest DE).</summary>
    public static string Saves
    {
        get
        {
            string dir = Path.Combine(Application.persistentDataPath, "saves");
            Directory.CreateDirectory(dir);
            return dir;
        }
    }

    // Hooks the converter's IL patcher calls from the game's DLL on phones (converter/Spike/IlPatch.cs). Plain types
    // only: OriPort's runtime can't reference game types there.

    /// <summary>Application.dataPath where it is writable; the app data folder on phones (dataPath is the APK).</summary>
    public static string WritableDataPath => Application.isMobilePlatform ? Application.persistentDataPath : Application.dataPath;

    /// <summary>True on Windows (player or editor), where the game's Win32 calls work.</summary>
    public static bool IsWindows =>
        Application.platform == RuntimePlatform.WindowsPlayer || Application.platform == RuntimePlatform.WindowsEditor;
}
