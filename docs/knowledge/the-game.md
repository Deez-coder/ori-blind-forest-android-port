# The game and its code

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

## What blocks a modern Unity / Android build (counts are files that use it)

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

## Exported asset counts (AssetRipper 2.0.0, 2026-12-07)

Material 191,037 · Shader 3,811 · Texture2D 10,304 · Mesh 13,191 · AudioClip 2,161 · GameObject (prefabs) 2,001 ·
MonoBehaviour assets 5,578 · RenderTexture 148 · scenes 602 files · Scripts 2,047.

## Scene streaming and unloading

- `DestroyManager` frees an unloaded scene's textures/meshes (`SceneRoot.SceneResources`) with `Object.Destroy`,
  a few per frame. Allowed in a player build (in-memory copies; this keeps memory down, important on phones). In the
  editor those are project assets: Unity refuses ("Destroying assets is not permitted"), about 1,500 messages per
  scene change. Editor-only; the smoke test lists them apart.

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

## Pitfalls

### A push block falls through the ground when grabbed (2026-12-11, cause unknown, one-off)

**Gone with a new save**, before the tester had the workaround: probably a bad value in that save. The workaround is off (`OriPortBlocks.Move`), logging stays.

S24 Ultra, 0.1.3, sunkenGladesSpiritCavernsPushBlockIntroduction. The log has no record of the fall; on the next load, "Infinity or NaN ... pushBlockLight" (the save may
hold it). Checked and the same as the original: the block's mesh, rigidbody and materials, layer names and collision matrix, script execution order, Sein's body. No old
baked collision data in the meshes. The game's own push and pull, simulated in Unity on the PC, don't fall. Not checked: the game's code under HybridCLR on the phone.
Worked around in 0.1.4, which logs "block held" and "block let go".

**Again on 0.1.7 (tester A, 2026-12-11): a rock that would not move and shook. Always the one below the spinning maces** (sunkenGladesSpiritCavernsPushBlockIntroduction), says the
tester; a second player's same rock moved fine. Not proven yet:

- The rock's own position was fine this time (it was NaN on 0.1.3). `enemies/jumperEnemy`, in the cave next to it, was NaN from about a second after loading, x and y only (its rigidbody locks z).
- The log has no grab in that area. The game grabs with a raycast from Ori. Likely `?`: one NaN body upsets raycasts and contacts near it, so the rock can't be grabbed and shakes.
- Where the NaN comes from: unknown. **A phone build accepts NaN positions and speeds from code** (the "assign attempt" check is only in the editor: the text isn't in Android's
  libunity.so), so it can be the game's movement code, the physics or the save.
- Ruled out: the maces touching the rock (layers 16 and 0 don't collide), area bounds (the rock's way is inside), zero-scale ground (2022.3 inverts it safely), the enemy's
  height-0 capsule against the rock (600 runs in Unity on the PC; the phone's ARM physics not tried), rigidbody data (same as the original).
- **The rope (0.1.9 log):** all 11 links of `sunkenGladesSpiritCavernB/pickups/lianaRed` and its bulb are NaN at the first look after loading. `PhysicalSystemManager` saves the
  positions and speeds of ropes, so a broken one is broken on every load; a new save is clean. Ori stood 2 units from the rock and the grab found nothing (the block itself was fine).
- How it may spread `?`: shots carry a force from Sein to what they hit (vine, enemy, block); the enemy has a collider and the vine has none, so the enemy is what upsets raycasts.
- What breaks it first: unknown. Not hits on the bulb: in Unity on the PC the same chain takes 30 times the game's force (`ApplyForceOnDamage` 3500) without NaN.
- 0.1.10 resets ropes to their start (stored positions checked, valid), puts Sein and parts of enemies back too. **The rock works again with it** (reported 2026-12-11). What breaks
  the rope first is still open; a "rope reset" line with a "s ago" part in a log would show the moment.

### Background loading priority (2026-12-12)

`LoadingBootstrap.Start` sets `Application.backgroundLoadingPriority = High` for the boot; `UberShaderPrewarmer.Awake` (in `shaderPrewarm`) sets `BelowNormal`
for the rest of the game; `LevelLoadingPriority` is only a debug menu toggle. Skipping the prewarm scene leaves High (up to 50 ms a frame for async scene
integration): the port sets BelowNormal itself when `introLogos` is asked for.

### Portals and their anticipation effects (2026-12-14)

`Portal` (Ginso Tree) spawns pooled `teleportAnticipationEffectIn`/`Out` at itself and at `Other` when Ori is within `AnticipationRadius` (8) and a
ray test passes, and fades them (`ContinueForward`/`ContinueBackwards` on their `TransparencyAnimator`) as he enters and leaves; it only destroys them
in `OnDestroy`. The effects carry `DestroyOnRestoreCheckpoint` (back to the pool on any checkpoint restore) while the portal keeps its references.
Scenes kept in memory are switched off, not destroyed (`ScenesManager.UnloadScene` with keepInMemory). The port's `OriPortPortals` cleans up after both.
