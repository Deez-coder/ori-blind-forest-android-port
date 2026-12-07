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
- Started the AssetRipper 2.0.0 Unity-project export → `<private workspace>\extracted\project\`.

## In progress

- AssetRipper export (long-running). When it finishes: count shaders and uber-shader variants, check the scripts
  AssetRipper wrote, and check whether its shader export is usable as a reference.

## Next checks, in order

1. Install Unity Hub + **Unity 2022.3 LTS** with the Android Build Support module (SDK/NDK/OpenJDK).
2. **Milestone 0, PC smoke test:** open the exported project in 2022.3 with the compat shims, play the first
   scene in the editor on Windows. This proves the code + asset upgrade before any Android work.
3. **Milestone 1, one scene on a phone:** Android build (IL2CPP arm64, Vulkan + GLES 3), placeholder shaders,
   touch controls bridge. Measure frame time on a low-end phone.
4. Rewrite the uber shaders for mobile; make sure the frame rate and look hold up.
5. Launcher: import of the data pack, graphics/controls pages, Export logs.
6. Builder: automate steps 2 to 5 from a clean Steam install; test from scratch.

## Open questions

- How many uber-shader variants assets actually use?
- Do `Application.LoadLevel*` and `WWW` still compile in 2022.3 (deprecated or removed)?
- Do PC `.sav` files load unchanged on Android?
- D2b (HybridCLR, shareable APK): revisit after the milestone 1 numbers.

## Blockers

- **Unity Hub + licence (user step).** `winget install Unity.UnityHub` reported success but no Hub executable or
  uninstall entry exists (probably a UAC prompt that got no answer during a silent install). The user installs Unity
  Hub from unity.com, signs in with their Unity account (a free Personal licence), then installs **2022.3 LTS** with
  *Android Build Support* (+ OpenJDK and Android SDK & NDK). Claude can't sign in for them.
