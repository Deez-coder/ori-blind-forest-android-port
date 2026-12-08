# Status (resume here)

**Updated:** 2026-12-07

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
- **Milestone 0, part 2: the converted game boots to the title screen in the editor** (2026-12-07). Full import
  done (about 2 h, Library about 10 GB); patch rules 1 to 18 + `setup-project --link` applied; whole project
  compiles. Smoke test `unity/Assets/OriPort/Editor/OriPortSmokeTest.cs` (windowed editor, see the guide below):
  loadBootstrap → shaderPrewarm (about 70 s warm-up) → introLogos (5 s) → titleScreenSwallowsNest (27 s), steady
  60 fps, only 3 errors. Reports: `<private workspace>/notes/smoke-4/`. Screenshots are black (placeholder
  shaders, and maybe the capture method).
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

## Next checks, in order

**Resume here (next session):**
1. Fix the 3 smoke-test errors: `_ContrastBrightUI` / `_Intensity` "already exists in the property sheet with a
   different type" (placeholder shader property types vs the game's SetVector/SetFloat), and
   `MissingReferenceException: OptionsPrefab of MenuScreenManager` (a prefab reference lost in the export: find
   which prefab, check its GUID in the export).
2. Get a picture: screenshot the Game view itself (`ScreenCapture`) to tell "capture method" from "shaders draw
   nothing"; then make a minimal working replacement for the uber shaders (even unlit textured) so scenes show.
3. Drive input in the smoke test (press Start/A through the virtual pad) to go from title → new game → first
   gameplay scene; check for errors there.
4. Speed up the editor test: skip or shorten the shader warm-up (also wanted on phones).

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
