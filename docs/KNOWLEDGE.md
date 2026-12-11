# Knowledge: Ori and the Blind Forest: Definitive Edition (Steam, Windows)

Confirmed facts about this target. Every fact names the build it applies to and how it was confirmed.
Unconfirmed items carry `?`. General Unity/Android facts live in the shared knowledge base
(`<shared knowledge base>`), linked at the bottom.

## Build pinned

| File | SHA-256 |
| --- | --- |
| `oriDE.exe` | `37b444a1406f9ae8ced538959c62ef5c624148a3c1f8403a392c2971fdf87972` |
| `oriDE_Data/Managed/Assembly-CSharp.dll` | `18e70a4c96f093b6dc0ece83ad2842fd45a130196f17a13008d202e7b69c1d88` |
| `oriDE_Data/Managed/Assembly-CSharp-firstpass.dll` | `e817ad34c43b16695d7877c78cd01c54ebab1735b632ba5b886648ef1df06db5` |
| `oriDE_Data/Managed/UnityEngine.dll` | `f98945f391961d1d86d7e891834137e584db7678270f68365195a9d48aec4b47` |
| `oriDE_Data/globalgamemanagers` | `2820d447129b0a18b90d50aca6a2186dc42439c41a465db0a2d13605bdf6925a` |

`svnRevision.txt` = 45939, `playerData.txt` "Build Number = 5963". Everything below refers to this build
unless stated otherwise.

## Engine and runtime (confirmed 2026-12-07, file listing + exe version info)

- Unity **5.3.2** (`oriDE.exe` FileVersion 5.3.2.9582331), **Mono** scripting backend (`Managed/` + `Mono/`, no
  `GameAssembly.dll`).
- Built for D3D11 (`PlayerSettings.useDirect3D11= True` in `playerData.txt`). vSync 1, fixedDeltaTime and
  maximumDeltaTime both 1/60 s, so the game is built around a fixed 60 Hz step.
- Data: `oriDE_Data/` is about 11 GB: 303 `level*` scene files, `sharedassets*`, `resources.assets` (+ 286 MB
  `.resS`), `resources.resource` (40 MB, likely audio `?`).
- Cutscenes and trailers: `StreamingAssets/*.avi`, played through AVPro Windows Media (native, Windows only).
- Native plugins: `AVProWindowsMedia.dll`, `XInputInterface.dll`. Steam: `steam_api.dll`, `SteamworksNative.dll`,
  `SteamworksManaged.dll`.
- Other managed libraries: `J2i.Net.XInputWrapper`, `LibTessDotNet`, `LostPolygon.SpriteSharp.Clipper`,
  `UnityEngine.UI`, `UnityEngine.Networking`.

## Game code (confirmed by decompiling with ilspycmd 9.1.0.7988)

- `Assembly-CSharp.dll` → 2,047 `.cs` files, about 145k lines. `Assembly-CSharp-firstpass.dll` → 21 files.
- No `System.Threading` threads or thread pool use (grep for `new Thread(` and `ThreadPool`: 0 files). The game
  logic is single threaded.
- No `BinaryFormatter`, no legacy Unity networking.

### What blocks a modern Unity / Android build (counts are files that use it)

| Feature | Files | Why it matters |
| --- | --- | --- |
| Legacy particles (`ParticleEmitter`, `ParticleAnimator`) | 20 | Removed from Unity in 2018.3. Used by gameplay effects (`PlayerParticlesController`, `UberWaterSplash`, `OneShotEmitter`, ...). |
| `GUIText` / `GUITexture` | 18 | Removed in 2019.3. Mostly debug displays (`FPSCounter`, `DebugMenuB`), but also `Fader`, `MessageBoxMessageScreen`, `ResampleCameraDrawing`. |
| `MovieTexture` | 8 | Removed in 2018.2. |
| AVPro (`DllImport("AVProWindowsMedia")`) | 12 (52 imports) | Windows-only native video. |
| `user32.dll` / `Kernel32.dll` imports | 3 | Windows window/console calls. |
| Steamworks | 11 | Achievements, leaderboards, Steam overlay. |
| XInput | 2 | Controller input. |
| `Application.LoadLevel*` | 11 (+5 async) | Deprecated, still exists as `SceneManager` wrappers in 2022 `?`. |
| `WWW` | 3 | Deprecated, removed in 2023 `?`. |

### Shaders

- The game uses a generated **uber shader** system. `Shader.Find` names include 15 `Hidden/UberShader/<32-hex>`
  shaders (several with an `_FB` fallback twin), plus `Hidden/SeinWaterBlur`, `Hidden/SeinWaterUpdate`,
  `Hidden/DOFBlur`, `Hidden/SeparableBlur` and built-in particle/GUI shaders. Supporting classes:
  `UberShaderPrewarmer`, `ShaderWarmMeUp`, `UberAtlas*`, `UberGaussianBlur`, `UberDofTextureGenerator`,
  `UberGhostTrail`.
- The build only has D3D shader bytecode (built for D3D11), so every one of these shaders has to be rewritten
  for GLES 3 / Vulkan.
- **AssetRipper 2.0.0 export (2026-12-07): 3,811 shaders.** 3,761 are `Hidden/UberShader/<32-hex>` (some with an
  `_FB` twin); about 50 have names (Sein water top/edge/cross/lava, Sein post-processing, bloom bright pass, blurs,
  upsample, lens flare, additive/alpha blend families, particles, AVPro colour conversion, an Xbox One video shader).
- AssetRipper writes each shader as a **placeholder** (a default surface shader); the original code is gone, but the
  `Properties` block is intact.
- **The uber variants are combinations of about 40 feature modules**, which can be read from their properties
  (3,761 variants, 1,549 distinct property sets, 198 distinct property names). Main texture + atlas + screen mask (in
  nearly all), up to three multiply layers and two additive layers (each with a mask, some with distortion or
  parallax), mask and dissolve mask, distortion (+ extra), turbulence (rotation, scale, translation, distortion,
  transparency), interaction (rotation, punch, light), animation curves (rotation, translate X/Y, scale,
  transparency), waterline (above and below), spirit light mask, character light, outline, cluster bone animation,
  environment tint, hurt colour, hue shift, fade, text.
- Consequence: the mobile port needs **one** hand-written uber shader with feature keywords, and a builder step
  that maps each variant's property set to its keywords. Not 3,761 shaders. The exact maths comes from the
  original DXBC (to be extracted) and from the C# that sets these properties.
- Raw data: `<private workspace>\notes\uber_propsets.txt` (one line per variant, sorted property names).

### Exported asset counts (AssetRipper 2.0.0, 2026-12-07)

Material 191,037 · Shader 3,811 · Texture2D 10,304 · Mesh 13,191 · AudioClip 2,161 · GameObject (prefabs) 2,001 ·
MonoBehaviour assets 5,578 · RenderTexture 148 · scenes 602 files · Scripts 2,047.

### Saves

- `SaveGameController.GetSaveFilePath(slot, backup)` → `OutputFolder.PlayerDataFolderPath` +
  `saveFile{slot}.sav` or `saveFile{slot}_bkup{backup}.sav`.
- `OutputFolder.PlayerDataFolderPath` = `%LOCALAPPDATA%\Ori and the Blind Forest DE` (built by hand from an
  AppData folder plus `AppData\Local`; the trial uses `Ori and the Blind Forest DE Trial`).
- Android: redirect to `Application.persistentDataPath`. The format is unchanged, so PC saves should load `?`
  (to test).

### Platform checks

- Only two `RuntimePlatform` uses: `WindowsPlayer` and `XBOX360`. The code has almost no platform branching to
  untangle.

## Shared knowledge-base topics used

- `unity/old-unity-to-modern-android.md` (also links `godot/phone-performance.md` for engine-independent phone measuring)
- `tools/ilspycmd.md`
- `tools/assetripper-headless.md`

## Legacy components in scenes and prefabs (counted 2026-12-07, AssetRipper export)

Component documents across the 301 scenes and 2,001 prefabs, by type. These are the ones Unity 2022 no longer has:

| Class ID | Type | Count | Handled by |
| --- | --- | --- | --- |
| 15 | EllipsoidParticleEmitter | 2,573 | `Compat/LegacyParticles/EllipsoidParticleEmitter.cs` |
| 12 | ParticleAnimator | 2,573 | `Compat/LegacyParticles/ParticleAnimator.cs` |
| 26 | ParticleRenderer | 2,573 | `Compat/LegacyParticles/ParticleRenderer.cs` |
| 76 | WorldParticleCollider | 227 | `Compat/LegacyParticles/WorldParticleCollider.cs` |
| 132 | GUIText | 11 | `Compat/LegacyGUI/GUIText.cs` |
| 131 | GUITexture | 6 | `Compat/LegacyGUI/GUITexture.cs` (screen faders) |

No MeshParticleEmitter (87) and no MovieTexture assets. Everything else used (MeshRenderer 173k, ParticleSystem 5k,
joints, colliders, LineRenderer, TrailRenderer, Animation, TextMesh) still exists in 2022.

- The YAML uses the Unity 5 layout: `m_Component` entries are keyed by class ID (`- 15: {fileID: N}`). Scenes are
  flattened: no prefab instances or overrides, so renaming fields can't break an override.
- `builder convert-legacy-particles` rewrites all of them into MonoBehaviours, keeping their fileIDs (dry run over
  the full export: 365 files changed).
- Legacy sizes are world units unaffected by the emitter's scale (stand-in uses `Shape` scaling for world space);
  `sizeGrow` adds sizeGrow x start size per second (linear, community measurement, ? exact rule).
- Legacy behaviour that the stand-ins only approximate is marked `?` in the code (damping, size growth, one-shot
  repeat, tangent velocity, UV animation with cycles 0, collision energy loss, GUI colour doubling). To be compared
  with the PC build.

### API use of removed types in code (decompiled, grep)

- ParticleEmitter: `emit`, `minEmission`/`maxEmission` (most), `minEnergy`, `particleCount`, `Emit()`,
  `ClearParticles()`, `particles` (get/set, in `PrewarmParticles`, using `Particle` position/velocity/energy/
  startEnergy/size/rotation/angularVelocity/color).
- GUIText: `text` only. GUITexture: `color`, `texture`, `material`. MovieTexture: `Play`, `Stop`, `Pause`,
  `isPlaying`, `loop`, `audioClip` (AVPro-based classes; still to do).

## Compiling the game code on Unity 2022.3.62f3 (confirmed 2026-12-07)

Code-only project (`<private workspace>\work\codeonly`): AssetRipper's `Scripts/Assembly-CSharp` (2,047 files) +
`Plugins/Assembly-CSharp-firstpass` + the managed plugins J2i.Net.XInputWrapper, LibTessDotNet,
LostPolygon.SpriteSharp.Clipper, SteamworksManaged + `OriPort/Compat` (junction to this repo). AssetRipper's own
`System.*`/`Mono.Posix` DLLs are left out (the editor supplies them).

**Result: `Assembly-CSharp.dll` and `Assembly-CSharp-firstpass.dll` compile with 0 errors** after:
- Compat stand-ins: legacy particles (5 types), GUIText (+ fontStyle/alignment/lineSpacing/richText), GUITexture,
  GUILayer (no-op), MovieTexture (compile-only).
- 10 builder `patch-scripts` rules: `[SerializePrivateVariables]` → `[SerializeField]` (InstantiateAnimator);
  `using UnityEngine.Profiling;` in 5 files; `Application.CaptureScreenshot` → `ScreenCapture.CaptureScreenshot`
  in 3 files; `Application.isWebPlayer` → `false`.
- Error counts by pass: 3 → 25 → 0 (C# stops at type-resolution errors, so the second pass showed more).
- 189 CS0618 (obsolete API) warnings remain: deprecated but still present in 2022 (e.g. `Application.LoadLevel*`).

Compiles ≠ runs: AVPro (`DllImport("AVProWindowsMedia")`), user32/Kernel32 imports, XInput and Steamworks still
compile but will fail at runtime outside Windows. Each needs a runtime replacement (next work).

Global-namespace stand-ins win over Unity 2022's own `[Obsolete(error)]` stubs (`UnityEngine.ParticleEmitter`,
`GUIText`, `MovieTexture` still exist as stubs) because the game code is in the global namespace, so C# finds
the global type before the `using UnityEngine;` one.

## Platform services (confirmed by reading the decompiled code, 2026-12-07)

### Steam
- All Steam use goes through `Steamworks.SteamInterface` (SteamworksManaged.dll wrapper). Init (`Steamworks`
  component) catches `DllNotFoundException` / `SteamInitializeFailedException` / ... and goes offline:
  `SteamInterface = null`, `EnableAchievements = EnableLeaderboards = false`, component destroyed so
  `Steamworks.Ready` (= `Instance != null`) is false.
- Achievements, leaderboards, telemetry and the debug menu check `EnableAchievements` / `EnableLeaderboards` /
  `Ready`. One call does not: the end-of-game `StoreStats()` in `AchievementsLogic` → builder rule adds a null guard.
- `Apps.IsSubscribedApp` result is never used (empty branch). `Steam.RestartAppIfNecessary` is only reached when
  Steam initialised. **The port needs no Steam stand-in**: with no native Steam library the game's own offline
  path runs. Nothing is faked or bypassed.

### Video
- `IVideoPlayer` (OnPlaybackFinished, Filename setter, IsPlaying, IsPaused, Play, Pause (toggle), Stop) with
  implementations WindowsVideoPlayer (AVPro), XboxOneVideoPlayer, UWPVideoPlayer.
- `MultiplatformVideoPlayer.Perform()` takes `WindowsVideoPlayer` from its `windowsVideoPlayer` GameObject;
  builder rule swaps in `OriPortVideoPlayer.For(...)` (UnityEngine.Video, plays `<StreamingAssets>/<name>.mp4`).
- The 10 `StreamingAssets/*.avi` (about 1.5 GB) are extras-menu videos (trailers, concept art, making-of, music),
  not gameplay cutscenes. Filenames are passed without extension (Windows appends `.avi`).

### Saves
- Builder rule: `OutputFolder.PlayerDataFolderPath` returns `OriPortPaths.Saves`
  (`Application.persistentDataPath/saves`).

### Video files (ffprobe, 2026-12-07)
All 10 `StreamingAssets/*.avi`: H.264 **High** 1280x720 30 fps + PCM s16le stereo (1411 kbps). `builder
convert-videos` copies the video stream into MP4 and encodes AAC-LC 160k with `+faststart`: 1.46 GB → 0.99 GB in
about 55 s; durations identical (e.g. Story 692.0 s), `moov` atom at the front. Output staged in
`<private workspace>\extracted\datapack\StreamingAssets` (private: game content).

### Input (confirmed by reading the decompiled code, 2026-12-07)
- `PlayerInput` builds the game's actions (Jump, SpiritFlame, SoulFlame, Bash, ChargeJump, Glide/Grab, menus...)
  from compound inputs. All gamepad bindings go through `SmartInput.XboxControllerInput.GetAxis(Axis)` /
  `GetButton(Button, int userIndex)`. Button: A 0, X 1, Y 2, B 3, LT 4, RT 5, LB 6, RB 7, LS 8, RS 9, Select 10,
  Start 11 (+ Button10/11 = 12/13). Axis: LeftStickX/Y 0/1, RightStickX/Y 2/3, DpadX/Y 4/5.
- Default pad mapping (`AddControllerControls`): A Jump, X Spirit Flame, B Soul Flame (Charge Flame? `?`), Y Bash,
  LT Charge Jump / zoom out, RT Glide + Grab / zoom in, LB/RB shoulders, Select/Start, sticks. Menus: d-pad or
  left stick past 0.5, A confirm, B cancel, LT/RT page.
- Hardware reads: `MoonInput` (Unity Input with Windows joystick axis numbers) and the J2i XInput wrapper
  (`XboxController.StartPolling/StopPolling/RetrieveController/Vibrate` → native XInputInterface), used only in
  `XboxControllerInput` and `Core/Devices/XboxControllerManager`.
- Builder rules (5): `OriPortVirtualPad` answers first in GetAxis/GetButton (Exclusive on Android); XInput
  polling/vibration skipped on Android, rumble → the gamepad. (Until D22: Input System. It needed `com.unity.inputsystem` 1.7.0 and
  `activeInputHandler: 2` (Both) — compiles with 0 errors (code-only project).

### Frame timing consequence (from playerData.txt; confirmed in the editor)
`Time.fixedDeltaTime = Time.maximumDeltaTime = 1/60 s`. Unity never advances game time by more than
maximumDeltaTime per frame, so below 60 fps **the game runs slower than real time** instead of skipping steps. On
phones the frame rate must hold 60; graphics options trade quality/resolution, and a 30 fps cap would mean
half-speed play. Confirmed in the editor (2026-12-07): see "Time-step slowdown" below.

### Controller support (checked 2026-12-07)
- `PlayerInput.RefreshControlScheme` always adds controller + Xbox One + keyboard bindings; nothing is gated on
  "controller connected". Button prompts (`ButtonIconUtility`), rumble (`ControllerShakeLogic`) and a charge-jump
  rule follow `PlayerInput.WasKeyboardUsedLast`, which is false after any controller-path input (our virtual pad
  feeds ControllerButtonInput / ControllerAxisInput), so controller prompts show for gamepad *and* touch input.
- `XboxLiveController.OnControllerStateChange` (Xbox Live event, no other callers) shows the pause screen
  (`Game.UI.Menu.ShowResumeScreen`) when the controller disconnects. It never fires on Android, so there is no false
  "reconnect" screen; Gamepad.java and the glue recreate the behaviour (tested 2026-12-10).
- Android gamepad rumble depends on the controller and Android version `?`.

## Boot sequence and first play-mode runs (2026-12-07, Unity 2022.3.62f3, converted export)

- Boot order: `loadBootstrap` → `LoadingBootstrap.Start` waits 4 fixed updates → `UberShaderPrewarmer.Load()`
  loads `shaderPrewarm` additively → the prewarmer draws every listed shader into a 16x16 target, about 4 ms per
  frame → when `IsComplete`, loads `introLogos` additively (waiting with `WaitForEndOfFrame`) and fades in.
  Confirmed by reading `LoadingBootstrap`/`UberShaderPrewarmer` and by the smoke test's timeline.
- Converted project in play mode (smoke test `OriPortSmokeTest`, batch mode): **0 errors or exceptions** through
  boot and the full shader warm-up. The warm-up takes about 70 s in the editor with the placeholder shaders.
- **Time-step slowdown confirmed:** at about 22 fps (frames 203→912 in 30 s) game time advanced 3.3→15.2 s
  in 30 s of real time, i.e. about 0.4x speed; at 60 fps it matched real time (10.0 s per 10 s). Matches
  `maximumDeltaTime = 1/60` (D-section "Timing"): every frame under 60 fps slows the game down.
- In `-batchmode`, `WaitForEndOfFrame` never resumes (no Game view renders), so the boot stops after the warm-up.
  Play-mode tests must run in a windowed editor.

## Export defects found in play mode (2026-12-08)

- **All 3,816 exported shaders are placeholders** (3,761 `Hidden/UberShader/*`, 20 image effects, 34 particle/FX
  and Unity built-in names like `Particles/Additive`, plus `Hidden/Uber Sein Post Processing`). The placeholder
  body is a lit Lambert surface shader; Ori's scenes have no lights and every frame passes through the post shader,
  so the picture is black. Builder `replace-shaders` writes stand-ins (confirmed count by its dry run).
- Uber shader inputs (from `AtlasSpriteTextureBinder`, `UberShaderTextureBase`): `_MainTex_US_ATLAS` = sprite rect
  in the atlas (x, y, w, h, normalised); `_MainTex_US_ATLAS_ST` = trimmed area within the sprite quad (x0, y0, w, h);
  `_MainTex_US_ST` = (scroll x, scroll y, rotation rad, rotation speed rad/s); `_UberShaderBlendModeDst` /
  `_UberShaderColorMask` = blend destination factor and colour mask.
- Post-processing (`UberPostProcess.DoPost`): pass 1 = bloom bright pass at 1/4 size, pass 0 = composite into
  PostTarget (`_ColorBuffer` = blurred bloom), sub-cameras and the UI camera render onto PostTarget, pass 3 = to the
  screen. `_ContrastBright`/`_ContrastBrightUI` = (contrast, brightness) applied as `c * x + y`. The original shader
  declared `_Intensity` as a Vector and `_ContrastBrightUI` as a texture while the code sets a float and a vector:
  2022.3 logs "already exists in the property sheet with a different type".
- **Duplicate file IDs** in 4 UI prefabs (`optionsScreen`, `inventoryScreen`, `skillTreeUI`, `areaMapUI`; 29 IDs):
  two different objects share one local ID, Unity refuses to load the file, and `MenuScreenManager.OptionsPrefab`
  shows as a MissingReferenceException. Builder `fix-duplicate-ids` (dry run: 29 renumbered, 0 guessed).

## Original shaders (2026-12-08, from the Yaml export of sharedassets32.assets, 967 shaders)

- Every D3D11 program is vs_4_0 / ps_4_0. Instruction set: mad/mul/add/mov dominate; also sincos, sample,
  sample_l, div, dp2/3/4, sqrt, max/min, exp/log, rsq, round_ni, movc, lt/ge/eq/ne, and, frc, deriv_rtx/rty,
  discard_nz, if/else/loop (rare). Integer `iadd`/`itof` only in the SeinWater shaders; `sample_c_lz` only in
  `Standard`.
- **936 of 963 lifted shaders write their own clip-space depth** (e.g. `z = depth * 0.000833`, D3D convention
  0 = near) instead of using the projection's depth row. Unity 2022 uses reversed Z on D3D11/Vulkan/Metal, so
  without a conversion every such object fails the depth test and the world doesn't draw (confirmed: title screen
  was empty haze before, correct after `o.z = o.w - o.z`; GL needs `2z - w`). Nine of them also use the projection's z row, for fog:
  SeinWater/Top, SeinWater/Lava, FX/Water and six FX shaders (2026-12-11).
- **Water:** `UberWaterReflection` draws layers 22 and 28 mirrored into `_ReflectionTex`; `SeinWater/Top` has no other colour source, so without it there is no water.
- **5.3 trails and lines:** `m_StartWidth`, `m_EndWidth`, `m_Colors` (five colours); lines `m_Parameters` (two). 2022: a width curve and a gradient.
- **Enemies shooting from walls:** `pinkPlantSpawnerProjectile/trail` (sharedassets34), pink to gold, 1.0 to 0.3 wide.
- Ori's colours are stored at half strength (the uber pixel shader does `rgb * tint * 2`, `alpha * 2`).
- Atlas sprites stored rotated: `_DepthFlipScreen.y = 1` swaps U and V; sprite UVs are clamped, not wrapped.
- Keyword variants: the post shader (`DESAT/NO_DESAT`, `MOTION_BLUR/NO_MOTION_BLUR`, `TWIRL/NO_TWIRL`) and a few
  FX/particle/video shaders; keywords are in each program entry's header, not in the ShaderLab text.

## Audio checks (2026-12-08, converted project in the editor)

- Mixer `Resources/MasterMixer.mixer`: 21 group-volume parameters, exposed under AssetRipper-invented names
  (`TMUPJJH`, ...) that have the **same CRC32 as the real names** (`music`, `underwater`, ...), so the game's
  `mixer.SetFloat("music", ...)` still works (confirmed with GetFloat during play).
- Every group sends to `underwater` (Lowpass Simple) at 0 dB and to `reverb` (SFX Reverb) at about -40 dB; the game
  keeps the `underwater` group at -70 dB (`MixerGroupSettings.Underwater = 0`, range 70 dB) except when the
  `underwaterSnapshot` (Underwater 1.05) is active. Measured during the prologue: underwater -70 dB, reverb -70 dB.
- 2,161 clips exported as Ogg Vorbis (686 mono, 1,475 stereo); all decode, 23 with a harmless "Overread 8 bits"
  at the end. Doppler Factor 0, default speaker mode 5.1, 48 kHz. No reverb zones or audio filter components.
- **Solved: the "robotic, underwater" sound** layered over the title screen was `mainMenuAmbience`, a 4-channel
  (quad) clip. AssetRipper writes the right audio packets but puts **1 channel** in the Ogg Vorbis identification
  header, so Unity decodes 4-channel data as mono. 227 clips are affected (all the quad ones). Found with the smoke
  test's per-clip mute cycle (`-oriAudioSolo`) and confirmed with an A/B run (`-oriAudioAB mainMenuAmbience`); fixed
  by the builder step `fix-audio-channels`, which takes the channel count from the clip's `.audioclip` Yaml
  (`m_Channels`), patches the header byte (`"vorbis"` + 11) and recomputes the first Ogg page's CRC. Checked:
  40 sampled clips decode cleanly as 4 channels; the user confirmed the sound is gone (2026-12-08).
- 52 clips have no `.audioclip` Yaml yet (their data files weren't in the Yaml export); a full-game Yaml export
  will cover them.

## Title-screen storm and TransparencyAnimator

- The prologue storm (`*onNewGameCinematic/stormFX/introRainParticles`, legacy particle system) sits in the title
  scene from the start. Its `TransparencyAnimator` keeps it invisible until the cinematic: in Awake it collects the
  child renderers whose material has `_Color` and fades their alpha, turning a renderer off at alpha <= 0.01.
- Our legacy-particle stand-ins must therefore create their renderer and material **before** the game's Awake
  calls (`[DefaultExecutionOrder(-10000)]`, setup in Awake, not Start). Otherwise the animator caches nothing and the
  rain shows over the menu. Fixed and confirmed by the user and by screenshots (smoke-14).

## Environment lighting (EnvironmentLight / EnvironmentShadingModifier)

- Scene lights are bound per material: `_LightMain0/1` and `_LightBounce0/1` (textures), `..._US_ST` (rotation
  vector), `_LightMainColor0/1`, `_LightBounceColor0/1`, plus turbulence settings. None of these are declared in
  the shaders' Properties blocks; they exist only as shader globals/uniforms that the scripts set.
- `ClearBind` in the original writes the texture slots with `SetColor(..., Color.clear)`: in Unity 5.3 that did
  nothing visible; in 2022 it blocks later `SetTexture` on that material. OriPort's patch makes it a no-op (same
  on-screen result as the original).

## Scene streaming and unloading

- `DestroyManager` frees an unloaded scene's textures/meshes (`SceneRoot.SceneResources`) with `Object.Destroy`,
  a few per frame. Allowed in a player build (in-memory copies; this keeps memory down, important on phones). In the
  editor those are project assets: Unity refuses ("Destroying assets is not permitted"), about 1,500 messages per
  scene change. Editor-only; the smoke test lists them apart.

## Music compositions (SoundComposition)

- 6 compositions (ScriptableObjects in `MonoBehaviour/`): dayOneCave, dayOneOpening, dayTwoSeinAfterBerries,
  dayTwoSeinBeforeBerries, nightTime, theGift. Loops play continuously; layers play on the loops marked in
  `LoopsToPlay`. `theGift` (first playable scene) has one layer but `LoopCount: 0` and an empty list: the original
  threw ArgumentOutOfRange every loop and that layer never played. OriPort skips it quietly (same sound).

## On the phone (first runs, 2026-12-08)

- Device 1: Samsung Galaxy S24 Ultra (SM-S928B), Snapdragon 8 Gen 3, Adreno 750 (Vulkan), 11 GB RAM, Android 16,
  2340x1080, `ro.product.cpu.abilist = arm64-v8a` only (no 32-bit: confirms Unity 5.3's ARMv7-only Android output
  could never run here).
- `Application.dataPath` on Android is the APK (`/data/app/.../base.apk`): anything the game writes "next to its
  data" must be redirected (OutputFolder.BuildOutputPath was the first). Saves already go to `OriPortPaths.Saves`.
- Windows-only P/Invoke in the game: `WindowManager` (user32, every 0.2 s: now skipped off Windows),
  `HighPerformanceCounter` (kernel32, unused), AVPro and XInput (bypassed by earlier rules).
- `UberShaderPrewarmer` logs "Something went wrong with shader warming!" for shaders the build doesn't contain
  (6 in the 11-scene test build): harmless, the warm-up skips them.
- Test APK install over USB (adb, streamed): 1.83 GB in 72 s.

## Touch controls and prompts on the phone (2026-12-10)

- The touch view takes every touch, so Unity's own input sees none; the game's mouse reads go to `OriPortPointer`.
- `OriPort.Glue.dll` is our code compiled against the game's types (`unity/Assets/OriPort/GameGlue`), loaded after
  Assembly-CSharp; it reports the UI state (menu/play/map, known abilities, aiming) that decides which buttons show.
- Prompt icons: `MoonIconRenderer` draws `<icon>e</>` as an object per letter from `TextBoxIconsFontGenerator.Icons`. We add
  icons under unused letters and swap `[Jump]`-style tokens when touch is in use. A gamepad keeps the originals.
- Losing focus in play shows the game's "Game paused" screen; any touch resumes.

## The screen copy: `_AlphaGrabTex` (2026-12-10, read from the code and the lifted shaders)

- `UberAlphaBuffer` copies the camera image's alpha to a half-size texture in `UberPostProcess.DoPost`; world shaders read it
  in the **next** frame, shifted by `_CameraVelocity`.
- 54 shaders read it (50 different programs after translation), all with the same Direct3D form of `ComputeGrabScreenPos` in the vertex
  program: `uv = (0.5x + 0.5w, 0.5w - 0.5y)`. On OpenGL that is upside down; it needs `+ 0.5y`.
- Seen on the phone as the ground's outline mirrored over the sky and trees. Fixed and confirmed on
  the phone (2026-12-10).
- The post shader's own flip (`_MainTex_TexelSize.y < 0`) needs no change: on OpenGL that value is never negative.

## Sorting layers (2026-12-10)

Nearly every sprite is on one of the game's ten sorting layers, in drawing order: water, earlyZ, fillsZ, farBackground, background, center, lighting,
distortion, foreground, farForeground (globalgamemanagers, TagManager). 5.3 stores a renderer's layer ID; 2022 also the layer's place in the list
(`m_SortingLayer`, Default = 0). Uber shaders are ZTest Less and nearly all ZWrite Off; only about a dozen write depth, so the order matters.
