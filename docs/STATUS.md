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
| App (`converter/HybridClrSpike/`, `com.oriport.ori`, 0.1.0) | Launcher, setup and game in one 38 MB APK without game files. Title, menus, prologue and Sunken Glades play at about 60 fps. Most other areas have never been played. |
| Touch controls | One button per ability, floating stick, layout editor; touch icons in the game's prompts (2026-12-10). |
| Controllers | Work (virtual Xbox pad); a real one, the triggers and vibration untested. |
| Launcher (`unity/Assets/OriPort/Android`) | Setup with the folder picker, Play, performance overlay, touch and vibration settings, log export. |
| PC pipeline (`builder/`) | Development reference only: rebuilds the game as a Unity project to compare against. |

## Resume here

1. User tests left: Bash aiming, skill tree, saving a button layout, screen lock and phone calls during play.
2. The user's testers: `release/OriPort-0.1.4.apk (not tested on a phone yet; the push block fix is a workaround)` and `release/TESTERS.md`. Testers have it since 2026-12-10. **Rule: every
   update is numbered** (D25): `release/release.sh <version>`.
3. Fix what they report; more areas.

## Left before a release

- Setup on a phone with little memory; memory cards; replacing or clearing Unity's DLLs in the kit (licence); NU1903 advisory (D20).
- Textures to ASTC for phones without DXT support (Unity unpacks them: far more memory); slower phones.
- The Theater videos (not converted). A real controller.
- A clean-install test from scratch.

## Known problems

- Two game shaders and a few engine ones don't translate (7 of 3,846; list in converter/README step 7).
- Jagged, invisible or clipping props: missing sorting layers, fixed in 0.1.2 (confirmed by a tester). Missing logs on the first lake: lost joint links, the same.
- Crash after the prologue on a Huawei ANG-LX1 (Mali): very likely out of memory (4.9 GB; no DXT support, so textures are unpacked). **Next: ASTC or ETC2 at setup on such phones.**
- Push blocks fell through the ground when grabbed: cause unknown, worked around in 0.1.4 (PITFALLS).
-  Soft sprites with hard edges (pale blob over Naru, title corners): not rechecked since the fix.
- Six audio clips are refused by FMOD; one harmless `SceneRootRecruiter` error at start.
- Settings: an open dropdown overlaps "ON"; Full Screen and VSync do nothing on a phone.
- Below 60 fps the game slows down instead of skipping (KNOWLEDGE "Frame timing").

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
