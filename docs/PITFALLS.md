# Pitfalls

- **ilspycmd latest won't install on .NET SDK 8** ("Format version is higher than supported"). Fix:
  `dotnet tool install -g ilspycmd --version 9.1.0.7988`. (2026-12-07)
- **AssetRipper 2.0.0 has no `--launch-browser` flag.** Use `AssetRipper.GUI.Free.exe --headless --port 8889`,
  then `POST /LoadFolder` and `POST /Export/UnityProject` with form field `path`. (2026-12-07)
- **The UI kit zips use backslashes as path separators.** `unzip` (Git Bash) fails on them; extract with
  PowerShell `Expand-Archive`. (2026-12-07)
- **`winget install Unity.UnityHub --silent` can "succeed" without installing anything** (no folder, no uninstall
  entry), likely a UAC prompt that got no answer. Install the Hub interactively. (2026-12-07)
- **Unity Hub 4 from the Microsoft Store lives in `C:\Program Files\WindowsApps\UnityTechnologies.UnityHub_*`** and
  has no CLI (`editors` → "not supported by the native Unity Hub"). Use the standalone Unity CLI. (2026-12-07)
- **The Unity CLI installer installs "skills" into every AI agent client** unless `UNITY_CLI_SKIP_SETUP=1` is set.
  Set it. (2026-12-07)
- **`unity editors -r` lists only current streams (Unity 6+);** 2022.3 still installs by exact version
  (`2022.3.62f3`). (2026-12-07)
- **The Unity editor installer always asks for admin rights**, even with the CLI's `--no-elevate` and `-d <user
  folder>`. A UAC prompt with nobody to answer times out (`ELEVATION_CANCELLED`). Run the install while someone can
  approve it; the downloads are cached for `--resume`. (2026-12-07)
- **Unity CLI 1.3.0 went silent** (no output, exit 0, nothing installed) after an install that failed on UAC; even
  `--dry-run` printed nothing. What worked: run the cached installers in `%APPDATA%/UnityHub/downloads/portable-*`
  directly and elevated (`UnitySetup64-<ver>.exe /S /D=<editor root>`, then
  `UnitySetup-Android-Support-for-Editor-<ver>.exe /S /D=<editor root>`), then unpack the SDK/NDK/JDK zips into
  `Editor/Data/PlaybackEngines/AndroidPlayer/`: `OpenJDK/`, `NDK/`, and
  `SDK/{build-tools/34.0.0, platforms/android-3x, platform-tools, tools, cmdline-tools/6.0}`. (2026-12-07)
- **Never write a knowledge-base folder README with `cat >` without checking it exists first.** On 2026-12-07 the
  KB's existing `android/README.md` was overwritten this way (the KB is not under git, no backup). It was rebuilt
  from the guides' headings. Check with `ls` first, and append or edit instead of replacing.

## Unity batch import goes idle without exiting (2026-12-07)

After the full first import (about 2 h), Unity 2022.3.62f3 in `-batchmode -quit` stopped logging at "Loading style
catalogs" and sat at about 0.1 core for over 20 minutes without "Exiting batchmode". Killing it lost nothing:
the import results are cached in `Library/`, so the next open only re-checks them. If the log hasn't moved for
about 20 minutes and the CPU is idle, stop the process and reopen. Also, `du -sh Library` on a 10 GB Library
with hundreds of thousands of files takes minutes on Windows; don't use it in a watchdog loop (use free disk space).

## "No valid Unity Editor license found" after a night idle (2026-12-08)

The windowed editor (not batch mode) refused to start: "Token not found in cache" / "No ULF license found", even
though Unity Hub showed an active Personal licence. Having the user open Unity Hub refreshed the token and the next
start worked ("Successfully updated license"). The log line "Access token is unavailable; failed to update" right
before a successful update is harmless.

## Lifted shaders drew nothing: reversed Z (2026-12-08)

The first lifted build showed only the UI over a flat haze. Cause: the original vertex programs write their own
depth in D3D's old convention; Unity 2022 renders with reversed Z. The translator now converts depth when a
program's depth isn't made from the projection's depth row (2026-12-11: merely *using* that row, for fog, had fooled it, and the water was invisible).

## Listening tests that mute mixer groups prove nothing (2026-12-08)

The game writes its mixer volumes every frame, so muting a group from the test was undone at once and the first
listening test was inconclusive. Mute the `AudioSource`s instead (`src.mute`), one clip at a time.

## AssetRipper quad Vorbis clips sound "underwater" (2026-12-08)

4-channel clips export with a 1-channel Vorbis header; Unity plays them as garbled mono. Fixed by
`fix-audio-channels`.

## Stand-in components set up in Start are too late (2026-12-08)

Game scripts that cache renderers in Awake (TransparencyAnimator) see nothing if a stand-in builds its renderer in
Start. Build in Awake with an early `DefaultExecutionOrder`.


## The title logo vanished: the editor saved a faded material (2026-12-08)

The game fades scene objects by writing to their shared material (TransparencyAnimator). In the editor that
material is a project asset, and Unity saved it with alpha 0 after a run faded the logo out; every later run then
read 0 as the logo's original alpha. Fixed with `OriPortMaterialGuard` (discards play-mode material changes,
refuses to save .mat files while playing; smoke test 15 logged "Not saving 242 material(s)"). The damaged
colours were restored from AssetRipper Yaml exports of the played scenes (levels 0-3, 59, 60, 302 with their
sharedassets and resources.assets): 171 materials restored, 66 left unmatched (not from those scenes).
**Correction (2026-12-09):** test APKs are built from this same project, so they inherited every damaged
material: the user's phone run showed the spirit leaf invisible through the leaf-journey cutscene (its 5
materials were saved at alpha 0 on 2026-12-08 14:43-16:27). Second pass over all 476 materials written since the
import (`tools/restore_play_materials.py notes/changed-mats-2.txt --clean <played-yaml> --clean <prologue-yaml>`,
prologue-yaml = levels 4, 53, 55, 63): 57 more restored, 0 left at alpha 0. Matching fixes that made it work:
restore only colour properties all candidates agree on (lookalikes differ in atlas offsets); clean materials whose
texture lives outside the export are a wildcard group (exact texture matches win); counter-named generated
textures (`Texture2D_1425`) are compared by kind only. 4 set by hand (twins / remaining value; 2 glows at 0.50 of
an ambiguous 0.50-or-1). Players' builds (D15 converter) start from the game files, not this project.
TransparencyAnimator multiplies by `OriginalAlpha` read from the shared material once, so a saved 0 is permanent.

## Legacy particle sizes: modern Hierarchy scaling and compounding growth (2026-12-09)

The user saw a big box over Ori/Naru on every jump: `seinJumpDustEffectParticles` (dust under a 3.7x prefab
with a (1.25, 2) child scale). The stand-in set `scalingMode = Hierarchy`, so the ParticleSystem multiplied the
legacy world-unit sizes by the transform scale (up to 7.4x), and size growth was `exp(sizeGrow * life)` (17x for
this dust). Fixed: World-space emitters use `Shape` scaling (positions already go through the transform), and
growth is linear, `1 + sizeGrow * t` (community measurement: size 100, sizeGrow 0.5 -> 150 after 1 s).

## AssetRipper writes bool lists as hex strings (2026-12-08)

`List<bool> LoopsToPlay` came out as `LoopsToPlay: 0001` (the byte-array form); Unity 2022 loads it short and the
music player indexed past the end. `fix-bool-lists` rewrites such fields as YAML lists.

## Android texture format set after the platform switch: every texture imported twice (2026-12-08)

The first Android build switched with `-buildTarget Android` (Unity's default texture format), then the build
script selected ASTC, so all ~10,300 textures were converted again (about an hour lost). Pass
`-setDefaultPlatformTextureFormat astc` with `-buildTarget Android`; the script now only changes the format when it
differs, with a warning.

## Mono.Cecil in a .NET 8 tool: typeof() imports System.Private.CoreLib (2026-12-09)

`module.ImportReference(typeof(byte[]))` made the patched game DLL reference System.Private.CoreLib 8.0, which the
phone doesn't have. The resolver check passed because Cecil's DefaultAssemblyResolver also searches the tool's own
.NET runtime. Build types from `module.TypeSystem` (or `new TypeReference(..., module.TypeSystem.CoreLibrary)`);
`ilcheck` now flags any reference that resolves outside the given dirs. Also: C# source can't tell a field from a
property, compiled IL can (the Compat `Particle` had fields; the game calls `get_position`).

## Scene bundles written outside Unity: the editor accepts what the phone player rejects (2026-12-09)

A converted level loaded fine in the editor but crashed (SIGSEGV) or lost its scripts on the phone, three times over:
a template scene bundle that depended on another bundle (dangling `PreloadData` entries), MonoScripts in the scene file
instead of `.sharedAssets`, and 64-bit hash-like object IDs in the scene file (Unity numbers scene objects 1, 2, 3...).
Mirror what Unity's own scene bundles look like, and always test on the device: an editor pass proves little here.
Also: my phone test script first missed the crash (it waited for a "done" line); it now stops and says so when the
process dies.

## Copying another file's prefab into each level pulls in the whole game (2026-12-09)

Following references out of a level and copying each referenced prefab hierarchy turned 25 references into 600
hierarchies (the player, the game controller, menus: prefab fields reference more prefabs). Shared files need their own
bundles, referenced by the levels, as Unity's own builds do with sharedassetsN.assets.

## Template objects outlive their use (2026-12-09)

Adding prototypes to the template scene (Camera, Rigidbody, joints) left them in every converted scene file as
"dangling" components: the scene file used to drop only the classes it knew. Keep a list of what to keep (scene
settings), not of what to remove.

## "Not compatible with this newer version of the Unity runtime": the AssetBundle object was not at path ID 1 (2026-12-10)

A bundle whose objects keep their source path IDs was refused with this message: a source Material had path ID 1, the
ID of the bundle's own AssetBundle object. (First blamed on load order; bundles in fact load in any order.)

## Scripts missing on objects of other bundles: the scene's PreloadData was empty (2026-12-10)

MonoBehaviours outside the scene file lose their script when they load only because a reference is followed. List
everything the scene reaches in the scene bundle's `PreloadData`, MonoScripts first. A check that only counts missing
scripts in the scene itself does not see this: count the log's "referenced script" lines.

## Delete a report before the run that writes it (2026-12-10)

The editor crashed before writing its report, the script printed the previous run's file, and a wrong cause was
documented. Check scripts must remove old output first and treat a missing report as a failure.

## Frozen after leaving the app: the game's own runInBackground switching (2026-12-10)

`GameController.OnApplicationFocus` turns `Application.runInBackground` off/on with focus. On Android that could leave Unity's
loop stopped: "Timeout (2000 ms) while trying to pause the Unity Engine", then no frames ever. The first test (home screen at
the title) did not reproduce it; a settings popup plus recents during play did. Two traps: the test app's `[GAME]`
log lines end after 60 s (not a freeze), and whole-process CPU is a poor measure; count `UnityMain` thread ticks.

## The phone in tests is someone's phone (2026-12-10)

Scripts that tap or take screenshots check for a call and that the game is in front first; a screenshot that caught
something personal is deleted.

## Screen textures are upside down when Direct3D shaders are translated to OpenGL (2026-12-10)

Unity decides the texture direction when it compiles a shader, so D3D11 bytecode holds D3D's rule as plain numbers. It
translates without an error and looks almost right. Look for a mirrored ghost of the scene. Effects that use
`_ProjectionParams.x` are safe: Unity sets it per platform.

## Prompt icons lost their edges: the game's icon mesh (2026-12-10)

The game draws each prompt icon on a mesh trimmed to its own picture, so a new texture on it shows only its middle. Replace the
mesh as well. The first "fix" redrew the joystick picture without looking at why its ring was missing.

## A bug described in the user's words was the bug (2026-12-10)

"A flipped around version of the terrain" was literally the cause, while contrast-boosted screenshots showed nothing. Ask for the
moment it is clearest and take the picture then.

## Docs drift when only the changelog is updated (2026-12-10)

`docs/README.md` still said "Nothing runs yet" and STATUS opened with a three-day-old plan while the game was playable. When a
milestone lands, rewrite STATUS instead of adding lines to it.

## .NET on Android: no OpenSSL, no .NET folder (2026-12-10)

A NativeAOT program aborts with "Cannot get required symbol ... from libssl" at the first MD5/SHA call, libraries included, and
Mono.Cecil can't resolve `netstandard`/`mscorlib` from a .NET install that isn't there. Both work on the PC and hide until the
phone. Own hashes (`Hashes.cs`); give Cecil's resolver every folder; `netstandard.dll` next to the compat layouts.

## Converted objects pointing at objects not converted yet

A converter that fills in each object while walking the tree silently drops references further down it (930 joints lost their connected body, found only when a
tester couldn't pass the first lake). Give every object its ID first, fill them in after, and count references before and after.

## "No valid Unity Editor license found" in a command-line build

Unity Hub was closed: it provides the licence. Start the Hub (signed in) and build again (2026-12-10).

## A push block falls through the ground when grabbed (2026-12-11, cause unknown, one-off)

**Gone with a new save**, before the tester had the workaround: probably a bad value in that save. The workaround is off (`OriPortBlocks.Move`), logging stays.

S24 Ultra, 0.1.3, sunkenGladesSpiritCavernsPushBlockIntroduction. The log has no record of the fall; on the next load, "Infinity or NaN ... pushBlockLight" (the save may
hold it). Checked and the same as the original: the block's mesh, rigidbody and materials, layer names and collision matrix, script execution order, Sein's body. No old
baked collision data in the meshes. The game's own push and pull, simulated in Unity on the PC, don't fall. Not checked: the game's code under HybridCLR on the phone.
Worked around in 0.1.4, which logs "block held" and "block let go".

## A test that can't fail: the water's test colours (2026-12-11)

A red-to-green pattern on the water looked just like the pink sky behind it, so "no change" meant nothing. A black, blue and green one showed at once
that the water wasn't drawn at all. Before that, the reflection picture being right had pointed away from the real fault: check that the object is
drawn before checking what it shows.

## "Again when empty" races with "destroy when empty" (2026-12-11)

A stand-in that restarts an effect at zero particles must leave the scripts that end it a frame to see the zero first.

## "The fix doesn't work": the fix wasn't in use (2026-12-11)

A tester ran 0.1.5 without setting the game up again; the launcher said so but also "You can still play without it". Look at `info.txt` ("by an older
version") and at `install.log` before judging a fix in the converter.
