# Decisions

## D1: A managed rebuild, not a matching decomp (2026-12-07)

Ori is Unity 5.3.2 + Mono. All game logic is C# in `Assembly-CSharp.dll`, which ILSpy turns back into readable C#.
There is no native game code to split, match or statically recompile. N64Recomp-style or splat-style matching
work does not apply.

**Route:** decompiled C# + AssetRipper project → patched for a modern Unity → built for Android with IL2CPP. IL2CPP
compiles the C# ahead of time into native arm64 code; that is the "native" part.

Rejected: running the Windows build through Winlator/Box64 + DXVK (not a port, slow on low-end phones). Kept as
an oracle for comparing behaviour.

## D2: Shareable = our code only, and every player builds from their own copy (2026-12-07)

*The PC builder is superseded by D15 (players build on the phone). Publishing only our own code still stands.*

The user wants to share the port. Decompiled code, extracted assets and original binaries can never be published.
What we publish:

1. **This repository**: launcher (from the user's launcher UI kit), touch controls (from the touch controls kit),
   the Android platform layer, rewritten shaders, compatibility shims, patches as diffs, and the builder.
2. **OriPort Builder** (Windows tool): points at the player's Steam install, checks the hashes in
   `knowledge/the-game.md`, decompiles and patches the code, exports the assets, and runs Unity in batch mode. It produces
   two outputs: a personal **APK** and a **data pack**.
3. The launcher on the phone **imports the data pack**, and Play stays locked until it is there.

Why the data pack is separate from the APK: about 11 GB of data cannot go inside an APK (a 4 GB zip limit applies
in practice), and keeping it separate means a launcher or code update doesn't require recopying the data.

Why a PC step at all: the Windows build's assets are Unity 5.3 D3D-only serialized files. Turning them into
Android data needs the Unity Editor (AssetBundle build, texture compression, shader compilation). This can't be
done on a phone.

**Alternative kept open (D2b):** a fully shareable APK with no game code, which loads the player's patched
`Assembly-CSharp.dll` at runtime through **HybridCLR** (an IL interpreter for IL2CPP). It is easier to distribute,
but the interpreter slows down game logic. We'll revisit once there are frame-time numbers from D2's build on a
low-end phone.

## D3: Unity 2022.3 LTS, arm64 + armv7, Vulkan with GLES 3 fallback (2026-12-07)

- Unity 5.3's Android player builds 32-bit ARMv7 only. Many recent phones (Pixel 7 and later, newer ARMv9 chips)
  cannot run 32-bit apps at all.
- Modern Unity supports arm64 only with IL2CPP (Mono on Android is ARMv7 only); that's from Unity's docs and
  hasn't been re-checked here `?`.
- 2022.3 is the last LTS that still has GLES 3.0 and a mature Vulkan backend; GLES 2 is gone, and every GPU since
  about 2014 has GLES 3. Unity 6 is not needed.
- armv7 is kept as a second ABI for old 32-bit-only phones; it costs only build time.

## D4: Compatibility shims instead of rewriting gameplay files (2026-12-07)

The removed APIs (`ParticleEmitter`/`ParticleAnimator`, `GUIText`/`GUITexture`, `MovieTexture`, AVPro, user32,
Steamworks, XInput) are reimplemented as **our own** classes with the same names and members, in a `Compat`
assembly. The builder rewrites references with a small, reviewable patch set. Patches stay small, and the same
shims can serve other old Unity ports (they will go into the knowledge base).

- Legacy particles → shim on top of `ParticleSystem`.
- `GUIText`/`GUITexture` → shim on top of TextMesh / a screen-space quad.
- AVPro / `MovieTexture` → `VideoPlayer`. The builder transcodes `StreamingAssets/*.avi` to H.264 `.mp4` (ffmpeg).
- Steamworks → a no-op platform layer (local achievements at most). The builder requires the player's own install
  files, and nothing in the port defeats any check.
- XInput → Unity's Input System gamepad + the touch controls.

## D5: Launcher and touch controls from the user's kits; project licence GPL-3.0-or-later (2026-12-07)

Both kits come from the user's SMO Android Port and are GPL-3.0-or-later, so this project uses the same licence.

- The launcher is `KitActivity` (plain Java, no AndroidX), the entry activity. The game runs as a subclass of
  `UnityPlayerActivity` in its own `:game` process, started only by the launcher ("launcher requirement").
- Touch controls: `TouchControlsView` sits over Unity's view; its state reaches Unity through a small Java↔C# bridge
  that is polled once a frame. The layout is rearranged for Ori's actions (jump, Bash, Spirit Flame, Charge Flame,
  Glide/Grab, map, ability menu), not the Switch layout.
- Settings: the kits' `Ini` files in `files/config/` (`graphics.ini`, `controls.ini`), read by the Unity side
  at start; `controls.ini` is reread while the game runs.

## D6: Saves go to `persistentDataPath` (2026-12-07)

`OutputFolder.PlayerDataFolderPath` is patched to `Application.persistentDataPath`. The launcher offers save
import/export (copying PC `saveFileN.sav` files) once loading a PC save on Android has been tested.

## D7: Compile the code alone before importing the assets (2026-12-07)

A code-only Unity project (scripts + managed plugins + compat) compiles in minutes and needs almost no disk, while
the full import (10k textures, 191k materials) takes hours and a lot of disk. All compile errors were fixed this
way first.

## D8: Source fixes are builder rules, not shipped patch files (2026-12-07)

`builder patch-scripts` applies rules (file, regex, replacement, reason) to the player's own decompiled scripts.
The repo then holds no copies or diffs of game code beyond the short patterns themselves. A rule that stops
matching fails loudly (so a different game build is noticed), and rerunning is harmless (guards).

## D9: No Steam stand-in; let the game's own offline path run (2026-12-07)

The game already handles a missing Steam DLL by going offline (achievements and leaderboards off). Faking Steam
(e.g. a stub that says "logged in, owns the app") would gain nothing and would look like bypassing an ownership
check. So SteamworksManaged.dll stays as it is, and with no native library on Android it fails into offline mode.
One unguarded call gets a null check. Possible later: local achievements shown in the launcher.

## D10: Videos through UnityEngine.Video, converted to H.264 MP4 (2026-12-07)

The only AVPro user is WindowsVideoPlayer behind the game's IVideoPlayer interface, so an OriPort implementation
plugs in with one rule. H.264 (Main profile) MP4 with AAC is hardware-decoded on every Android phone; the builder
converts the 10 .avi files (ffmpeg) into the data pack.

## D11: One virtual pad at XboxControllerInput for touch and Android gamepads (2026-12-07)

Every gamepad binding in the game goes through `XboxControllerInput.GetAxis/GetButton`, so one injection point
covers gameplay and menus, and the game's own bindings stay as they are. `OriPortVirtualPad` merges the
touch-controls state (from the Android overlay) and Input System gamepads (Unity's Input System normalises Android
controller layouts, while the game's legacy path assumes Windows axis numbers). Exclusive on Android, merged on PC
for testing. Input handling is "Both" so the game's keyboard/legacy code still compiles and runs.

## D12: Android app = kit launcher + UnityPlayerActivity subclass in ":game"; minSdk 26, target 35 (2026-12-07)

*The touch layout below (Xbox buttons) is superseded by D16.*

- `OriLauncherActivity` (KitActivity) is the only entry point (launcher requirement); Play is locked until a data
  pack with `oriport-datapack.json` is in `<external files>/data/`. `OriGameActivity` extends `UnityPlayerActivity`,
  runs in `:game`, overlays the kit's `TouchControlsView`, and leaves the touch state in static fields read by
  `OriPortAndroid.cs` (cached JNI field IDs, no allocations, pulled at the first input read of each frame).
- Touch layout: the kit's bit order is kept (its touch rules depend on it); face buttons moved to Xbox positions
  (A bottom, B right, X left, Y top) with their own letters, since Ori's prompts are Xbox ones; SHAKE, R3 and PLUS
  hidden (`TouchLayout.HIDDEN`); the house button pulses Start (pause menu). One mapping table in OriGameActivity.
- **minSdk 26 (Android 8.0)** instead of the kits' 30: compiling against android-26 showed only one helper
  (`TouchLayoutEditorActivity.fullScreen`) needs newer APIs; it now has a guard plus the immersive-sticky fallback.
  Reaches more low-end phones. **targetSdk 35** (needed for `setFrameRateBoostOnTouchEnabled`).
- No FPS-cap option: see the `maximumDeltaTime` note in `knowledge/on-the-phone.md` (the game would slow down, not skip).

## D13: 60 fps target set at boot; resolution scale from the launcher (2026-12-07)

Unity on Android defaults to 30 fps. With Ori's `maximumDeltaTime = 1/60` that would halve the game's speed, so
`OriPortBoot` (BeforeSceneLoad) sets `Application.targetFrameRate = 60` on every platform. It also applies
`graphics.ini` (resolution scale 50-100% via `Screen.SetResolution`, FPS counter) and logs device facts.
Quality presets will hook in with the mobile shaders.

## D14: Lift the original D3D11 shader programs to HLSL on the player's PC (2026-12-08)

AssetRipper's free edition only exports placeholder shaders (decompilation is a paid feature). Its "Yaml Asset"
export, however, keeps every shader's compiled D3D11 programs (LZ4 blob) and the ShaderLab skeleton (passes,
blend/ZTest/ColorMask, tags, fallback). Unity's binding table next to each program gives the constant and texture
names (see the knowledge base topic `unity/shader-bytecode-unity5.md`).

The programs use a small instruction set (about 30 Shader Model 4 instructions cover nearly all of them). So the
builder will **translate each program mechanically into HLSL** and write a Unity shader with the original state.
Unity then compiles it for Vulkan and GLES 3. Like every other step, this runs on the player's own install
(disassembly with `d3dcompiler_47.dll`, which every Windows 10/11 has), so the repository still holds no game code.

- Why: exact look for 3,816 shaders at once. A hand rewrite would take weeks and still differ in the details.
- Rejected: hand-writing every module first (slow, inexact; kept as the later mobile-optimisation path where a
  lifted shader turns out too heavy for phones); HLSLcc to GLSL (GLES only, no Vulkan, harder to integrate in
  Unity 2022); buying AssetRipper Premium for its decompiler (paid, and not something each player could run).
- The `replace-shaders` stand-ins stay as the fallback for any shader the lifter can't handle.
- Risk: PC-grade shaders may be heavy on low-end phones (vertex-side interaction effects, many texture layers).
  Measure in milestone 1, then optimise the costly modules by hand.

## D15: Players must be able to build on the phone, with no PC (2026-12-08, user requirement)

The user: requiring a PC to *build* is a deal breaker for a public release. How players obtain their game files
is out of scope; turning their files into a native, runnable Android game must happen on the phone.

**Architecture this forces (supersedes D2's "builder on the PC" for players; D2b becomes the main route):**
- **One shareable APK** with only OriPort's own work: the Unity 2022 engine runtime, OriPort code (launcher,
  touch, compat layer), the on-device converter, and empty template bundles built by us. No game code or data.
- **On-device converter** (runs once, with a progress screen, PortMaster-style):
  1. *Game code:* the player's `Assembly-CSharp.dll` is patched on the phone (our patch rules re-expressed as IL
     edits with Mono.Cecil instead of source edits) and loaded with **HybridCLR** (IL2CPP + interpreter).
  2. *Assets:* the Unity 5.3 files are read (AssetsTools.NET / AssetRipper's GPL core) and written as Unity
     2022.3.62f3 runtime bundles, filled into our template bundles. The fixers that already exist (audio channel
     byte, bool lists, duplicate IDs, legacy particles) become steps of this conversion.
  3. *Textures:* DXT -> ASTC on the phone (Arm astc-encoder, NEON).
  4. *Shaders:* the D14 lifter gets a **GLSL ES 3 backend** and runs on the phone. Unity's GLES programs are GLSL
     source compiled by the driver, so no Unity shader compiler is needed. GLES3 first; Vulkan later (SPIR-V via
     glslang on the device) or never.
  5. *Videos:* remux/transcode on the device (MediaCodec).
- **The PC pipeline stays as the development oracle:** the Unity-editor build is the reference the on-phone
  output is compared against, and it keeps working for development and testing.

**Deciding spike (first):** write one converted Texture2D and one Mesh from the 5.3 files into a Unity 2022.3
bundle in pure C# and load it in our build; then a scene with a GameObject + game MonoBehaviour via HybridCLR.
**Risks:** the 2022 runtime serialized layout for every used type (Mesh, Material, AnimationClip, scenes...);
HybridCLR with scene-attached MonoBehaviours from bundles; conversion time and storage on low-end phones.

**Spike result (same day): passed for Texture2D and Mesh.** Written in plain C# (AssetsTools.NET) from the 5.3 files
into a 2022.3.62f3 template bundle; Unity 2022 loads both with correct data. Details: `converter/README.md`.

## D16: Touch buttons per ability, drawn by us, shown when they mean something (2026-12-10)

One button per Ori ability with white outlines (mockups approved by the user), instead of Xbox letters. They appear as
Ori learns the abilities; Bash and Light Burst aim by dragging; menus and the map take taps, swipes and pinches. The
icons are made from the player's own files and never published. Rejected: the kit's gamepad layout (its letters mean
nothing to a touch player).

## D17: Our code that needs the game's types is its own runtime DLL (2026-12-10)

`OriPort.Glue.dll` (`unity/Assets/OriPort/GameGlue`) is compiled against the player's DLLs and loaded by HybridCLR after them.
It holds only our code, reads the game's state for the touch controls and adds the prompt icons. Rejected: reflection
(slow each frame) and more IL edits (unreadable). Open for D15: it is built on the PC today; it may ship prebuilt
because it contains no game code.

## D18: The game's Resolution option sets the render scale on a phone (2026-12-10)

It lists 100 to 50% of the screen's own size and shares `graphics.ini` with the launcher. Full Screen does nothing there.

## D19: On a phone, the app's lifecycle belongs to Android (2026-12-10)

The game's own switching of `Application.runInBackground` is ignored (it froze the engine, see `knowledge/on-the-phone.md`).

## D20: The converter on the phone is a native program, built with .NET NativeAOT (2026-12-10)

`converter/Phone` compiles the `Spike/` sources for `linux-bionic-arm64` with the NDK that comes with Unity. It runs as its own
process, so its memory is returned when it ends. Rejected: inside Unity (IL2CPP/HybridCLR: older C#, shares the game's
memory). Microsoft calls Android support for NativeAOT experimental; it worked at the first build. Before release: check the
advisory NuGet reports for the compiler package 8.0.31 (GHSA-p3jp-9v83-76w9), and how the app starts the program
(an APK may only run programs from its native library folder).

## D21: Two install modes: keep the original files, or delete as you go (2026-12-10)

The user's idea. `install --delete` removes each big original (`.resS`, `.resource`, level) once its converted copy is
compressed, checked and written to storage; the small `.assets` files stay to the end, since everything refers to them.
Deleting is optional and off by default, because a failed install then means copying the game again (being stopped is not a
failure: it resumes). Every needed file must be present before the first one goes, and a file that reads another's data stops it.

## D22: Controllers are read from Android itself, not through Unity's Input System (2026-12-10)

Android already names every maker's buttons alike. OriGameActivity gives controller events to Gamepad.java first and keeps them from
Unity, which would also take the d-pad for arrow keys and show keyboard prompts. No package to add, and rumble works
through Android. The virtual pad at XboxControllerInput (D11) is unchanged.

## D23: The setup needs no file permission: files come through the folder picker, one at a time (2026-12-10)

The picker gives access to the chosen folder without any permission, but not by path, and the converter needs paths.
So the app copies the small files first and each big one when the converter asks (`--files`: "need x" / "ok x"), and the
copy goes right after use: 127 MB of extra storage instead of 11 GB. The first version used "All files access"; the user
pointed out that their other ports don't need it, and it is a frightening thing to ask of a tester. Unity's INTERNET
permission is removed too.

## D24: App ID `com.oriport.ori`, own signing key (2026-12-10)

Chosen before the first testers, because changing either means reinstalling. The key is private, in `<private workspace>/keys`
(never in the repo); **losing it means nobody can update.** The icon is drawn by `unity/Assets/OriPort/Android/icon/make_icon.py`:
the user chose the soul flame; the game's own picture can't be published.

## D25: Every update given out is numbered (2026-12-10)

The user's rule, so a tester's report says which build it is about. `release/release.sh <version>` refuses a number that is not new or not
described in `release/CHANGES.md`, and raises Android's version code; the commit is tagged `v<version>`. 0.1.x: fixes; 0.x.0: bigger
additions. A build made without it calls itself "development".
