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
                case "convert-legacy-particles":
                    if (args.Length < 2) return Usage();
                    return LegacyParticleConverter.Run(args[1], dryRun: args.Contains("--dry-run"));
                case "patch-scripts":
                    if (args.Length < 2) return Usage();
                    return ScriptPatcher.Run(args[1], dryRun: args.Contains("--dry-run"));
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

    static int Usage()
    {
        Console.Error.WriteLine("""
            usage: oriport-builder <command> [args]

              convert-legacy-particles <Assets folder> [--dry-run]
                  Rewrite legacy particle components (EllipsoidParticleEmitter, ParticleAnimator,
                  ParticleRenderer) in .unity/.prefab files into OriPort's compatibility MonoBehaviours,
                  so Unity 2022 keeps them on import.

              patch-scripts <Scripts folder> [--dry-run]
                  Apply OriPort's source-fix rules to the decompiled game scripts.

              convert-videos <StreamingAssets folder> <output folder> [--ffmpeg <path>]
                  Turn the game's .avi videos into Android-friendly .mp4 (H.264 copied when possible, AAC audio).
            """);
        return 2;
    }
}
