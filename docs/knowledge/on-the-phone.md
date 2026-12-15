# On the phone

## Frame timing consequence (from playerData.txt; confirmed in the editor)
`Time.fixedDeltaTime = Time.maximumDeltaTime = 1/60 s`. Unity never advances game time by more than
maximumDeltaTime per frame, so below 60 fps **the game runs slower than real time** instead of skipping steps. On
phones the frame rate must hold 60; graphics options trade quality/resolution. Since 1.0.2 the app can raise
maximumDeltaTime to allow two steps a frame (full speed at 30 fps, a last resort). Confirmed in the editor (2026-12-07): see "Time-step slowdown" in [the-game.md](the-game.md).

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

## Pitfalls

### Frozen after leaving the app: the game's own runInBackground switching (2026-12-10)

`GameController.OnApplicationFocus` turns `Application.runInBackground` off/on with focus. On Android that could leave Unity's
loop stopped: "Timeout (2000 ms) while trying to pause the Unity Engine", then no frames ever. The first test (home screen at
the title) did not reproduce it; a settings popup plus recents during play did. Two traps: the test app's `[GAME]`
log lines end after 60 s (not a freeze), and whole-process CPU is a poor measure; count `UnityMain` thread ticks.

### Slow on a 144 Hz screen: 60 fps isn't a divisor (2026-12-11, cause confirmed; fix works at 90 Hz, 144 Hz not tried)

A tester's tablet (25097RP43G, Snapdragon 8s Gen 4, very likely a Xiaomi Pad 8 with a 144 Hz screen) ran at about 45 fps in play and 60 when standing still; with the
tablet set to 60 Hz it is a smooth 60. Swappy rounds the target of 60 down to a divisor of the refresh rate (144 / 3 = 48), and below 60 this game runs in slow motion.
The 60 at rest is most likely the screen dropping to 60 Hz when nobody touches it, as Android tablets do. Since 0.1.7 `OriGameActivity.askForSixty` asks for a 60 Hz (else
120 Hz) display mode, and `OriPortFrameRate` sets the target to the lowest rate from 60 up that the screen's rate allows (72 at 144 Hz, 90 at 90 Hz) where the request is
ignored. On 0.1.7 the tester's tablet, set to 90 Hz, shows 90 fps: the 60 Hz request was apparently ignored and the fallback target did the work. It logs the screen's rate when it changes and the frame rate, slow frames and heat about every 30 s of play.

### Stretched picture when started upright (2026-12-12, fixed in 0.1.11, confirmed)

The manifest locked the game to `sensorLandscape`, but the Unity project still allowed portrait (`allowedAutorotateToPortrait = 1`, default orientation auto-rotation).
Unity applies those itself as the player starts, before any script: a phone held upright showed the Unity logo upright, then turned when `OriPortStart` set
`LandscapeLeft`, and the picture (`Screen.SetResolution` at boot when the scale is below 100%) could stay stretched. "Sometimes" = only when started upright.

### Frame drops and heat (2026-12-12, tester A's S24 Ultra on 0.1.10, open)

52-60 fps over 16 minutes at 0.70 resolution scale; drops in upperGladesSpider*/Swarm and thornfeltSwamp areas. Android's thermal status was 3 ("severe") from about 90 s on,
even when the reported temperature fell to 23 C, so the phone was throttled. The game itself has no quality levels (only Motion Blur and vsync in `GameSettings`).

### Frame rate cap, the game's VSync (2026-12-12)

Everyone gets 60 fps: `OriGameActivity.askForSixty` asks for a 60 Hz screen. Only where the phone refuses does `OriPortFrameRate` aim higher (90 at 90 Hz, 72 at 144 Hz):
a cap of exactly 60 on such a screen becomes 45 or 48 (Swappy rounds down), and below 60 the game runs in slow motion. The game's logic runs 60 steps a second
whatever the frame rate. The game's VSync option sets `QualitySettings.vSyncCount`, which Android ignores: it does nothing here.

### Short drops on entering areas and cutscenes (2026-12-12, 0.1.11 logs; fixed by the shader warm-up)

Two testers (tester C: Mali-G57 at 0.60 scale; tester D: Adreno 829 at 1.00) report short drops on new areas and cutscene starts. tester D's 30 s lines in the kuroAttack cutscene scenes:
worst main-thread frame 2-3.4 s while the render thread averaged 5 ms; elsewhere a steady 60. The converted game has ~3500 shaders (4439 objects, 36 MB), 909 with 7
keywords; on GLES Unity compiles a program at first draw. 1.0.0 warms them all once (`OriPortShaderWarmup`, 64 s on the S24 Ultra, Unity's on-disk cache grew 6 to 15 MB and the next start skipped it); this fixed the drops; shaders inside scene bundles still compile on the first visit to an area.

### Stutter on death (2026-12-12, tester B's Xiaomi tablet; one ~50 ms frame left, accepted)

(1.0.1 and 1.0.2 here are the test builds of 2026-12-12, not the public versions of the same names.)

At death the game fades to black, `Fader.OnFadeInFinished` runs `Resources.UnloadUnusedAssets` (at most every 10 s), and `RestoreCheckpointController` loads
every active scene's saved state. In 1.0.1's log the deaths themselves gave only 30-90 ms frames; every stall over 100 ms (also in normal play) came with
a GC run. `FrameTimingManager.GetLatestTimings` describes a frame a few frames back, so its main/render times in a stall line are not that frame's.
1.0.2: GC is incremental with HybridCLR 9.1.0 (3 ms slices); the checkpoint restore itself is one 50 ms frame; 100-150 ms stalls without GC came in the spider cave
shortly before deaths, cause unknown.

## A mid-range Mali phone (2026-12-14, tester log, 1.0.0)

Samsung SM-A346E (Dimensity 1080, Mali-G68 MC4, 5.4 GB). At 100% resolution 12-29 fps with main and render thread both 30-70 ms: the graphics
chip is the limit (Ori draws many layers of transparent sprites over each pixel, plus full-screen post passes). At 50%: 41-54 fps, render thread
7-12 ms, main thread 12-20 ms with slow frames around 26 ms and 400-800 ms frames right after scene requests. So on such phones resolution is the
first lever and the game code's main-thread time the second. The shader warm-up took 116 s. Hence the Performance options in 1.0.1.

## The processor is the limit on mid-range phones (2026-12-15, two players' logs, 1.0.1)

Samsung SM-A346E at 40-50% resolution and Infinix X6895B (Helio G99, Mali-G57 MC2, 1576x720, 90 Hz) at 70%: 32-54 fps in Sunken Glades, main thread 18-27 ms. The
code that runs the game is interpreted, so compiler flags (-O3 since 1.0.2), what else uses the fast cores (the touch controls did, at every stick movement) and the
phone's clock speed all count. The Infinix switches between 60 and 90 Hz by itself, and the target follows. Players report 1.0.2 as much smoother, but
there are no numbers yet: compare the speed lines, which now split the frame ("a frame: steps ... scripts ... drawing and waiting").

### Where the processor time goes (2026-12-15, simpleperf, S24 Ultra, 15 s of running in Sunken Glades)

- Threads: UnityMain 41%, UnityGfxDeviceW 28%, RenderThread 6%, sound mixer 5%, UI thread 4%, the rest are job workers.
- UnityMain by library: libunity 50% (drawing setup, spread over many small functions), libil2cpp 26% (the interpreter's own loop 16%), libc 16% (mostly system
  calls), reading the clock 7% (`Baselib_Timer_GetHighPrecisionTimerTicks`; who asks is unknown).
- About a third of the main thread is inside calls into game code. UnityGfxDeviceW: about 60% is the graphics driver itself.
- The app is `profileable` from adb. Method: knowledge base, `android/performance-and-heat.md`.
