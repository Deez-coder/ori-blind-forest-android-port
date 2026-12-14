# Status (resume here)

**Updated:** 2026-12-11

## Goal

A shareable Android port of Ori and the Blind Forest: Definitive Edition: launcher, customizable touch controls,
graphics options, good on low-end and high-end phones. **Players must be able to build it on the phone, with no PC**
(D15, a release condition). Only our own code is published.

## Where it stands

| Part | State |
| --- | --- |
| Converter (`converter/`) | Runs **in the app, on the phone** (D15 met on the S24 Ultra: about 9-13 minutes, 751 MB of memory, resumable, optional delete-as-you-go). |
| App (`converter/HybridClrSpike/`, `com.oriport.ori`, app name Ori BF Port, 1.0.0 = first public release, version code 23) | Launcher, setup and game in one 38 MB APK without game files. Title, menus, prologue and Sunken Glades play at about 60 fps. Most other areas have never been played. |
| Touch controls | One button per ability, stick that appears where the thumb lands, layout editor; touch icons in the game's prompts (2026-12-10). |
| Controllers | Work (virtual Xbox pad); a real one, the triggers and vibration untested. |
| Launcher (`unity/Assets/OriPort/Android`) | Setup with the folder picker, Play, performance overlay, touch and vibration settings, log export. |
| PC pipeline (`builder/`) | Development reference only: rebuilds the game as a Unity project to compare against. |

## Resume here

1. User tests left: Bash aiming, skill tree, saving a button layout, screen lock and phone calls during play.
2. The user's testers: `release/Ori-BF-Port-1.0.0.apk` (S24 Ultra: water confirmed, title and Sunken Glades play; trails and ETC2 setup wait for testers) and `release/TESTERS.md`. Testers have it since 2026-12-10. **Rule: every
   update is numbered** (D25): `release/release.sh <version>`.
3. Fix what they report; more areas.
4. 0.1.7 was tried on the S24 Ultra: overlay settings, its editor and live changes, Pause and Map, speed lines and the 60 Hz request all work. Waiting: a 144 Hz device. 0.1.6 is out (gibs, prologue button, joystick and code update confirmed by the user). Not looked at yet: running "Set up the game again" from the new card.

## Left before a release

- Setup on a phone with little memory; memory cards; replacing or clearing Unity's DLLs in the kit (licence); NU1903 advisory (D20).
- Confirm ETC2 setup (0.1.5) on a phone without DXT: setup time, memory, pictures. Slower phones.
- The Theater videos (not converted). A real controller.
- A clean-install test from scratch.

## Known problems

- Two game shaders and a few engine ones don't translate (7 of 3,846; list in converter/README step 7).
- Jagged, invisible or clipping props: missing sorting layers, fixed in 0.1.2 (confirmed by a tester). Missing logs on the first lake: lost joint links, the same.
- Crash after the prologue on a Huawei ANG-LX1 (Mali): very likely out of memory (4.9 GB; no DXT support, so textures are unpacked). 0.1.5 converts them to ETC2 at setup; not confirmed on such a phone. **The 2026-12-11 13:09 log of 0.1.5 is not a test of it:** the game there was still the old setup (info.txt "by an older version", install.log identical to before), 4.8 GB again. Waiting for a new setup.
- Short drops on new areas and cutscenes (tester C, tester D, 0.1.11): 1.0.0 compiles all ~3,700 shared shaders once at first start (64 s on the S24 Ultra, verified, cache kept). Next: tester D's/tester C's "stall" lines in the Kuro cutscene.
- Released as early access: 1.0.0 (code 21). Known: one ~50 ms frame at each checkpoint restore; first visits to an area may hitch once (shaders inside scene bundles); the Sunken Glades intro scenes reload ~4 s after each restore (the 1.0.0 log lines show the camera target). Later: warm scene-bundle shaders too, stop the needless intro reload.
- Public source: https://github.com/Deez-coder/ori-blind-forest-android-port (2026-12-14). Before any push: no private absolute paths
  (write `<private workspace>`), no tester nicknames (tester A-D, device models are fine), no personal email (the repo's git identity is the
  GitHub no-reply address), no game content. Only the `v1.0.0` tag exists; the owner publishes GitHub releases.
- Ginso portal specks pouring away from portals (tester A, 1.0.0): 1.0.4 drops stale anticipation effects. Waiting for a tester; look for "anticipation effect ... dropped" lines.
- Frame drops (tester A, 0.1.10): 52-60 fps in busy areas, phone thermally throttled; 0.1.11 logs CPU vs GPU time. Next: read those lines, then only quality-neutral fixes first (user).
- Stretched picture after starting with the phone upright: fixed in 0.1.11, confirmed by the user (2026-12-12).
- Rock that sticks and shakes (tester A, 0.1.7): always the one below the maces; fixed in 0.1.10 (tester); a broken vine kept in the save. What breaks the vine first is unknown (`knowledge/the-game.md`).
- Soul Link after the first energy cell: fixed in 0.1.8, waiting for tester A.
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

PC reference: smoke test, windowed:
`Unity.exe -projectPath <private workspace>/extracted/project/ExportedProject -executeMethod OriPortSmokeTest.Run -oriSeconds 120 -oriOut <folder> -logFile <log>`

## Blockers

None.
