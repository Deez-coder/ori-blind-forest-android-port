// OriPort Builder. GPL-3.0-or-later.
// Drives AssetRipper (2.0.x, headless web mode) to export the player's install.
//
//   export-project <game folder> <output folder>
//       The Unity project the port is built from (shaders come out as placeholders; later steps fix them).
//   export-yaml <game folder> <project export folder> <output folder>
//       A second, small export in "Yaml Asset" mode of only the game files that hold shaders or audio clips.
//       lift-shaders reads the compiled shader programs from it, fix-audio-channels the clips' channel counts.
//       The files are picked from the project export's AuxiliaryFiles/path_id_map.json.
//
// AssetRipper is found with --assetripper <exe>, the ORIPORT_ASSETRIPPER environment variable, or
// tools/AssetRipper/AssetRipper.GUI.Free.exe next to the builder.
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;

namespace OriPort.Builder;

public static class AssetRipperExport
{
    // Every field of AssetRipper's settings form must be posted, or the missing ones fall back to defaults.
    static Dictionary<string, string> Settings(string shaderMode) => new()
    {
        ["ShaderExportMode"] = shaderMode,
        ["PreferOriginalTextureExtension"] = "on",
        ["BundledAssetsExportMode"] = "GroupByAssetType",
        ["ScriptContentLevel"] = "Level2",
        ["AudioExportFormat"] = "Default",
        ["ImageExportFormat"] = "Png",
        ["LightmapTextureExportFormat"] = "Exr",
        ["SpriteExportMode"] = "Yaml",
        ["TextExportMode"] = "Parse",
        ["ScriptLanguageVersion"] = "AutoSafe",
        ["ScriptExportMode"] = "Hybrid",
        ["DefaultVersion"] = "0.0.0a0",
        ["TargetVersion"] = "0.0.0a0",
    };

    public static int RunProject(string game, string output, string? exe)
    {
        var data = FindData(game);
        using var ar = AssetRipper.Start(exe);
        ar.Post("/Settings/Update", Settings("Dummy"));
        Export(ar, Path.GetDirectoryName(data)!, output);
        return 0;
    }

    public static int RunYaml(string game, string projectExport, string output, string? exe)
    {
        var data = FindData(game);
        var map = Path.Combine(projectExport, "AuxiliaryFiles", "path_id_map.json");
        if (!File.Exists(map)) throw new Exception($"not found: {map} (run export-project first)");

        // Files holding shaders or audio clips, plus what AssetRipper needs to read them.
        var wanted = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        using (var doc = JsonDocument.Parse(File.ReadAllText(map)))
            foreach (var f in doc.RootElement.GetProperty("Files").EnumerateArray())
                if (f.GetProperty("Assets").EnumerateArray().Any(a => a.GetProperty("Type").GetString() is "Shader" or "AudioClip"))
                    wanted.Add(f.GetProperty("Name").GetString()!);
        wanted.Add("globalgamemanagers");
        wanted.Add("globalgamemanagers.assets");

        // Stage the files (with their .resS / .resource companions) in a folder laid out like the game.
        var stage = Path.Combine(Path.GetTempPath(), "oriport-yaml-src");
        if (Directory.Exists(stage)) Directory.Delete(stage, true);
        var stageData = Path.Combine(stage, Path.GetFileName(data));
        Directory.CreateDirectory(stageData);
        int copied = 0;
        foreach (var name in wanted)
        {
            foreach (var src in Directory.EnumerateFiles(data, name + "*"))
            {
                var n = Path.GetFileName(src);
                if (!n.Equals(name, StringComparison.OrdinalIgnoreCase) && !n.EndsWith(".resS") && !n.EndsWith(".resource")) continue;
                File.Copy(src, Path.Combine(stageData, n), true);
                copied++;
            }
        }
        Console.WriteLine($"staged {copied} files ({wanted.Count} asset files) in {stage}");
        try
        {
            using var ar = AssetRipper.Start(exe);
            ar.Post("/Settings/Update", Settings("Yaml"));
            Export(ar, stage, output);
        }
        finally { Directory.Delete(stage, true); }
        return 0;
    }

    static void Export(AssetRipper ar, string folder, string output)
    {
        // AssetRipper runs in its own working folder: relative paths would resolve there (and load nothing).
        folder = Path.GetFullPath(folder); output = Path.GetFullPath(output);
        if (Directory.Exists(output) && Directory.EnumerateFileSystemEntries(output).Any())
            throw new Exception($"output folder is not empty: {output}");
        var sw = Stopwatch.StartNew();
        Console.WriteLine($"loading {folder} ...");
        ar.Post("/LoadFolder", new() { ["path"] = folder });
        Console.WriteLine($"loaded in {sw.Elapsed.TotalSeconds:F0} s; exporting to {output} ...");
        ar.Post("/Export/UnityProject", new() { ["path"] = output });
        if (!Directory.Exists(Path.Combine(output, "ExportedProject", "Assets")))
            throw new Exception("AssetRipper finished but wrote no ExportedProject/Assets (see its log)");
        Console.WriteLine($"exported in {sw.Elapsed.TotalMinutes:F1} min total");
    }

    static string FindData(string game)
    {
        if (File.Exists(Path.Combine(game, "globalgamemanagers"))) return Path.GetFullPath(game);
        var d = Directory.EnumerateDirectories(game, "*_Data").FirstOrDefault(x => File.Exists(Path.Combine(x, "globalgamemanagers")))
            ?? throw new Exception($"no *_Data folder with globalgamemanagers in {game}");
        return Path.GetFullPath(d);
    }

    sealed class AssetRipper : IDisposable
    {
        readonly Process _proc;
        readonly HttpClient _http;

        AssetRipper(Process proc, int port)
        {
            _proc = proc;
            _http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false })
            {
                BaseAddress = new Uri($"http://127.0.0.1:{port}"),
                Timeout = TimeSpan.FromHours(6),
            };
        }

        public static AssetRipper Start(string? exe)
        {
            exe ??= Environment.GetEnvironmentVariable("ORIPORT_ASSETRIPPER");
            exe ??= Path.Combine(AppContext.BaseDirectory, "tools", "AssetRipper", "AssetRipper.GUI.Free.exe");
            if (!File.Exists(exe)) throw new Exception($"AssetRipper not found: {exe} (use --assetripper <exe>)");
            int port = FreePort();
            var psi = new ProcessStartInfo(exe, $"--headless --port {port}")
            {
                UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true,
                WorkingDirectory = Path.GetDirectoryName(exe)!,
            };
            var p = Process.Start(psi) ?? throw new Exception("could not start AssetRipper");
            p.OutputDataReceived += (_, _) => { }; p.ErrorDataReceived += (_, _) => { };
            p.BeginOutputReadLine(); p.BeginErrorReadLine();
            var ar = new AssetRipper(p, port);
            for (int i = 0; i < 120; i++)
            {
                if (p.HasExited) throw new Exception($"AssetRipper exited at start (code {p.ExitCode})");
                try { if (ar._http.GetAsync("/").Result.IsSuccessStatusCode) return ar; } catch { }
                Thread.Sleep(500);
            }
            ar.Dispose();
            throw new Exception("AssetRipper did not answer within 60 s");
        }

        public void Post(string path, Dictionary<string, string> form)
        {
            var r = _http.PostAsync(path, new FormUrlEncodedContent(form)).Result;
            // The web UI answers form posts with a redirect back to a page.
            if (!r.IsSuccessStatusCode && r.StatusCode != HttpStatusCode.Redirect && r.StatusCode != HttpStatusCode.Found
                && r.StatusCode != HttpStatusCode.SeeOther)
                throw new Exception($"AssetRipper {path}: HTTP {(int)r.StatusCode}");
        }

        static int FreePort()
        {
            var l = new TcpListener(IPAddress.Loopback, 0);
            l.Start();
            int port = ((IPEndPoint)l.LocalEndpoint).Port;
            l.Stop();
            return port;
        }

        public void Dispose()
        {
            _http.Dispose();
            try { if (!_proc.HasExited) _proc.Kill(entireProcessTree: true); } catch { }
            _proc.Dispose();
        }
    }
}
