# Changelog

## 2027-01-01

- **Steam Cloud save sync (`steam/`).** The launcher's **Steam** tab signs in with the Steam app's QR code (no
  password; the device's own key, encrypted with the Keystore, is kept on the phone) and syncs the saves with the
  account's Steam Cloud — the same files the PC version's cloud holds (`saveFile<slot>.sav`, `_bkup` included).
  Each file is compared by SHA-1 with what both sides had at the last sync: only one side changed, the other gets
  the change; both changed, the choice in the Steam tab wins and the other version is kept on the phone as a
  backup save. Sync runs when you come back to the launcher (between play sessions) and with "Sync now".
  The game process never talks to Steam; achievements and leaderboards stay off, as before.
  The Steam code (the CM transport, the QR sign-in, the cloud session) is based on **TboiDroid Duo** by espi0207
  (GPL-3.0-only), which took it from erofey88's isaac-switch-native (GPL-3.0) — modified here (class names, log
  lines, no achievements); the save-merge logic and the JNI glue for this port are new. Built with the Android
  NDK (`steam/build.sh` → `unity/Assets/Plugins/Android/arm64-v8a/liboriportsteam.so`, not in the repository);
  without it the app works and the Steam tab says the library is missing. The manifest's `INTERNET` permission is
  no longer removed: only the sync uses the network. Not run on a phone yet.

## 2026-12-11

- **Docs split by topic:** `KNOWLEDGE.md` and `PITFALLS.md` became `knowledge/`, one file per topic with its pitfalls (older entries below still use
  the old names). The shared knowledge base's Unity and workflow guides were split the same way.

- **1.0.4 (2026-12-31, code 30): Samsung Exynos phones with Xclipse graphics were set up with DXT textures and ran out of memory.** GitHub issues 3, 6, 9 and 10 (S22 Exynos, A55, A56,
  A57): killed for low memory at 14% of the shader warm-up; the A56's log says "no DXT: textures are unpacked". Cause, found by a player: `InstallService.readsDxt` looked for
  "texture_compression_s3tc" anywhere in the extension list, and Xclipse (ANGLE) lists `GL_EXT_texture_compression_s3tc_srgb` without the plain name. Unity's library contains only the plain name.
  The player's own patched app (always `--etc2`) runs on an S22. Fixed in the new `GpuTextures`: the whole name must match; if the chip can't be asked, ETC2.
  - A game set up wrongly by an older version is recognised (`textures.txt` is written from now on; without it, the old rule is worked out again) and the launcher asks for a new setup.
    A setup stopped halfway starts over instead of mixing both formats. Phones that were right keep their game.
  - `info.txt` in the exported logs names the graphics chip, its texture formats, and the format made and needed.
  - Checked on the PC: 17 cases against the real class. Not run on an Exynos phone by us, nor on the S24 Ultra.
  - Built from the Gradle project Unity left from 1.0.3 (only Java changed): in the APK only `classes.dex` and the manifest's version differ from 1.0.3.
  - Not affected by this fault: chips that list no such name at all (most Mali); they got ETC2 already. A Galaxy S10 (Mali-G76) runs 1.0.3.
- **1.0.3 (2026-12-27, code 29, released; not run on a phone in this final form): the joystick.** A player on 1.0.2 says it "flies around". Since 0.1.6 the ring stays put while a finger is down, but it appears wherever
  each new touch lands, and a second touch on the left side took it over (both loops used the last stick finger). Changes in `TouchControlsView`: `stick_fixed` (Controls tab,
  "Fixed joystick", off by default) keeps the ring at its place in the layout and steers from its middle, for touches within 1.7 ring radii; only one finger steers at a time; the
  first finger down clears any lost ones. Checked on the PC by replaying touches against the real class (14 checks, both modes). Not tried on a phone.
  Off by default in this version, because no gain was measured: `discard_tiles` and the power saving hint (now `power_saving = on` in graphics.ini). `screen_vote` stays on.
- **1.0.3, the first part (2026-12-16): heat, and the overlay's numbers. Runs on the S24 Ultra; no gain from the heat changes shown there.** A player's log (Xiaomi 23116PN5BC, Snapdragon 8 Gen 3, **app 1.0.1**,
  100% resolution): battery 36.0 C at the start, 40.0 after 18 minutes, 40.6 after 30; Android never reported throttling; 57-59 fps, main thread 11-15 ms,
  render thread 5-10 ms. The screen stayed at 120 Hz although 60 was asked for. An older log (OnePlus CPH2767): 34.8 to 39.5 C in 25 minutes. Changes, each
  with a switch in graphics.ini for measuring:
  - `screen_vote`: `Surface.setFrameRate(60)` on the game's SurfaceView when the screen is still above 60 Hz (up to 5 times). Logcat lists the screen's modes.
  - `discard_tiles` (`OriPortTiles`): `UberPostProcess.PostTarget` (full screen, with depth) is discarded before the scene and its depth after the interface, so
    a tile-based graphics chip needn't load and store it.
  - `SpeedHint`: `setPreferPowerEfficiency` (Android 15+) while under 5% of frames are over the target; 30 s of full speed otherwise.
  - `job_workers` = N: fewer Unity helper threads, for measuring only (the profile showed 13% of the main thread in system calls). Default unchanged.
  - The speed line has the battery's power in watts (30 s average, or "charging").
  - **Overlay:** processor use was measured since the last question, but the overlay, the log and scene loading all asked, so it could cover milliseconds and
    show anything; now at least a second, as a share of all cores. Frame rate 2 fps after a settings change, 1% low over 2 s, game code time of a single frame,
    and time away counted as the slowest frame: fixed. No graphics chip time: Unity's number is wrong on Adreno with OpenGL ES.
  - **Measured on the S24 Ultra (2026-12-24, 1.0.3-heat2, on a cable, one save, 30 s still and 42 s running, `discard_tiles` and `speed_hint` two runs each, mirrored order):**
    60 fps in every run. Graphics chip 65-68% busy at 231 MHz with every setting; `discard_tiles` lowers that by about 0.4 points, `speed_hint` by nothing. App processor time
    moving: 1416 and 1448 ms/s with all off, 1449-1457 with `discard_tiles`, 1445-1451 with `speed_hint`: no difference beyond the spread. Core clocks the same. Busy share does not
    show memory traffic, and the battery's current was useless on the cable (-100 to -2500 mA), so watts are still unknown.
  - `screen_vote`: nothing to show there, the screen was at 60 Hz with it on and off. Needs a phone that stays at 120 Hz.
  - `job_workers`, one run each: moving 1498 ms/s by default, 1386 with 2, 1362 with 1; the helper threads go from about 230 to 120 and 78. Loading times not compared.
  - Overlay's processor use checked: it showed 14-17%, `/proc/<pid>/stat` gave 14.2% of 8 cores. The picture in play is right with `discard_tiles`; pause menu, map and
    screenshots in saves not looked at.
- **1.0.2 (2026-12-15, code 28): processor work for 60 fps. Measured on the S24 Ultra; players with slow phones report it "much smoother" (no logs, so no fps numbers yet).** Two players' 1.0.1 logs: Samsung SM-A346E (Dimensity 1080,
  Mali-G68; 40-50% resolution, low particles) 34-54 fps, main thread 14-27 ms, render thread 8-15 ms; Infinix X6895B (Helio G99, Mali-G57 MC2; 70%, full)
  32-66 fps, main 10-24, render 9-22. Frame time follows the main thread: the processor is the limit, so resolution alone can't reach 60. Both said it is worst
  while moving, and that the touch buttons seem to cost something. Changes:
  - **Touch controls:** the game's window was not hardware accelerated (Unity writes that into the manifest), and `TouchControlsView` covers the screen
    and repainted at every touch movement, so the processor painted 2340x1080 whenever the stick moved. Now the window flag is set in
    `OriGameActivity.onCreate`, the buttons repaint only when their look changes, and the stick is two small views that are only moved. `touch_motion = off`
    stops the stick and buttons reacting visibly.
  - **-O3:** every C++ file was built with -Os, HybridCLR's interpreter included; now `--compiler-flags=-O3` (286 files checked in the build's command lines).
  - **`SpeedHint`:** Android's PerformanceHintManager gets both game threads' working time against 85% of the frame (`speed_hint`). The app is marked as a game.
  - **Options** (`OriPortEffects`, the game's own switches): `water_reflections`, `motion_blur`; in the presets, which all stay at 60 fps. A `plants_move`
    switch was tried and removed: it saved nothing measurable.
  - **`below_60 = skip`** and **`frame_rate = 30`** (`OriPortFrameRate.Setup`): up to two steps per drawn frame (maximumDeltaTime 2.2/60). 30 is a last resort
    (owner's rule) and in no preset. Corrects the earlier claim that 30 fps must mean half speed. Read in the code: button edges are computed in FixedUpdate.
  - `OriPortPhases`: the speed line now splits a frame into steps, scripts, late, drawing. `OriPortPortals` searches every 5 s where there are no portals.
  - **White streaks: not fixed.** Tester A says the portal fix didn't help. The photo shows no portal; the cause was guessed. `OriPortOnScreen` now lists the
    particle effects on the screen in the log whenever the game is paused.
  - **Measured (S24 Ultra, Sunken Glades by the Soul Link, 30 s still then 55 s running with the stick; processor ms per second).** App, moving: about
    1840 in 1.0.1, 1515-1525 now. Painting the touch controls, moving: about 655, now 135 (UI thread 59 + RenderThread 76). Both hold 60 fps.
    UnityMain: 590 still and 505 moving before, 562-612 and 585-593 now: **no clear gain from -O3 and the speed hint, and more time while moving**. Not
    explained; the clock speed wasn't recorded, so a lower clock can't be told from more work.
  - The overlay, and Low's settings (50%, reduced particles, reflections and blur off), change no processor time there. That spot has no water.
  - `frame_rate = 30`: 30.0 fps with 2.00 steps a frame, so full game speed; 1188 moving. `below_60 = skip` was not exercised: this phone stays at 60.
  - No new setup when installed over 1.0.1. Launcher: labels of buttons in a row stay on one line on an upright phone (`KitActivity.oneLine`).
  - An earlier build of this version and test builds called 1.0.3 were never given out; the `v1.0.2` tag was moved to the final source.
- **1.0.1 (2026-12-14, code 24): performance options.** A player's 1.0.0 log (Samsung SM-A346E, Dimensity 1080, Mali-G68 MC4, 5.4 GB):
  at 100% resolution 12-29 fps, main and render thread both 30-70 ms (the graphics chip can't keep up); at 50% 41-54 fps, main thread
  12-20 ms, render thread 7-12 ms, 20-30% slow frames, worst frames 400-800 ms right after scene requests. No heat, no low memory.
  Shader warm-up took 116 s there. Added to the launcher's Graphics tab: a Performance card with presets (High 100%/full, Balanced 70%/full,
  Low 50%/reduced, Lowest 40%/low), Resolution 100-40% (`resolution_scale`; 40% is new, also in the game's own list) and Particles
  (`particles` = full/reduced/low: 100/60/35%). `OriPortParticles` thins each loaded scene's particle systems once (rate over time and
  distance, bursts), scales the game's `emissionRate` calls, and the legacy emitter stand-ins scale by `ParticleEmitter.Density`
  (OriPort.Runtime now references OriPort.Compat). Read at start; the boot line names the setting. The game's own Motion blur option is
  pointed to (it turns a full-screen shader variant off). Considered and left out: turning bloom/distortion off (quarter-size passes, little
  to gain) and a 30 fps mode (the game slows down below 60). Not run on a phone yet.
- **Released (2026-12-14):** the owner published 1.0.0 (`Ori-BF-Port-1.0.0.apk`) on the GitHub repository; docs brought up to date.
- **1.0.0, the first public release (2026-12-14, version code 23).** The owner's call: "i want the release to be 1.0.0, cuz everything
  before was a test build". The code of test build 1.0.4 plus: the app is called **Ori BF Port** (`PlayerSettings.productName`, launcher
  title; the APK file is `release/Ori-BF-Port-<version>.apk`; package `com.oriport.ori` and the code's OriPort names stay, so it installs
  over every test build), and a **Credits** tab in the launcher (port: Deez-coder; engineering: Claude by Anthropic; a general thanks to the
  testers, no names; the game's owners; open-source parts and the source link), matched by a Credits section in the README.
  `release/CHANGES.md` now lists 1.0.0 first and every earlier version under "Test builds". Only the `v1.0.0` tag is kept, here and on
  GitHub (moved to this commit); the owner publishes the GitHub release. Not run on a phone yet.
- **Public repository (2026-12-14):** source pushed to GitHub with a root README (what it is, install, requirements, layout, credits,
  legal note) and the GPL-3.0 text (`LICENSE`, gnu.org copy, SHA-256 3972dc97...). Before pushing, the history was rewritten: commits now carry
  the GitHub no-reply address, tester nicknames became tester A-D, private paths `<private workspace>` etc. Only docs text changed; code and
  scripts are byte-identical (a first attempt also rewrote `Color.argb(alpha, ...)` in code and was redone from the backup). The repository's
  two existing commits were merged in, so nothing on GitHub was force-pushed.
- **1.0.4 (2026-12-14). No new setup from 0.1.5.** Not run on a phone yet.
  - **Ginso portal specks pouring where Ori isn't (tester A, photo of white blurred streaks away from any portal):** `Portal.UpdateAnticipationEffects`
    spawns `teleportAnticipationEffectIn`/`Out` (pooled, `sharedassets198`: a never-stopping `sharedSingleSnowParticleA` emitter, 50-100/s, plus
    glow meshes) at the portal and its `Other`, and only fades them (`TransparencyAnimator`, backwards) when Ori leaves its 8-unit zone, while
    the portal runs. `DestroyOnRestoreCheckpoint` sends them back to the pool on a checkpoint restore, but the portal keeps the reference and
    `m_wasOriInsideAnticipationZone`; the pool can then give that object to another portal, and the first keeps starting/stopping it. A scene
    kept in memory is only switched off (`ScenesManager.UnloadScene`, `DisableScene`), so its portal stops updating with effects showing.
    Which path tester A hit is not known (his 1.0.0 log has nothing on it).
  - `OriPortPortals` (glue), once a second over `FindObjectsOfType<Portal>(true)`: an effect that is inactive (pooled), belongs to a switched-off
    portal, or is not where this portal put it (own centre / `Other`'s centre) is dropped from the portal (fields by reflection), pooled again if
    no awake portal shows it, and `m_wasOriInsideAnticipationZone` cleared so the portal spawns a fresh one. Logs "anticipation effect ... dropped".
- **1.0.0, early-access release (fourth build of that number, version code 21; at the user's request: "gemme the latest build,package it as 1.0.0").**
  The code of 1.0.3, plus: the death and scene-request log lines run in their own try/catch in `OriPortBadPositions.FixedUpdate`, so an error there
  can't switch off the bad-position checks (rock fix). Not run on a phone (none connected); the code differs from tester B's tested 1.0.0 only in logging.
  - User, 2026-12-12: the stretched picture (0.1.11) is confirmed fixed; tester C runs it well; the remaining death hitch (one ~50 ms frame, overlay
    shows 58 fps) is accepted for now. tester B's drops shrank between 1.0.0 and 1.0.2 runs although 1.0.1/1.0.2 changed only logging: most likely
    the shaders inside scene bundles (not covered by the warm-up) compiled on his first visit and were kept in UnityShaderCache `?`.
- **1.0.3. No new setup from 0.1.5.** Logging only, never given out.
  - **tester B's log of the third 1.0.0 (3 deaths on spikes, "didn't work"):** BelowNormal was in effect. Each death: "asking for
    upperGladesSpiderIntroduction" 1.5-2 s before (falling in), one 50 ms frame at "checkpoint restored", and 83 ms frames in the speed lines near
    the intro scenes reopening ~4 s after the restore; no frame over 100 ms within seconds of a death. The overlay's fps uses unscaledDeltaTime,
    so the drop he sees is real frames.
  - Why the intro scenes: `ScenesManager.FixedUpdate` → `UpdateScenes` → `AdditivelyLoadScenesAtPosition(CurrentCameraTargetPositionExtrapolated)`
    loads every scene under the camera target (plus `IncludedScenes`); `UpdatePosition` only moves that position while `UI.Cameras.Current.Target`
    is set (subagent reading of the decompiled code, `?` until logged).
  - Logging: frames over 25 ms in the 4 s before and 10 s after each death, two lines per death ("*" = GC ended in that frame), from a 512-frame
    history in `OriPortFrameRate`; at each scene request the glue logs the camera target position, the camera's target, Ori's position and
    `GameStateMachine.CurrentState` (80 lines).
- **In 1.0.3:** the log's info.txt says "app <name> (code <version code>)" (`KitActivity.appCode`), at the user's request, so two
  builds with the same name can be told apart. Until then: the third 1.0.0 is the one whose log has "loading in the background at BelowNormal".
- **1.0.0 (third build of that number, at the user's request: "make the new build as 1.0.0 since it will probably be the release"; version code 19,
  installs over 1.0.1/1.0.2; the second 1.0.0 went to tester B and is replaced). No new setup from 0.1.5.** Not run on a phone yet.
  - **Stutter when falling onto spikes (tester B's video: the drop is the moment he falls and dies):** in both 1.0.1/1.0.2 logs
    `upperGladesSpiderIntroduction` was asked for 1.2-1.5 s before the death, i.e. streamed in while falling. `LoadingBootstrap.Start` sets
    `Application.backgroundLoadingPriority = High`; on the PC `UberShaderPrewarmer.Awake` (scene `shaderPrewarm`) then sets `BelowNormal` for the rest
    of the game. The converter skips that scene, so the port kept High all game: Unity's async scene integration may take up to 50 ms a frame
    (BelowNormal: 4 ms). `OriPortScenes.Ensure` now sets BelowNormal when `introLogos` is asked for (right after the warm-up on the PC) and logs it.
    Confident from the code (a deviation from the PC), not yet confirmed on a phone.
- **tester B's 1.0.2 log (2026-12-12, Xiaomi 25097RP43G, 3 deaths):** GC is incremental (3 ms a frame, mode Enabled), so HybridCLR 9.1.0 keeps it.
  Each death: "checkpoint restored" 1.04 s after "Ori died", and that one frame takes 50 ms; no other frame over 40 ms in the 10 s after (the intro
  scenes reopening included). Stalls of 100-150 ms without a GC run come 3-8 s before two of the deaths, 16-24 s into upperGladesSpiderCavernPuzzle,
  with nothing else logged; cause unknown. The 583-733 ms stalls with a GC are at loading the save.
- **1.0.2. No new setup from 0.1.5.** Logging only, run by tester B.
  - **tester B's 1.0.1 log (2 deaths):** no frame over 100 ms at or after either death; the speed line covering the first has 16 slow frames up to
    83 ms (4-7 elsewhere), so the death stutter is a burst of 30-90 ms frames. Each stall over 100 ms (117-550 ms, also in plain play) comes with the
    GC count going up by one. The main/render times in stall lines stay ~10 ms: `FrameTimingManager` reports a frame from a few frames back, so they
    don't describe the stalled frame `?`. "checkpoint restored" never showed as the last event (scene requests come right after it, or it didn't fire `?`).
    The three intro scenes (`sunkenGladesIntroSplitA`, `...IntroBackground`, `...BackgroundB`) are asked for about 5.4 s after each death and after
    loading a save, wherever Ori is; reopening them caused no stall over 100 ms.
  - `ProjectSettings` has `gcIncremental: 1`; whether it is in effect with HybridCLR 9.1.0 on the phone is unknown: the boot now logs it.
  - Stall lines: frames over 40 ms within 10 s of "Ori died"/"checkpoint restored", and "a memory cleanup in this frame" when the GC count changed.
    "checkpoint restored" is also its own line.

- **1.0.1. No new setup from 0.1.5.** Not run on a phone yet.
  - **Stutter on death (tester B, Xiaomi 25097RP43G / Adreno 825, 1.0.0):** his warm-up worked (3,718 shaders in 103 s) but used up all 60 stall lines,
    so gameplay had none. Speed lines show 100-233 ms frames, and `sunkenGladesIntroSplitA`, `...IntroBackground` and `...BackgroundB` reopen at
    309/313/371/439 s while he played in upperGladesSpider* (`?` whether that is each death). On death the game fades to black,
    `Fader.OnFadeInFinished` calls `Resources.UnloadUnusedAssets` (`UberGCManager.CollectResourcesIfNeeded`, at most every 10 s), then
    `RestoreCheckpointController` loads every active scene's `SaveSceneManager` state (game code, interpreted) and unloads/streams scenes.
  - Logging only: `OriPortMark` (last event: scene asked for, "Ori died" from the glue when Sein's health reaches 0, "checkpoint restored" from
    `Game.Checkpoint.Events.OnPostRestore`); stall lines say how long after it they came. Stall lines skip the warm-up, 12 per 30 s, 300 in all.

- **1.0.0 (rebuilt; the first 1.0.0 was the same as 0.1.12, never given out, deleted with its tag at the user's request). No new setup from 0.1.5.**
  - **0.1.12's warm-up barely worked:** on the S24 Ultra it found 23 shaders in 2 s. The converted shared bundles list one asset each
    (`assets/oriport/shared/<name>`, its preload covering every object), so `LoadAllAssets<Shader>()` returns almost nothing; the game's own list
    (`shaderPrewarm`, level 302, with `sharedassets302`) is not converted (left out in Step 8, `ilpatch` skips `UberShaderPrewarmer`).
  - Now each shared bundle not already open is loaded whole (`LoadAllAssetsAsync`), its new shaders found with `Resources.FindObjectsOfTypeAll<Shader>()`,
    warmed (none + each single keyword), and the bundle unloaded. Marker `shaders-ready.txt` (stamp, then "done" or the next bundle): a skip carries on.
  - **S24 Ultra (Adreno 750), verified:** 3,718 shaders, 5,923 variants in 64 s (27 s loading), memory back to 329 MB after; UnityShaderCache grew
    6.0 to 15.4 MB, so Unity does keep compiled programs. Second start: no warm-up, title 1.3 s after start. Save loaded: 60 fps, 0 slow frames in 30 s;
    two stalls (516, 366 ms) at scene requests during the loading screen with small main-thread time: loading, not shaders. Cutscene stalls not tried
    (needs real play): waiting for tester D/tester C.
  - Known: stall lines are also written during the warm-up (it runs past the 20 s mark), using up part of the 60-line budget once.
- **0.1.12. No new setup from 0.1.5.** Not run on a phone yet.
  - **Short drops on new areas and cutscene starts (tester C, Mali-G57; tester D, OnePlus CPH2767 / Adreno 829):** tester D's speed lines show main-thread frames of 2-3 s in the
    kuroAttack cutscene scenes while the render thread averaged 5 ms. Likely `?` first-use shader compiles (GLES compiles at first draw; ~3500 shaders, 909 with
    keyword variants). `OriPortShaderWarmup` compiles every shader in the shared bundles (empty and single-keyword variants, `ShaderVariantCollection.WarmUpProgressively`)
    once, before the game starts, with a progress line; tap skips it for that start, it gives up after 8 min. Unity's libunity.so has a `UnityShaderCache/` with
    glGetProgramBinary, so compiled programs should stay on disk `?`; the log line "shaders ready" gives the time and the cache size found. Redone when the GPU
    driver or installed.txt changes. Shaders inside scene bundles (about 2 a scene) are not covered.
  - **Stall lines:** each frame over 100 ms (up to 60) logs main and render thread time and the last scene asked for.
  - tester C's phone is slow in general (main and render thread about 20 ms each at 0.60 scale): a different, later problem.

- **0.1.11. No new setup from 0.1.5.** Not run on a phone yet.
  - **Stretched picture after starting upright (tester A: "it first loads up Unity logo and then it rotates"):** the project allowed portrait
    (`allowedAutorotateToPortrait`, auto-rotation), which Unity applies before our code, at the start logo. Now sideways only from the first frame (`HclrBuild`),
    either side (`OriPortStart`: auto-rotation instead of `LandscapeLeft`), and `OriPortScreen.Keep` asks for the chosen size again if the picture has another.
  - **Frame drops (tester A, 0.1.10 at 0.70 scale: 52-60 fps, drops in upperGladesSpider*/Swarm and thornfeltSwamp):** the phone reported thermal status 3 ("severe") from about
    90 s on. Speed lines now also give main and render thread times (all frames and slow frames), the worst main-thread frame and memory cleanups, to tell CPU from GPU.
  - `Il2CppCompilerConfiguration.Master` set, but no effect seen (link still `-Os`, no `-flto`, same libil2cpp size).
  - `OriPortBadPositions` searches all bodies once a second again (was 4 times since 0.1.10).

- **0.1.10. No new setup from 0.1.5.** The rock below the maces works again (reported by the user, 2026-12-11).
  - **Rock below the maces, 0.1.9 did not help (tester A):** the log shows a hanging vine (`lianaRed`) broken from the moment the save loads. `OriPortBadPositions` now resets such a
    rope with the game's `ResetPhysicalSystemToTheOriginalState`, and guards Sein (the light), whose shots can carry NaN on. Same thing logged only twice.

- **0.1.9. No new setup from 0.1.5.** Tried by tester A: the rock stayed stuck.
  - **Rock below the maces (tester):** `OriPortBadPositions` now looks at characters, enemies and push blocks every physics step (was: everything once a second), also at their
    speeds. One that was never good starts over: an enemy through its placeholder, a block at its start. Grabs near a block that don't work are logged.
  - **Corrected:** a phone build does not refuse NaN positions set by code (only the editor does), so "it comes from the physics step" was wrong.

- **0.1.8. No new setup from 0.1.5.** Not run on a phone yet.
  - **Soul Link hidden after the first energy cell (tester; our bug since 0.1.6):** abilities waited for the Spirit Flame, but that cell (sunkenGladesEnemyIntroductionC, x -27)
    lies before Sein (sunkenGladesOriRoom, x -165). Soul Link now shows with any energy, except the prologue's 3 without the Spirit Flame.
  - **Bad positions** (`OriPortBadPositions`): rigidbodies whose position is not a number go back to where they were, logged. For the rock that gets stuck.
  - If `OriPortTouchState.Read` keeps failing, all buttons show instead of the last ones (`OriPortAndroid.Poll`).

- **Touch buttons checked for soft locks, from the game's code and data: none found, wrongly** (it missed Soul Link, see 0.1.8). Every place the game reads a button, the five `ButtonPressedCondition`s, the ability
  pickups and the levers and carried things were compared with `OriPortTouchState`. Nothing takes an ability away (both `GetAbilityAction`s give one: Spirit Flame, Glide), so waiting
  for the Spirit Flame can't hide buttons later. Not played through.

- **0.1.7. No new setup from 0.1.5.** Tried on the S24 Ultra (its screen goes to 60 Hz); at 90 Hz a tester's tablet shows 90 fps. 144 Hz not tried yet.
  - **90 and 144 Hz screens:** asks for 60 Hz, else targets a rate the screen can show (`OriPortFrameRate`, `OriGameActivity.askForSixty`). Speed lines in the log.
  - **Performance overlay:** one switch per stat, moved and resized in the layout editor (`PerfOverlay.java`); the game reads graphics.ini again each second.
    The old "fps" and "full" values still work.
  - **Pause and Map** sit below the keystone counter (user request).

- **Audit for silent differences from the PC (changed Unity APIs, field layouts, stand-ins): no confirmed bug.** Checked and rejected: one-shot emitters that burst again (only 42 of 268
  have nothing to end them, many sit in scenes as endless splashes, and the game's `OneShotEmitter` exists to stop the repeat, so 5.3 very likely repeats too); sprite sheet rows (1 system of 5,094
  could differ); particle scaling (5.3's own value); gradient reflection (same on PC). Open, unproven: 50 particle systems under a rigidbody that inherit its velocity; contact generation and
  depenetration defaults. Not covered: materials, Animator, most of AudioSource.

- **0.1.6. No new setup from 0.1.5.** All four confirmed on the S24 Ultra.
  - **Gibs that kept going:** `emissionRate` replaced the burst's curve (`knowledge/particles.md`). The 0.1.5 fix was for other emitters.
  - **Code updates:** the launcher patches the installed game code again at the first Play (`CodeUpdate.cs`).
  - **Dead button in the prologue:** ability buttons wait for the Spirit Flame (`OriPortTouchState`).
  - **Touch stick:** its base stays where the finger landed; the knob stays inside the ring (user request).
- **Also in 0.1.6:** setting up again is always possible (Game page, below Saves; user request: it must always be there). The
  service passes `--again`, and the converter throws away what is there, after checking that all the PC files are. Converter part tested on the PC, app builds;
  the screen not looked at yet.

- **0.1.5. Needs a new setup** (`Install.Format` = 4).
  - **Water surfaces were never drawn** (tester: no reflections). Nine shaders that make their own depth kept Direct3D's, because the translator saw them use
    the projection's z, for fog only. `Glsl.ProjectedDepth` now traces what the position's z is made of. Also lava, FX/Water and six effects. Confirmed on the
    S24 Ultra (title screen) with a test pattern as the reflection.
  - **White trails:** trail and line widths and colours were lost (other field layout in 5.3). `Builtins.AdjustLine`, 277 of them; data checked, not seen in play.
  - **White beam of shooting plants (cause a guess):** `TrailRenderer.time = 0` no longer wipes a trail; `OriPortTrails.SetTime` calls Clear. Not seen in play.
  - **Death explosions replaying:** a legacy one-shot emitter burst again before autodestruct saw it empty (e.g. `jumpingEnemyExplosion/acidParticles`). It now waits
    one frame. Not seen in play.
  - **Phones without DXT:** setup checks the GPU (`InstallService.readsDxt`) and passes `--etc2`; `Etc2.cs` re-encodes DXT1/5 as ETC2, same size. Measured on 41
    textures: 31-57 dB colour, lowest on characters' cut-out edges (Ori 32 dB). Shown correctly on the S24 Ultra; not tried on a Mali.
  - Push block workaround of 0.1.4 switched off (the fault was gone with a new save); code and logging kept.

- **0.1.4, not yet tested on a phone.** Push blocks: a held block is now kinematic and moved by OriPort (glue: `OriPortBlocks`, `OriPortBlockMove`), because
  a tester's block fell through the ground the moment it was grabbed. The cause is NOT known (PITFALLS). The new movement was simulated in Unity on the PC with
  that area's block and ground. Launcher: export, import and undo-import of saves (Game page; not run yet). `OriPortLog` keeps four earlier runs. No new setup.
- **Crash after the prologue (Huawei ANG-LX1): very likely out of memory.** Its 0.1.3 log: 4.9 GB used and 0.2 GB free before the crash, two low-memory warnings
  (the S24 Ultra uses 0.55-0.66 GB). The Mali GPU has no DXT, so Unity unpacks every texture. Planned fix: another compressed format at setup on such phones.

## 2026-12-10

- **0.1.2's fixes confirmed by a tester** (S24 Ultra): props and lake logs are right.
- **0.1.3, not yet tested on a phone: softlock at Sein.** `sunkenGladesOriRoom` waits for ButtonX (ButtonPressedCondition) before it gives Spirit Flame, and
  the Spirit Flame touch button was only shown after. The glue now shows it near such a wait. Every ButtonPressedCondition in the game was listed: the only
  one waiting for a hidden button. New optional switch `show_all` (controls.ini, Controls page). No new setup needed.
- **0.1.2 (with 0.1.1's changes): lost references between components.** Built-in components were converted as the tree was walked, and a reference to an object
  not reached yet became empty. 930 of the game's 2,420 joint links (70 files) were lost; such a joint is tied to the world's origin. Tester report: the
  floating logs on the first lake (`floatingLogSetup`, sunkenGladesIntroSplitA) are gone, a softlock. Fixed by converting built-in components last. Checked against the
  originals on the PC: all joint links and all 173,648 renderers' layers and orders agree. **Not yet tested on a phone.** `Install.Format` = 3.
- **0.1.1 (not given out):** the converter dropped every MeshRenderer's sorting layer (Writer.cs), so props were drawn in the wrong
  order. Probably the cause of the testers' jagged, invisible and clipping props, and of our own "blocky ground edges". Needs a new setup:
  `format.txt` / `Install.Format` = 2, and the launcher asks for it (saves are kept).
- Crash report: Huawei ANG-LX1 (Mali-G57, Android 10), right after the prologue, last log line `sunkenGladesIntroSplitB`. Cause unknown; the log has no crash
  details. 0.1.1 logs memory at each scene load and low-memory warnings, and exports Unity's crash files and Android's exit reasons.
- Every update is numbered from now on (D25): `release/release.sh`, `release/CHANGES.md`. The first testers have 0.1.0.
- **OriPort 0.1.0, the first build for testers** (`release/`, guide `release/TESTERS.md`): app ID `com.oriport.ori`, its own signing key,
  our own icon (a soul flame), no permissions for files or the network. The setup needs no "all files" access any more (D23).
  Tested on the S24 Ultra: picking `Download/Ori`, then the whole setup with delete-as-you-go: about 8 minutes, 740 MB of
  memory, at most 127 MB of extra storage, all 605 bundles as on the PC; title screen from the final app.
- Performance overlay: off, FPS or full (frame graph, 1% low, memory, processor, temperature). Tested on the title screen. Its position
  and the removal of a wrong GPU time came after that test.
- **Setup in the app:** the launcher converts the player's game on the phone (InstallService runs the converter as a program; progress,
  stop, carry on, optional delete-as-you-go) and starts it. The test app now has the launcher; no game DLLs ship in it any
  more (38 MB). S24 Ultra, originals kept: about 13 minutes in the background, 751 MB, all 605 bundles and 6 DLLs as on the PC; the
  game ran from them into Sunken Glades. Stop and Carry on tested. Not tested: the folder picker (reached its permission screen).
- **Controllers** (D22): read in Java (Gamepad.java) instead of Unity's Input System. Tested with a virtual Xbox pad (`uinput`): menus,
  d-pad, stick, jump, pause, Xbox prompts, touch buttons hiding, pause when unplugged, back to touch. Not tested: a real
  controller, the triggers, vibration.
- Launcher: removed the resolution slider (the same setting as the game's own option) and the Quality preset (nothing read it).
- **Converter `install`: the whole game in one command, small enough for phones** (D21). S24 Ultra, with `--delete`: **517 s** (was 775),
  **733 MB** peak memory (was 4.4 GB), at most **61 MB of extra storage** (was about 12 GB on top of the game files). Resumes after being
  killed (tested on the PC, halfway, with `--delete`). Checked: the phone's 605 bundles equal the PC's; levels equal the
  separate steps' byte for byte; in 33 shared files the pictures are stored in another order, contents identical
  (`slimcheck`: 4,593 textures, 163 sound files, 74,833 objects).
- **The converter runs on the phone** (D20): `converter/Phone` compiles the same sources to a native Android program
  (.NET 8 NativeAOT, 11 MB). On the S24 Ultra, byte-identical to the PC: a level (0.9 s, 62 MB), art files of 153 MB (0.9 s) and
  759 MB (2.1 s, 1.3 GB of memory), both patched game DLLs (0.7 s). Run from adb, not yet from an app.
- **The whole game converted on the phone: 12 min 55 s**, all 302 levels and 303 shared files identical to the PC's, no failures. Peak
  4.4 GB of memory (too much for cheaper phones) and 22 GB of storage. Numbers in converter/README "On the phone".
- Converter: a shared file that is missing is now an error (its objects used to be dropped silently).
- **Fixed: flipped terrain outlines.** 54 shaders read the game's copy of the screen
  (`_AlphaGrabTex`) with Direct3D's top-down rule. `Glsl.cs` turns it the right way up and refuses a program it doesn't
  recognise. Checked over every shader: 3,839 of 3,846 still translate. Verified
  on the S24 Ultra in the Sunken Glades: the mirrored outlines are gone; the blocky ground edges are a separate matter.
- Prompt icons: every one had its white ring trimmed off (the joystick looked off centre), because ours are drawn on the game's
  own button shape. They now get a whole square (`OriPortTouchState.Square`). Redrawing the joystick alone did not
  fix it (user, 2026-12-10). On the phone the rings show whole
  and centred (Jump, tick, copy, delete, back); the user confirmed the joystick.
- The touch icons were seen in an in-game sign during the user's play.
- Docs and knowledge base brought up to date: STATUS rewritten, stale "needs a PC" statements removed, changelog dates corrected.
- **Fixed: the game froze after leaving and reopening it.** It switched `Application.runInBackground` on focus changes; on
  Android that could stop the engine for good. The IL patch leaves the setting alone on a phone. Verified in gameplay
  on the S24 Ultra: one build, old behaviour freezes after opening recents (2000 ms pause timeouts in logcat), fixed
  behaviour passes shade/popup/recents/home/20 s away, two rounds.
- **Touch controls rebuilt** as one button per ability (appear as Ori learns them), floating stick, drag to aim for Bash and Light
  Burst, charge jump on release, taps and swipes in menus and the map. Tested on the phone: all but Bash aim, the skill
  tree and gamepad switching. Layout editor: hold Pause 1 s (fixed: crash on opening, title bar over two buttons; saving a layout not tested).
- Prompts show the touch icons (checked in menus and "Game paused").
- The Resolution option lists 100-50% of the phone's screen and really applies. Full Screen does nothing on a phone.
- Converter: `slim --stream` (textures in `.resS`, extras soundtracks not preloaded) and `slimcheck`; title scene unloads in play; memory 1.38 -> 1.20 GB on the phone.
- Fixed: revisited scenes turned pink (bundles are reopened at each load); sounds in badly packed blocks (`fixblocks`).
- Converter: bundles open only when a scene needs them (memory 1.69 -> 1.38 GB, measured on the phone); memory report in
  the test app. Touch controls confirmed by the user on the phone.
- Converter step 8: all levels converted (`preloadall`), gameplay verified on the phone, touch controls in the test app.
- Converter step 7: shaders. D3D11 programs translated to GLSL ES 3 in plain C# (`Dxbc`, `Glsl`, `ShaderLab`,
  `ShaderAsset`), full material properties, Shader.Find redirect, prewarm skipped. Verified: title screen on the phone.
- Converter step 6: the game boots itself on the phone to the title screen state (blank picture, no shaders yet):
  Resources.Load redirect (`OriPortResources`, `preloadres`), game settings sync, AudioMixer, template v7, boot mode.
- Converter step 5d: audio clips (FSB5 Vorbis copied into the bundle's .resource file), template v6, `classes` takes a
  file pattern. Phone: 16 of 16 played clips produce sound; one clip of 568 refused by FMOD (known issue).
- Converter step 5c (part 2): scene preload list (`preload`), compressed meshes, `loadorder`; phone: level 3 with five
  shared bundles, 0 missing scripts. Corrects part 1's load-order explanation.

## 2026-12-09

- Phone run 2 (build 3): next boot blocker was `OutputFolder.AppData` falling back to `/` on Android; patch rule 32
  (AppData = persistentDataPath on phones). Build 4: the game boots and plays on the phone (user report: "runs pretty
  well"); two visual bugs reported.
- Legacy particles: World-space emitters no longer scale size by the transform; size growth is linear. Fixes the
  screen-sized "wave box" on jumps (seinJumpDustEffectParticles).
- Materials: second restore pass (57 more, incl. the spirit leaf's 5); restore script gained `--clean` (several
  exports), agreed-property restore, wildcard texture group, counter-texture matching.
- Builder: AssetRipper export paths are made absolute (relative paths resolved in AssetRipper's folder, exported
  nothing).
- Converter step 5c (part 1): `shared` command (a sharedassets/resources file -> its own bundle, stable path IDs,
  CAB names), levels reference shared bundles through external entries, `pack` (LZ4), `verify` checks duplicate IDs;
  RunScene `-oriShared`; test app loads shared bundles first. PC: level 3 loads with its five shared bundles.
- Converter step 5b: built-in components by field name over template v5 prototypes (physics, joints, line/trail,
  ParticleSystem with its 5.3 -> 2022 renames, text, animation, audio, camera, PhysicMaterial); legacy particles and
  GUIText/GUITexture -> OriPort.Compat MonoBehaviours; `Writer.cs` (scene file + .sharedAssets outputs); `verify`
  command; `OriPort.Compat` asmdef in the Unity project; RunScene prints built-in samples. Prefab copying across files
  dropped (shared bundles next). PC and phone: 361 game components, 0 missing scripts.
- Converter step 5a: `scene` command writes a whole level as a Unity 2022 scene bundle; template v4 (standalone scene
  bundle); textures keep DXT formats; Gradient layout fix; MonoScripts in .sharedAssets; sequential scene IDs;
  `OriPortBundleCheck.RunScene`; `classes`, `bundleinfo` commands; `dump` searches every file of a bundle. PC and
  phone: the game's own LoadLevelAdditiveAsync loads sunkenGladesRunaway (790 objects, 0 missing scripts).
- Converter step 4: `prefab ... <Managed>` writes the game's MonoBehaviours, MonoScripts and data assets (5.3 layout
  + type tree, PPtrs remapped, byte-exact round trip check); template v3; `monos` and `find ... <Managed>` commands;
  `OriPortBundleCheck` editor tool. Verified on PC (real classes) and on the phone (HybridCLR, animates).
- Converter step 3e: Ori's six patched DLLs run on the phone under HybridCLR (all types, static constructors and
  MonoBehaviours OK). `ilpatch --ref` retargets forwarded types to their defining assemblies (also in attributes,
  incl. Compat types); `ilcheck` takes any DLL, checks attribute type arguments and flags non-public types;
  test app loads supplementary AOT metadata.
- Converter step 3d: the 32 behaviour rules as IL edits (`IlBehaviour.cs`, 14 edits, each checks its IL shape);
  verified by decompiling. `OriPortVideoPlayer` no longer implements the game's `IVideoPlayer`; new
  `GameGlue/OriPortVideoAdapter.cs` does (PC), the same class is emitted into the game DLL (phone); builder rule
  updated (upgrades already-patched projects). Fixed a stray System.Private.CoreLib reference from `ilpatch`;
  `ilcheck` now flags references resolving outside the given dirs. New `ildump` command.
- Converter step 3c: `ilpatch` (Mono.Cecil) patches the 5.3 game DLL for 2022 (Compat retargets, Profiler, PNG,
  CaptureScreenshot, isWebPlayer, SerializePrivateVariables); `ilcheck` now also checks attributes and obsolete members;
  patched DLL: 0 missing, 0 error-obsolete. Compat `Particle` fields became properties (the DLL calls getters).
  `converter/CompatBuild` compiles the stand-ins as `OriPort.Compat`. IL plan for the 32 behaviour rules written.
- Converter step 3a: HybridCLR v9.1.0 on 2022.3.62f3, tested on the phone: a MonoBehaviour from a DLL loaded at
  runtime, on a prefab in a bundle, gets its serialized fields and runs (`converter/HybridClrSpike/`). Step 3b:
  `ilcheck` lists what the 5.3 game DLL references that 2022 lacks: 4 types, 55 members, all known.
- Converter step 2 (D15): `prefab` writes a whole GameObject tree from a 5.3 level into one 2022 bundle with all
  references rewritten; `backgroundMid` (56 objects, 49 renderers, 24 meshes, 23 textures) loads and renders in
  Unity 2022. Template v2 + load test now in `converter/TemplateProject/`.
- Legacy particles: the emitter forgets its last position when re-enabled. The game's pool creates effects at the
  origin and moves them before showing them, which counted as one frame of emitter speed: footstep/jump debris
  (emitterVelocityScale 0.05) flew off fast to the right (user's phone run). Smoke test 24 logs particle speeds
  after each press: debris now 2-12 units/s, 0 errors.
- OriPortLog: the game log as `Player.log` (previous run `Player-prev.log`) in the app folder on Android, written
  by a background thread, repeats collapsed, 16 MB cap; the launcher's Export logs already zips those names.
  Build 5 (both visual fixes + log file) built (0 errors) and installed over USB.
- Smoke test: `-oriShotAfterPress <s>` takes an extra screenshot that long after each scripted press.

## 2026-12-08

- Builder `replace-shaders` (working stand-ins for all 3,816 placeholder shaders) and `fix-duplicate-ids`
  (4 UI prefabs Unity refused to load; options screen error gone).
- Builder `lift-shaders` (D14): translates the game's own D3D11 programs to HLSL from a Yaml export of the
  player's install. Keyword variants, reversed-Z depth conversion, property-type fixes. 963 of 967 lift.
- **Title screen renders correctly** in Unity 2022 with 0 errors (smoke test 8).
- Smoke test saves the Game view as well. Unity licence: a stale sign-in token made the editor refuse to start
  once; opening Unity Hub refreshed it (PITFALLS).
- Smoke test drives input (timed presses through the virtual pad) and reports audio: per-clip playback, live
  mixer levels, per-clip and A/B listening modes.
- Builder `fix-audio-channels`: fixes the mono channel count AssetRipper writes into 227 quad Vorbis clips (the
  "underwater" title ambience). Confirmed by ear by the user.
- Legacy-particle stand-ins set up before game scripts; the prologue rain no longer shows over the title menu.
- `lift-shaders`: properties bound as textures but declared as vectors are now `2D` (the `_LightMain0` /
  `_LightBounce0` errors in the prologue scenes are gone). Smoke test 14: 0 errors.

- Title logo restored: editor play sessions had saved faded materials into the test project; added
  `OriPortMaterialGuard` and restored 171 materials. Smoke test 15: logo visible, 0 errors.
- Builder `export-project` / `export-yaml` (AssetRipper headless from the builder). `export-yaml` covers all 3,811
  shaders and all 2,161 clips; `fix-audio-channels` found 23 more quad clips (250 in all).
- Builder `fix-bool-lists`: `List<bool>` fields exported as hex strings broke the dynamic music
  (`SoundCompositionPlayer` ArgumentOutOfRange, smoke test 16).
- patch-scripts rule 19: `EnvironmentLight.ClearBind` set the light texture slots as colours (a game bug Unity
  5.3 ignored); on 2022 it blocked the next `SetTexture` (`_LightMain0`/`_LightBounce0` errors). Now a no-op.
- **Gameplay reached in the editor** (smoke test 20): title -> new game -> prologue -> the first playable
  section; walking and jumping through swallowsNestTheGift, swallowsNestCaveBefore into swallowsNestGettingBerries.
  Lighting, foliage, animation and camera look right.
- patch-scripts: the 7 auto-upgradable API uses (8 sites) rewritten, so Unity's Script Updating dialog no longer
  appears; music layer guard for theGift's data (29 rules).
- Smoke test: `-oriPressFrom <scene>` (press clock starts when that scene loads; fixed times once landed on Quit),
  focus-loss pause screens closed, editor-only messages listed apart.
- Smoke test 21: boot -> title -> prologue -> gameplay (swallowsNestGettingBerries) with **0 errors** (only the
  editor-only "Destroying assets" messages).
- lift-shaders: integer instructions; the 6 SeinWater shaders (the game's water) lift. Left: `Water Shader`
  (immediate constant buffer) and `Standard` (`sample_c_lz`); 3,809 of 3,811 lifted.
- **D15 (user requirement): building must happen on the phone.** Converter spike: a texture and a mesh from the
  player's 5.3 files written into Unity 2022 bundles in plain C# (no editor) and loaded by Unity 2022: passed
  (`converter/`).
- Research: no-PC routes (`docs/research/no-pc-build.md`).
- **First Android APK built** (milestone 1 test build): 11 scenes embedded, IL2CPP arm64, Vulkan + GLES3, ASTC;
  1.83 GB APK (`<private workspace>/builds/OriPort-test.apk`, private: contains the user's game data).
  Rebuild after the first: 11 min. Not yet run on a phone.
- First run on a phone (Galaxy S24 Ultra): launcher -> Play -> Unity (Vulkan, Adreno 750) -> loading screen, then
  stuck: `OutputFolder.BuildOutputPath` creates a folder under `Application.dataPath` (the read-only APK on
  Android), so `GamePlaceholder` never created the game controller. Fixed (rule 30), plus `WindowManager` off
  Windows (rule 31). Rebuild 3 for the second run.

## 2026-12-07 (evening)

- Full asset import of the converted export finished; patch rules 11 to 18 and `setup-project --link` applied;
  the whole project compiles on 2022.3.62f3.
- Added `OriPortSmokeTest` (editor, command line play-mode test with error report, timeline, screenshots).
- First play: boots through the shader warm-up and intro logos to the title screen at 60 fps, 3 errors (see
  STATUS). Confirmed the below-60-fps slowdown (about 0.4x speed at 22 fps). Found that `WaitForEndOfFrame` never
  resumes in `-batchmode` (tests must be windowed).

## 2026-12-07

- Controller support checked against the game code; added pause-on-disconnect and the launcher Vibration switch
  (OriPortControllerHooks). Verified: code-only project compiles.

- OriPortBoot (60 fps target, resolution scale, FPS counter, device log) and OriPortSettings (kit Ini reader).
  Verified: code-only project compiles.

- Android layer: launcher (kit), game activity with touch overlay (kit), Ori touch layout, JNI glue, manifest;
  minSdk 26 (guarded the one API-30 helper). Verified: javac against android-35 (0 errors) and android-26 (only
  guarded calls). setup-project also installs the manifest.

- Builder `setup-project` + builder README. Verified on a scratch project (two runs, second is a no-op).

- Input: OriPortVirtualPad (touch state + Input System gamepads) injected at XboxControllerInput; XInput skipped
  on Android. 5 rules (18 total). Verified: code-only project compiles with the Input System package.

- Builder `convert-videos` (FFmpeg 9.1): .avi → .mp4 with stream copy + AAC. Verified with ffprobe (durations,
  codecs, faststart).

- Platform services: Steam left to the game's offline path (+1 null guard); videos via OriPortVideoPlayer
  (UnityEngine.Video); saves to persistentDataPath. 13 patch rules, still compiles (code-only project).

- Unity 2022.3.62f3 + Android installed. Game code compiles on it with 0 errors (code-only project); added
  GUILayer and MovieTexture stand-ins and the builder `patch-scripts` step (10 rules). Verified by: Unity batch
  compile log and the built Assembly-CSharp.dll.

- AssetRipper export done; measured the uber-shader feature set (1,549 property sets over about 40 modules).
  Verified by: parsing every exported uber shader's Properties block.
- Installed Unity Hub (by the user) and Unity CLI 1.3.0.

- Project started. Fingerprinted Ori DE (Unity 5.3.2 Mono), pinned hashes, decompiled the game code into the private
  workspace, surveyed porting blockers. Verified by: exe version info, file listing, ilspycmd output, grep counts
  (see `KNOWLEDGE.md`).
- Chose the architecture (`DECISIONS.md` D1 to D6): managed rebuild on Unity 2022.3 LTS with IL2CPP; shareable
  as source + builder; data pack imported by the launcher.
- Added the user's launcher and touch-controls UI kits (`ui-kits/`, GPL-3.0-or-later).
