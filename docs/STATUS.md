# Status (resume here)

**Updated:** 2026-12-15

## Goal

A shareable Android port of Ori and the Blind Forest: Definitive Edition: launcher, customizable touch controls,
graphics options, good on low-end and high-end phones. **Players must be able to build it on the phone, with no PC**
(D15, a release condition). Only our own code is published.

## Where it stands

| Part | State |
| --- | --- |
| Converter (`converter/`) | Runs **in the app, on the phone** (D15 met on the S24 Ultra: about 9-13 minutes, 751 MB of memory, resumable, optional delete-as-you-go). |
| App (`converter/HybridClrSpike/`, package `com.oriport.ori`, shown as **Ori BF Port**) | **Newest public release: 1.0.2, 2026-12-15** (version code 28; 1.0.0 was the first, 2026-12-14), APK `release/Ori-BF-Port-1.0.2.apk`, on the GitHub repository's Releases page (published by the owner). Launcher, setup and game in one ~40 MB APK without game files; played through on several phones at about 60 fps. |
| Touch controls | One button per ability, stick that appears where the thumb lands, layout editor; touch icons in the game's prompts (2026-12-10). |
| Controllers | Work (virtual Xbox pad); a real one, the triggers and vibration untested. |
| Launcher (`unity/Assets/OriPort/Android`) | Setup with the folder picker, Play, performance presets and options, performance overlay, touch and vibration settings, saves import/export, log export, Credits tab. |
| PC pipeline (`builder/`) | Development reference only: rebuilds the game as a Unity project to compare against. |

## Resume here

1. **1.0.0 to 1.0.3 are out. 1.0.4 is built** (`release/`, code 30: the Exynos/Xclipse memory fix) and handed to the owner. **First to confirm:** a player with an Exynos phone (GitHub issues 3, 6, 9, 10) installs it over 1.0.3, is asked for a new setup, and gets past 14%. Other open issues: 1 SD card, 2 fast rhino, 4 PowerVR 10 fps, 5 Bash drops to 45 fps, 7 push blocks, 8 external screen. The owner publishes GitHub releases; I prepare source, release notes and the APK
   (names of old test builds are reused, version codes always go up; `release/release.sh`, `release/CHANGES.md` first, then tag `v<version>`).
   Source: https://github.com/Deez-coder/ori-blind-forest-android-port. Before any push: no private absolute paths (`<private workspace>`), no
   tester nicknames (tester A-D; device models are fine), no personal email (the repo's git identity is the GitHub no-reply address), no game content.
2. Watch player reports (Export logs zips). First things to confirm from logs: the white streaks (paused lists), the
   shader warm-up on more GPUs ("shaders ready"), frames around deaths ("frames over 25 ms ... Ori died").
3. **Heat (open):** measured on the S24 Ultra (2026-12-24, numbers in `CHANGELOG.md`): `discard_tiles` and the power saving hint change nothing
   measurable there, `screen_vote` has nothing to do (the screen is at 60 Hz anyway). `job_workers = 2` looks like 7% less processor time (single runs). Next: watts from an unplugged
   session (the speed line logs them); repeat `job_workers = 2` and compare loading; look at the pause menu, map and save pictures with `discard_tiles`; get a 1.0.2 log from the
   Xiaomi player, whose heat log was from 1.0.1. Keep only what helps. `discard_tiles` and `power_saving` are off by default in 1.0.3.
   The owner's S24 Ultra still has the test build 1.0.3-heat2 (code 29; going back to 1.0.2 would need an uninstall). The next step there is the owner's: about 20 minutes of play
   unplugged, then Export logs. The phone is shared with other projects: ask before using adb. The power test is `<private workspace>/spike/step6/heat.sh`.
   **First to confirm in 1.0.3:** the `stick_fixed` option on a phone (only checked on the PC), and the screen rate in a log from the Xiaomi.
4. **Waiting for player logs of 1.0.2** (processor work for 60 fps, more options). It was measured on the S24 Ultra (`CHANGELOG.md`): the touch controls cost about a fifth of what they did.
   **Players report the game is much smoother (2026-12-15); no numbers yet:** compare the speed lines of the SM-A346E and the Infinix X6895B with 1.0.1's. `below_60 = skip` is unplayed.
   Next candidates come from the profile in `knowledge/on-the-phone.md`: half of the main thread is Unity's own code, so drawing fewer things may help more than
   moving game code to native code. The plant loop is not worth it (switching it off saved nothing).
   Performance work aims at 60 fps; 30 fps is a last resort (owner's rule).
5. Polish backlog: the Sunken Glades intro scenes that reload ~4 s after every checkpoint restore (log lines show the camera target at each
   scene request); warming the shaders inside scene bundles too (first visit to an area may hitch once); a reproducible APK build from the
   repository (`docs/BACKLOG.md`).
6. Still untested by anyone: a 144 Hz screen, a real controller (triggers, vibration), a clean install on a brand-new phone, the Theater videos.

## Left after the release

- Setup on a phone with little memory; memory cards; replacing or clearing Unity's DLLs in the kit (licence); NU1903 advisory (D20).
- Confirm ETC2 setup (0.1.5) on a phone without DXT: setup time, memory, pictures.
- The Theater videos (not converted). A real controller.
- A clean-install test from scratch.

## Known problems

- Two game shaders and a few engine ones don't translate (7 of 3,846; list in converter/README step 7).
- Jagged, invisible or clipping props: missing sorting layers, fixed in 0.1.2 (confirmed by a tester). Missing logs on the first lake: lost joint links, the same.
- Crash after the prologue on a Huawei ANG-LX1 (Mali): very likely out of memory (4.9 GB; no DXT support, so textures are unpacked). 0.1.5 converts them to ETC2 at setup; not confirmed on such a phone. **The 2026-12-11 13:09 log of 0.1.5 is not a test of it:** the game there was still the old setup (info.txt "by an older version", install.log identical to before), 4.8 GB again. Waiting for a new setup.
- Short drops on new areas and cutscenes: fixed by the one-time shader warm-up (since test build 1.0.0; ~3,700 shaders, 64 s on the S24 Ultra, 103 s on tester B's tablet; Unity keeps them on disk). Left: one ~50 ms frame at each checkpoint restore, accepted; shaders inside scene bundles compile on the first visit to an area.
- White streaks pouring where they don't belong (tester A): **open**. The portal fix (`OriPortPortals`) didn't help and the photo shows no portal. Needed: a 1.0.2 log exported after pausing the game with the streaks on the screen ("particle effects on the screen" lines name them).
- Frame drops (tester A, 0.1.10): 52-60 fps in busy areas with the phone thermally throttled. Later logs on other phones hold 60; the stall in streamed areas was the loading priority (fixed, BelowNormal as on the PC). Quality-neutral fixes first if more is needed (user).
- Stretched picture after starting with the phone upright: fixed in 0.1.11, confirmed by the user (2026-12-12).
- Rock that sticks and shakes (tester A, 0.1.7): always the one below the maces; fixed in 0.1.10 (tester); a broken vine kept in the save. What breaks the vine first is unknown (`knowledge/the-game.md`).
- Soul Link after the first energy cell: fixed in 0.1.8 (no reports since).
- Push block that fell through the ground when grabbed: gone with a new save. The workaround is off, only logging (`OriPortBlocks.Move`, `knowledge/the-game.md`).
- Tester B's 144 Hz tablet (Snapdragon 8s Gen 4): 45 fps, 60 with the screen at 60 Hz. 0.1.7 asks for 60 Hz; Tester B on 0.1.7 with the screen at 90 Hz: the overlay says 90 fps, so the fallback target works there; 144 Hz not tried (`knowledge/on-the-phone.md`).
- 0.1.5 fixes waiting for a tester: white trails and beams of shooting plants. Its death explosion fix did not help the gibs; 0.1.6 fixed them (confirmed).
-  Soft sprites with hard edges (pale blob over Naru, title corners): not rechecked since the fix.
- Six audio clips are refused by FMOD; one harmless `SceneRootRecruiter` error at start.
- Settings: an open dropdown overlaps "ON"; Full Screen and VSync do nothing on a phone.
- Below 60 fps the game slows down instead of skipping (`knowledge/on-the-phone.md`).

## Open questions

- Do PC `.sav` files load unchanged on Android?
- Does revisiting work between two gameplay areas? (pink-scene fix checked only through the title screen)

## How to build and test (private scripts, `<private workspace>/spike/step6/`)

| Script | Does |
| --- | --- |
| `buildall.sh "<level numbers>"` | Converts the game into `../step7/packed` and `scenes` (about 7 min) |
| `push.sh <dir>` | Replaces the test app's data on the phone |
| `apk.sh <tag>` | Builds the app (about 4 min; `converter/Phone/build.sh` first when the converter changed; Unity Hub must be open) |
| `ui.sh "<steps>"`, `pad.py "<steps>"` | Taps launcher buttons by their text; plays with a virtual controller |
| `start.sh "<steps>"`, `act.sh`, `hold.sh`, `tile.py` | Start the game, tap, hold, tile screenshots |
| `focus.sh` | Leave-and-return test: counts `UnityMain` CPU ticks |

The phone is the user's own: ask before using it, check that no call is active and that the game is in front, and install only
the test app. A file `all-abilities` in its files folder unlocks every ability (back up the saves first).

Cleaned up 2026-12-15 (86 GB): the PC project's `Library` (opening it imports everything again, hours), all converted copies in `spike/step*` (`buildall.sh` makes
a new one), the partial exports in `extracted/`, old screenshots and test builds. Anything about the game's files is made again from the Steam copy.

PC reference: smoke test, windowed:
`Unity.exe -projectPath <private workspace>/extracted/project/ExportedProject -executeMethod OriPortSmokeTest.Run -oriSeconds 120 -oriOut <folder> -logFile <log>`

## Blockers

None.
