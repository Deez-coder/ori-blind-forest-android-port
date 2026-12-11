# On the phone

## Frame timing consequence (from playerData.txt; confirmed in the editor)
`Time.fixedDeltaTime = Time.maximumDeltaTime = 1/60 s`. Unity never advances game time by more than
maximumDeltaTime per frame, so below 60 fps **the game runs slower than real time** instead of skipping steps. On
phones the frame rate must hold 60; graphics options trade quality/resolution, and a 30 fps cap would mean
half-speed play. Confirmed in the editor (2026-12-07): see "Time-step slowdown" in [the-game.md](the-game.md).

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

### Slow on a 144 Hz screen: 60 fps isn't a divisor (2026-12-11, not confirmed)

A tester's tablet (25097RP43G, Snapdragon 8s Gen 4, Adreno 825, 1600x1068 as Android reports it, very likely a Xiaomi Pad 8 with a 144 Hz screen) felt slower than the
S24 Ultra (0.1.5). Our build has `androidUseSwappy: 1` and `targetFrameRate` 60; Unity's issue tracker says Swappy clamps the target down to a divisor of the refresh
rate: 144 / 3 = 48 fps, and below 60 this game runs in slow motion. The log has no frame rate or refresh rate, so this is a guess until the tester tries the screen at
60 or 120 Hz. Planned: ask Android for a 60/120 Hz mode, else a target of the lowest divisor above 60 (72), and log both rates.
