// OriPort Builder. GPL-3.0-or-later.
//
// Converts the game's StreamingAssets/*.avi into Android-friendly .mp4 for the data pack.
// Ori DE's videos are already H.264 1280x720 30 fps with PCM audio, so the video stream is copied as it is
// (no quality loss, seconds per file) and only the audio is encoded to AAC; "+faststart" puts the index at the
// front so playback starts at once. Streams a phone can't be trusted to decode (not H.264, or a profile/level
// beyond High@4.1, or larger than 1920x1080) are re-encoded to H.264 Main@4.0 instead.
using System.Diagnostics;
using System.Globalization;

namespace OriPort.Builder;

public static class VideoConverter
{
    public static int Run(string inDir, string outDir, string? ffmpeg)
    {
        ffmpeg ??= FindTool("ffmpeg");
        string ffprobe = Path.Combine(Path.GetDirectoryName(ffmpeg) ?? "", OperatingSystem.IsWindows() ? "ffprobe.exe" : "ffprobe");
        if (!File.Exists(ffprobe)) ffprobe = FindTool("ffprobe");
        Directory.CreateDirectory(outDir);

        int failed = 0;
        foreach (var src in Directory.EnumerateFiles(inDir, "*.avi").OrderBy(f => f))
        {
            string dst = Path.Combine(outDir, Path.GetFileNameWithoutExtension(src) + ".mp4");
            var probe = Exec(ffprobe, "-v", "error", "-select_streams", "v:0",
                "-show_entries", "stream=codec_name,profile,level,width,height", "-of", "default=nw=1", src);
            var info = probe.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(l => l.Split('=', 2)).Where(p => p.Length == 2).ToDictionary(p => p[0], p => p[1]);

            bool copy = info.GetValueOrDefault("codec_name") == "h264"
                        && info.GetValueOrDefault("profile") is "Baseline" or "Constrained Baseline" or "Main" or "High"
                        && int.TryParse(info.GetValueOrDefault("level"), NumberStyles.Integer, CultureInfo.InvariantCulture, out int level) && level <= 41
                        && int.TryParse(info.GetValueOrDefault("width"), out int w) && w <= 1920
                        && int.TryParse(info.GetValueOrDefault("height"), out int h) && h <= 1080;

            var args = new List<string> { "-y", "-v", "error", "-i", src, "-map", "0:v:0", "-map", "0:a:0?" };
            if (copy) args.AddRange(new[] { "-c:v", "copy" });
            else args.AddRange(new[] { "-c:v", "libx264", "-profile:v", "main", "-level", "4.0", "-preset", "slow",
                                       "-crf", "21", "-pix_fmt", "yuv420p", "-vf", "scale='min(1280,iw)':-2" });
            args.AddRange(new[] { "-c:a", "aac", "-b:a", "160k", "-ac", "2", "-movflags", "+faststart", dst });

            var sw = Stopwatch.StartNew();
            var r = Exec(ffmpeg, args.ToArray());
            if (r.ExitCode != 0 || !File.Exists(dst))
            {
                failed++;
                Console.Error.WriteLine($"FAILED   {Path.GetFileName(src)}: {r.Error.Trim()}");
                continue;
            }
            Console.WriteLine($"{(copy ? "copied " : "encoded")}  {Path.GetFileName(src),-26} {Mb(src),7:F1} MB -> {Mb(dst),7:F1} MB  ({sw.Elapsed.TotalSeconds:F0} s)");
        }
        return failed == 0 ? 0 : 1;
    }

    static double Mb(string f) => new FileInfo(f).Length / 1048576.0;

    static string FindTool(string name)
    {
        string exe = OperatingSystem.IsWindows() ? name + ".exe" : name;
        foreach (var dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator))
        {
            string p = Path.Combine(dir.Trim(), exe);
            if (File.Exists(p)) return p;
        }
        // winget's FFmpeg package (Gyan.FFmpeg) lives under the user's WinGet packages folder.
        string winget = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                                     "Microsoft", "WinGet", "Packages");
        if (Directory.Exists(winget))
        {
            var hit = Directory.EnumerateFiles(winget, exe, SearchOption.AllDirectories).FirstOrDefault();
            if (hit != null) return hit;
        }
        throw new FileNotFoundException($"{name} not found; install FFmpeg (winget install Gyan.FFmpeg) or pass --ffmpeg <path>");
    }

    sealed record Result(int ExitCode, string Output, string Error);

    static Result Exec(string exe, params string[] args)
    {
        var psi = new ProcessStartInfo(exe) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        foreach (var a in args) psi.ArgumentList.Add(a);
        using var p = Process.Start(psi)!;
        var stdout = p.StandardOutput.ReadToEndAsync();
        var stderr = p.StandardError.ReadToEndAsync();
        p.WaitForExit();
        return new Result(p.ExitCode, stdout.Result, stderr.Result);
    }
}
