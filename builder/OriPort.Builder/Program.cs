// OriPort Builder. GPL-3.0-or-later.
// Turns the player's own Ori DE install into an Android build. Each step is a subcommand so it can be
// run and checked on its own; the full pipeline will chain them.
namespace OriPort.Builder;

public static class Program
{
    public static int Main(string[] args)
    {
        if (args.Length == 0) return Usage();
        try
        {
            switch (args[0])
            {
                case "export-project":
                    if (args.Length < 3) return Usage();
                    return AssetRipperExport.RunProject(args[1], args[2], Opt(args, "--assetripper"));
                case "export-yaml":
                    if (args.Length < 4) return Usage();
                    return AssetRipperExport.RunYaml(args[1], args[2], args[3], Opt(args, "--assetripper"));
                case "convert-legacy-particles":
                    if (args.Length < 2) return Usage();
                    return LegacyParticleConverter.Run(args[1], dryRun: args.Contains("--dry-run"));
                case "patch-scripts":
                    if (args.Length < 2) return Usage();
                    return ScriptPatcher.Run(args[1], dryRun: args.Contains("--dry-run"));
                case "setup-project":
                    if (args.Length < 3) return Usage();
                    return ProjectSetup.Run(args[1], args[2], link: args.Contains("--link"));
                case "fix-duplicate-ids":
                    if (args.Length < 2) return Usage();
                    return DuplicateIdFixer.Run(args[1], dryRun: args.Contains("--dry-run"));
                case "fix-bool-lists":
                    if (args.Length < 2) return Usage();
                    return BoolListFixer.Run(args[1], dryRun: args.Contains("--dry-run"));
                case "fix-audio-channels":
                    if (args.Length < 3) return Usage();
                    return AudioChannelFixer.Run(args[1], args[2], dryRun: args.Contains("--dry-run"));
                case "lift-shaders":
                    if (args.Length < 3) return Usage();
                    int oi = Array.IndexOf(args, "--only");
                    return ShaderLifter.Run(args[1], args[2], dryRun: args.Contains("--dry-run"), only: oi > 0 && oi + 1 < args.Length ? args[oi + 1] : null);
                case "replace-shaders":
                    if (args.Length < 2) return Usage();
                    return ShaderReplacer.Run(args[1], dryRun: args.Contains("--dry-run"));
                case "convert-videos":
                    if (args.Length < 3) return Usage();
                    int fi = Array.IndexOf(args, "--ffmpeg");
                    return VideoConverter.Run(args[1], args[2], fi > 0 && fi + 1 < args.Length ? args[fi + 1] : null);
                default:
                    return Usage();
            }
        }
        catch (Exception e)
        {
            Console.Error.WriteLine($"error: {e.Message}");
            return 1;
        }
    }

    static string? Opt(string[] args, string name)
    {
        int i = Array.IndexOf(args, name);
        return i > 0 && i + 1 < args.Length ? args[i + 1] : null;
    }

    static int Usage()
    {
        Console.Error.WriteLine("""
            usage: oriport-builder <command> [args]

              export-project <game folder> <output folder> [--assetripper <exe>]
                  Export the install as a Unity project with AssetRipper (headless).

              export-yaml <game folder> <export-project output> <output folder> [--assetripper <exe>]
                  Small "Yaml Asset" export of only the files holding shaders or audio clips (input for
                  lift-shaders and fix-audio-channels).

              convert-legacy-particles <Assets folder> [--dry-run]
                  Rewrite legacy particle components (EllipsoidParticleEmitter, ParticleAnimator,
                  ParticleRenderer) in .unity/.prefab files into OriPort's compatibility MonoBehaviours,
                  so Unity 2022 keeps them on import.

              patch-scripts <Scripts folder> [--dry-run]
                  Apply OriPort's source-fix rules to the decompiled game scripts.

              setup-project <ExportedProject folder> <repo unity/Assets/OriPort folder> [--link]
                  Packages (Input System), input handling "Both", framework DLLs out of Plugins, and OriPort's
                  Unity code into Assets/OriPort (copied; --link makes a directory link for development).

              fix-duplicate-ids <Assets folder> [--dry-run]
                  Renumber objects that share a file ID inside one prefab/scene (Unity 2022 won't load those).

              fix-bool-lists <Assets folder> [--dry-run]
                  Rewrite List<bool>/bool[] fields AssetRipper wrote as hex strings into YAML lists.

              fix-audio-channels <yaml audio export folder> <Assets folder> [--dry-run]
                  Correct the channel count in exported Ogg clips (4-channel clips come out labelled mono).

              lift-shaders <yaml shader export folder> <Assets folder> [--dry-run] [--only <name part>]
                  Rebuild shaders from this install's compiled D3D11 programs (AssetRipper "Yaml Asset" export),
                  translated to HLSL, replacing the placeholders/stand-ins of the same name.

              replace-shaders <Assets folder> [--dry-run]
                  Rewrite AssetRipper's placeholder shaders into working stand-ins with the same names and
                  properties (uber shaders, post-processing, image effects, particles/FX).

              convert-videos <StreamingAssets folder> <output folder> [--ffmpeg <path>]
                  Turn the game's .avi videos into Android-friendly .mp4 (H.264 copied when possible, AAC audio).
            """);
        return 2;
    }
}
