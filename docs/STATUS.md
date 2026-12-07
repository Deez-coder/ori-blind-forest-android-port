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

- **Unity 2022.3.62f3 install: blocked on a Windows UAC prompt.** The downloads finished (cached by the Unity CLI),
  but the editor installer always asks for administrator rights, even with `--no-elevate -d <user folder>`.
  Nobody was there to approve it, so it timed out. The user reruns it with UAC approval (command in
  `guides/setup.md`).
- Compatibility layer, started: stand-ins for every removed component type found in scenes/prefabs (legacy
  particles, WorldParticleCollider, GUIText, GUITexture) in `unity/Assets/OriPort/Compat/`, plus the builder step
  `convert-legacy-particles` that rewrites them before Unity imports (dry run: 365 files). Not yet compiled
  inside Unity.

## Next checks, in order

1. Finish installing Unity 2022.3.62f3 + Android (`unity install 2022.3.62f3 -m android --cm --accept-eula`).
2. **Milestone 0, PC smoke test:** open the exported project in 2022.3 with the compat shims, play the first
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

- Unity editor install needs the user to approve the UAC prompt.
