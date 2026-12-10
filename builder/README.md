# OriPort Builder

> **Development reference only.** Players build on the phone with `converter/` (D15). This PC pipeline rebuilds the game as a
> Unity project to compare the converter against. It does not have the newest fixes (touch controls, freeze, screen copy).

A .NET 8 command-line tool that turns **your own** Ori and the Blind Forest: Definitive Edition install into an
Android build. It contains no game code or assets; every step works on files from your install, on your PC.

Build it: `dotnet build -c Release builder/OriPort.Builder` → `builder/OriPort.Builder/bin/Release/net8.0/oriport-builder.dll`.
Run a step: `dotnet oriport-builder.dll <command> ...`.

## Steps (in pipeline order)

| Command | What it does |
| --- | --- |
| `setup-project <ExportedProject> <repo>/unity/Assets/OriPort [--link]` | Adds the Input System package, sets input handling to Both, moves AssetRipper's framework DLLs out of `Assets/Plugins`, installs OriPort's Unity code into `Assets/OriPort`. |
| `convert-legacy-particles <ExportedProject>/Assets [--dry-run]` | Rewrites component types Unity 2022 no longer has (legacy particles, WorldParticleCollider, GUIText, GUITexture) in scenes and prefabs into OriPort's stand-in scripts, before Unity imports them. |
| `export-project <game folder> <output> [--assetripper <exe>]` | Starts AssetRipper 2.0 headless on a free port and exports the install as a Unity project (shaders as placeholders). |
| `export-yaml <game folder> <export-project output> <output> [--assetripper <exe>]` | Second, small AssetRipper export in "Yaml Asset" mode of only the files holding shaders or audio clips (picked from `AuxiliaryFiles/path_id_map.json`): 258 files, about 5 min. Input for `lift-shaders` and `fix-audio-channels`. |
| `patch-scripts <ExportedProject>/Assets/Scripts [--dry-run]` | Applies OriPort's source-fix rules (see `ScriptPatcher.cs`, each rule says why) to the decompiled game scripts. Fails loudly if a rule no longer matches. |
| `fix-duplicate-ids <ExportedProject>/Assets [--dry-run]` | Renumbers objects that share a file ID inside one prefab (4 UI prefabs in the export: options, inventory, skill tree, area map); Unity 2022 refuses to load such files. Each reference goes to the right copy by back-links, mention order or field name vs script type. |
| `lift-shaders <yaml shader export> <ExportedProject>/Assets [--dry-run] [--only <name>]` | D14: rebuilds each shader from this install's own compiled D3D11 programs (AssetRipper "Yaml Asset" export): disassembled with the system `d3dcompiler_47.dll`, translated instruction by instruction to HLSL, keyword variants as `multi_compile`, original blend/ZTest/ColorMask kept. Shaders it can't translate keep their stand-ins (report in `Logs/oriport-lift-shaders.txt`). |
| `fix-audio-channels <export-yaml output>/ExportedProject/Assets <ExportedProject>/Assets [--dry-run]` | Puts the right channel count into the Ogg Vorbis header of clips AssetRipper exported as mono although they have 4 channels (`m_Channels` from the `.audioclip` Yaml); recomputes the Ogg page CRC. 250 clips in this install (227 + 23 found with the full `export-yaml`). |
| `fix-bool-lists <ExportedProject>/Assets [--dry-run]` | AssetRipper writes serialized `List<bool>`/`bool[]` fields as hex strings (`LoopsToPlay: 0001`), which Unity 2022 loads short; rewrites them as YAML lists. Finds the fields from the game scripts. 3 music compositions in this install (fixes an ArgumentOutOfRange in `SoundCompositionPlayer`). |
| `replace-shaders <ExportedProject>/Assets [--dry-run]` | Rewrites AssetRipper's placeholder shaders (all 3,816) into working stand-ins with the same names and properties, so materials keep their links. |
| `convert-videos <ExportedProject>/Assets/StreamingAssets <datapack>/StreamingAssets` | .avi → .mp4 for Android (H.264 copied, AAC audio, faststart). Needs FFmpeg (`winget install Gyan.FFmpeg`). |

Still to come: the Unity build step, data-pack packaging, and one `build`
command that chains everything from a Steam install path.

All steps can be run again safely.

