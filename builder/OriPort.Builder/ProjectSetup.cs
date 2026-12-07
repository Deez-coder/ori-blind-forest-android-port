// OriPort Builder. GPL-3.0-or-later.
//
// Prepares an AssetRipper-exported Unity project for Unity 2022.3:
//   - adds the packages OriPort needs to Packages/manifest.json (Input System);
//   - sets "Active Input Handling" to Both in ProjectSettings.asset (the game's legacy Input calls keep working,
//     the virtual pad reads gamepads through the Input System);
//   - moves AssetRipper's copies of framework DLLs (System.*, Mono.Posix) out of Assets/Plugins (the editor
//     supplies them; duplicates break compilation);
//   - puts OriPort's own Unity code into Assets/OriPort (a copy, or a directory link for development).
// Every action checks first, so running it again is harmless.
using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace OriPort.Builder;

public static class ProjectSetup
{
    static readonly (string Name, string Version)[] Packages = { ("com.unity.inputsystem", "1.7.0") };

    static readonly string[] FrameworkDlls =
    {
        "Mono.Posix", "System.Configuration", "System.Runtime.CompilerServices.Unsafe",
        "System.Runtime.InteropServices", "System.Security",
    };

    public static int Run(string projectDir, string oriPortAssets, bool link)
    {
        string assets = Path.Combine(projectDir, "Assets");
        if (!Directory.Exists(assets)) throw new DirectoryNotFoundException(assets);
        if (!Directory.Exists(oriPortAssets)) throw new DirectoryNotFoundException(oriPortAssets);

        AddPackages(Path.Combine(projectDir, "Packages", "manifest.json"));
        SetInputHandling(Path.Combine(projectDir, "ProjectSettings", "ProjectSettings.asset"));
        MoveFrameworkDlls(Path.Combine(assets, "Plugins"), Path.Combine(projectDir, "OriPortRemovedPlugins"));
        InstallOriPort(oriPortAssets, Path.Combine(assets, "OriPort"), link);
        InstallManifest(Path.Combine(oriPortAssets, "Android", "AndroidManifest.xml"),
                        Path.Combine(assets, "Plugins", "Android", "AndroidManifest.xml"));
        return 0;
    }

    // Unity only takes a custom main manifest from Assets/Plugins/Android/.
    static void InstallManifest(string source, string target)
    {
        if (!File.Exists(source)) throw new FileNotFoundException(source);
        if (File.Exists(target) && File.ReadAllText(target) == File.ReadAllText(source))
        {
            Console.WriteLine("already  Assets/Plugins/Android/AndroidManifest.xml");
            return;
        }
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        File.Copy(source, target, overwrite: true);
        Console.WriteLine("copied   AndroidManifest.xml -> Assets/Plugins/Android/");
    }

    static void AddPackages(string manifestPath)
    {
        var root = JsonNode.Parse(File.ReadAllText(manifestPath))!.AsObject();
        var deps = root["dependencies"]!.AsObject();
        bool changed = false;
        foreach (var (name, version) in Packages)
        {
            if (deps[name]?.GetValue<string>() == version) { Console.WriteLine($"already  package {name}@{version}"); continue; }
            deps[name] = version;
            changed = true;
            Console.WriteLine($"added    package {name}@{version}");
        }
        if (changed)
            File.WriteAllText(manifestPath, root.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
    }

    static void SetInputHandling(string settingsPath)
    {
        string text = File.ReadAllText(settingsPath);
        var re = new Regex(@"^(\s*)activeInputHandler: (\d+)", RegexOptions.Multiline);
        var m = re.Match(text);
        if (m.Success)
        {
            if (m.Groups[2].Value == "2") { Console.WriteLine("already  activeInputHandler: 2 (Both)"); return; }
            text = re.Replace(text, "${1}activeInputHandler: 2", 1);
        }
        else
        {
            // Unity 5 settings don't have the key yet; add it to PlayerSettings, Unity keeps it on upgrade.
            var ps = new Regex(@"^PlayerSettings:\r?\n", RegexOptions.Multiline);
            if (!ps.IsMatch(text)) throw new InvalidDataException("PlayerSettings block not found in " + settingsPath);
            text = ps.Replace(text, m0 => m0.Value + "  activeInputHandler: 2\n", 1);
        }
        File.WriteAllText(settingsPath, text);
        Console.WriteLine("set      activeInputHandler: 2 (Both)");
    }

    static void MoveFrameworkDlls(string plugins, string removedDir)
    {
        foreach (var name in FrameworkDlls)
        {
            foreach (var ext in new[] { ".dll", ".dll.meta" })
            {
                string src = Path.Combine(plugins, name + ext);
                if (!File.Exists(src)) continue;
                Directory.CreateDirectory(removedDir);
                File.Move(src, Path.Combine(removedDir, name + ext), overwrite: true);
                Console.WriteLine($"moved    Plugins/{name}{ext} -> {Path.GetFileName(removedDir)}/");
            }
        }
    }

    static void InstallOriPort(string source, string target, bool link)
    {
        var info = new DirectoryInfo(target);
        if (info.Exists && info.LinkTarget != null)
        {
            Console.WriteLine($"already  Assets/OriPort -> {info.LinkTarget}");
            return;
        }
        if (link)
        {
            if (info.Exists) throw new IOException("Assets/OriPort exists and is not a link; remove it first");
            if (OperatingSystem.IsWindows())
            {
                // A junction needs no admin rights or developer mode (a symbolic link would).
                var p = Process.Start(new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{target}\" \"{source}\"")
                    { UseShellExecute = false, RedirectStandardOutput = true })!;
                p.WaitForExit();
                if (p.ExitCode != 0) throw new IOException("mklink /J failed");
            }
            else Directory.CreateSymbolicLink(target, source);
            Console.WriteLine($"linked   Assets/OriPort -> {source}");
            return;
        }
        // Copy (what players get): mirror the folder, .meta files included so GUIDs stay fixed.
        if (info.Exists) Directory.Delete(target, recursive: true);
        foreach (var dir in Directory.EnumerateDirectories(source, "*", SearchOption.AllDirectories))
            Directory.CreateDirectory(Path.Combine(target, Path.GetRelativePath(source, dir)));
        Directory.CreateDirectory(target);
        int n = 0;
        foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
        {
            File.Copy(file, Path.Combine(target, Path.GetRelativePath(source, file)), overwrite: true);
            n++;
        }
        Console.WriteLine($"copied   {n} files -> Assets/OriPort");
    }
}
