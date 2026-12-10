# Status (resume here)

**Updated:** 2026-12-08

## Goal

A shareable Android port of Ori and the Blind Forest: Definitive Edition: launcher + customizable touch controls +
graphics options, a good frame rate on low-end and high-end phones. Each player builds it from their own Steam copy
(see `DECISIONS.md` D2).

## Done

- Fingerprinted the install (Unity 5.3.2, Mono) and hashed the binaries (`KNOWLEDGE.md`).
- Decompiled `Assembly-CSharp(-firstpass).dll` into the private workspace `<private workspace>\decomp\`.
- Surveyed the APIs that block a modern build (legacy particles, GUIText, MovieTexture/AVPro, Steam, XInput,
  D3D-only uber shaders).
- Unpacked the two UI kits into `ui-kits/`.
- AssetRipper 2.0.0 Unity-project export finished → `<private workspace>\extracted\project\ExportedProject`.
  Shaders are placeholders; uber shaders are about 40 feature modules in 1,549 combinations (`KNOWLEDGE.md`).
- Installed Unity Hub 4.0.2 (Microsoft Store/MSIX package, user signed in) and Unity CLI 1.3.0
  (`%LOCALAPPDATA%\Unity\bin\unity.exe`).

## In progress

- **Unity 2022.3.62f3 + Android installed** (2026-12-07) in `C:\Program Files\Unity\Hub\Editor\2022.3.62f3`: SDK
  platforms 34/35/36, build-tools 34.0.0, NDK r23b (23.1.7779620), OpenJDK 11.0.14.1. Batch mode starts with the
  user's Personal licence (checked with `-batchmode -createProject`).
- Compatibility layer, started: stand-ins for every removed component type found in scenes/prefabs (legacy
  particles, WorldParticleCollider, GUIText, GUITexture) in `unity/Assets/OriPort/Compat/`, plus the builder step
  `convert-legacy-particles` that rewrites them before Unity imports (dry run: 365 files).
- **Milestone 0, part 1 done: the game code compiles on 2022.3** (code-only project, 0 errors; see `KNOWLEDGE.md`).
  Builder `patch-scripts` holds the source-fix rules (10 so far, idempotent).
- **Milestone 0, part 2: the title screen renders correctly in the editor** (2026-12-08). Boot to
  `titleScreenSwallowsNest` with 0 errors. Fixed on the way: placeholder shaders (`replace-shaders` stand-ins, then
  `lift-shaders`), duplicate file IDs in 4 UI prefabs (`fix-duplicate-ids`), reversed-Z depth for shaders that
  write their own depth, property types the original declared wrongly. Screenshot: `<private workspace>/notes/smoke-8/`.
- Platform services done in code (compiles): Steam offline path, `OriPortVideoPlayer`, save folder, virtual pad
  for touch + Input System gamepads (D9 to D11). Builder: 18 patch rules, `convert-videos` (videos staged in
  `<private workspace>/extracted/datapack/StreamingAssets`).
- **Android layer written, compiles with javac** (against android-35 and, for the guards, android-26):
  `unity/Assets/OriPort/Android/` = kit KitActivity/Ini/TouchControlsView/TouchRenderer/TouchLayoutEditorActivity
  (package com.oriport.android), Ori TouchLayout, OriLauncherActivity, OriGameActivity, AndroidManifest.xml; C#
  `OriPortAndroid.cs` (JNI glue). Not yet built into an APK or run on a phone (D12).
- **Controller support** (user asked to make sure of it): Bluetooth/USB gamepads via the Input System into the
  virtual pad (gameplay, menus, prompts), touch overlay hides while a pad is used, pause on disconnect, rumble
  (launcher switch). To test on a phone with a real pad; also check the launcher can be navigated with a d-pad.
- Builder `setup-project` done (packages, input handling, framework DLLs, OriPort folder; idempotent). Still to do:
  export step (AssetRipper headless), Unity build step, data pack, one `build` command chaining every step.

## Direction change (2026-12-08): D15, build on the phone

The user requires that players can build without a PC. The on-device converter (`converter/`) is now the main
line; the PC pipeline stays as the development reference. Spike passed (texture + mesh into 2022 bundles in plain
C#). Converter next steps: `converter/README.md`. The Android test build (milestone 1) still matters: it is the
engine/launcher shell the converter output will run in.

**Phone state (2026-12-09, evening):** the game **boots and plays on the phone** (build 4, Galaxy S24 Ultra; user:
"runs pretty well"). Run 1 blocker (folder inside the APK) and run 2 blocker (`OutputFolder.AppData` -> `/`) fixed
with patch rules (32 total). Build 4 showed two visual bugs, both fixed and checked on PC (smoke-22/23, 0 errors):
the spirit leaf was invisible (its materials saved at alpha 0 by editor play sessions; second restore pass, 57
materials, 0 left at alpha 0) and a screen-sized box on jumps (legacy particle stand-in scaled sizes by the transform
and grew them exponentially). Build 5 checked by the user: leaf and jump dust right; reported footstep specks flying off right (pooled emitter
position, fixed, smoke-24). **Build 6 (all fixes) built 2026-12-09 ~17:23 at `builds/OriPort-test.apk`, installed over
USB 17:28; user confirmed all three fixes work**. Build 5 onwards also
writes `Player.log` (OriPortLog) so the launcher's Advanced > Export logs zip now holds the game log. USB debugging
works when the user plugs in. Keep Unity Hub open for batch builds.

**Resume here:** 1) play-test reports as they come (fix as needed); 2) a full run to the end of the 11 test scenes when convenient;
3) converter (D15, the release blocker): steps 2 (many objects + references) and 3a (HybridCLR runs
bundle MonoBehaviours from a runtime-loaded DLL, on the phone) passed 2026-12-09; IL check: the game DLL lacks only
4 types / 55 members in 2022 (all known), and `ilpatch` fixes them plus all 32 behaviour rules as IL edits (patched
DLL: 0 missing, decompiles to the same code as the PC source rules; OriPort's Platform code builds alone as
`OriPort.Runtime`); 3e passed on the phone: all 6 patched game DLLs load under HybridCLR, all 2,540 types, 2,519
static constructors and 1,363 MonoBehaviours OK. Step 4 passed on the phone: converted bundles carry the game's own
components (5.3 data + type tree, Unity reads by name); a converted squirrel timeline binds and animates under
HybridCLR. Step 5a passed on the phone: a whole level converted to a scene bundle loads with the game's own
`LoadLevelAdditiveAsync` (790 objects, 0 missing scripts, 0.2 s). Step 5b passed on PC and phone: built-in components
(physics, ParticleSystem, ...) and legacy particles (as Compat stand-ins) convert, values checked. Step 5c passed on the phone (2026-12-10): shared files
(sharedassetsN, resources) convert to their own bundles that levels reference; level 3 loads with all five, 0 missing
scripts, and spawns the game's real game controller. Build: `spike/step5c/build.sh`, run: `phone.sh` (private).
Step 5d: audio works on the phone (FSB5 copied as is); the
game has no AnimationClips. Memory is 862 MB with level 3: too much for low-end phones.
Step 6: **the game boots itself on the phone from converted data** (bootstrap -> logos -> title screen state, 60 fps),
with a blank white picture (fixed in step 7). Build/run: private `spike/step6/build.sh "<levels>"`, `boot.sh [push]`.
Step 7: **shaders converted without Unity (3,839 of 3,846); the title screen draws on the phone at 60 fps.**
Step 8: **the whole game converts (302 levels, 7 min on the PC) and is playable on the phone** into the Sunken Glades,
with the touch controls. Build/push/play: private `spike/step6/buildall.sh`, `push.sh`, `app.sh`, `play.sh`.
The user's touch test passed (2026-12-10). Memory 1.69 -> 1.38 GB in the Sunken Glades: bundles open on demand
(`OriPortScenes`, `scenedeps`, `slim`; see converter/README step 8). Second memory cut tested: **1.20 GB**. Fixed: revisited
scenes turning pink, sounds lost to a packing quirk. New touch controls, touch icons in prompts, resolution option and the
leave/return freeze fix are done (CHANGELOG 2026-12-10). Next: the user's test of the controls (Bash aim, tutorial signs,
skill tree, saving a layout), play further areas, more memory, the on-phone converter app (D15).
Phone checks: private `spike/step6/focus.sh` (freeze), `hold.sh` (buttons); they stop for phone calls.

## Next checks, in order

**Resume here (next session):**
State 2026-12-08: all shaders lifted (3,806 of 3,811), title screen correct (logo, no storm, clean audio),
the game plays through the menus and prologue into **gameplay** (walking/jumping through the first sections,
smoke test 20).
1. Builder: the AssetRipper "Yaml Asset" export step over the whole game (shaders + audio metadata; today it was
   run by hand over the 240 shader files), so `lift-shaders` and `fix-audio-channels` run from a clean install.
   The 52 clips without metadata get fixed by it.
2. The 5 shaders that don't lift yet: `SeinWater/Cross|Edge|Top` (integer `iadd`), `Standard` (`sample_c_lz`),
   one with `dcl_immediateConstantBuffer`.
3. Longer gameplay checks: the first Ori-controlled section, water (needs the SeinWater shaders), save/load.
   Presses: `-oriPressFrom titleScreenSwallowsNest -oriPress "4:Up,7:A,13:A,19:A,..."`; gameplay starts about
   140 s after the title.
4. Skip or shorten the shader warm-up (it now takes about 1 s in the editor; check on phones).
5. **Milestone 1 started (2026-12-08):** `OriPortBuild.BuildAndroid` (editor script) builds a test APK with the
   boot-to-first-playable scenes embedded (`-oriScenes first`, marker file unlocks Play). First build:
   `notes/android-build-1.log` -> `<private workspace>/builds/OriPort-test.apk`. Next: install on the user's
   phone, check it starts, measure frame time. The project now stays on the Android target (editor tests still work).

Test-project hygiene: play sessions used to save faded materials into the private project (the missing logo);
`OriPortMaterialGuard` now blocks that. If it ever happens again, `<private workspace>/tools/restore_play_materials.py`
restores colours from a Yaml export of the played scenes (see PITFALLS).

Run the smoke test (windowed, about 2 min to open + the seconds given):
`Unity.exe -projectPath <private workspace>/extracted/project/ExportedProject -executeMethod OriPortSmokeTest.Run -oriSeconds 120 -oriOut <folder> -logFile <log>`

Later:
2. **Milestone 1, one scene on a phone:** Android build (IL2CPP arm64, Vulkan + GLES 3), placeholder shaders,
   touch controls bridge. Measure frame time on a low-end phone.
3. Rewrite the uber shaders for mobile; make sure the frame rate and look hold up.
4. Launcher: import of the data pack, graphics/controls pages, Export logs.
5. Builder: automate steps 1 to 4 from a clean Steam install; test from scratch.

## Open questions

- Extract the original DXBC for the uber and Sein shaders (the reference for the mobile rewrite): AssetRipper
  option, or read the serialized Shader blobs directly.
- Do `Application.LoadLevel*` and `WWW` still compile in 2022.3 (deprecated or removed)?
- Do PC `.sav` files load unchanged on Android?
- D2b (HybridCLR, shareable APK): revisit after the milestone 1 numbers.

## Blockers

None.
