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
- **Milestone 0, part 2 (full asset import + first scene) in progress.** C: (the only drive) had about 118 GB free
  at the start, after the user cleared space. Plan: import in place in the AssetRipper export
  (it can be regenerated), not a copy, and watch the size of `Library/` (10k textures, 191k materials,
  3.8k shaders). Stop the import if free space drops below about 10 GB.
  **Running since 18:52** (watchdog log: `<private workspace>/notes/full-import-watch.log`). The export got
  patch rules 1 to 10 before the import; apply the newer rules (Steam guard, video, saves) after it finishes.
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
  Note: the running import's export was prepared by hand before `setup-project` existed; Input System +
  activeInputHandler still have to be applied to it after the import (run `setup-project ... --link`).

## Next checks, in order

1. **Milestone 0, PC smoke test:** open the exported project in 2022.3 with the compat shims, play the first
   scene in the editor on Windows. This proves the code + asset upgrade before any Android work.
3. **Milestone 1, one scene on a phone:** Android build (IL2CPP arm64, Vulkan + GLES 3), placeholder shaders,
   touch controls bridge. Measure frame time on a low-end phone.
4. Rewrite the uber shaders for mobile; make sure the frame rate and look hold up.
5. Launcher: import of the data pack, graphics/controls pages, Export logs.
6. Builder: automate steps 2 to 5 from a clean Steam install; test from scratch.

## Open questions

- Extract the original DXBC for the uber and Sein shaders (the reference for the mobile rewrite): AssetRipper
  option, or read the serialized Shader blobs directly.
- Do `Application.LoadLevel*` and `WWW` still compile in 2022.3 (deprecated or removed)?
- Do PC `.sav` files load unchanged on Android?
- D2b (HybridCLR, shareable APK): revisit after the milestone 1 numbers.

## Blockers

None.
