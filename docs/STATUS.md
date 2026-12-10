# Status (resume here)

**Updated:** 2026-12-10

## Goal

A shareable Android port of Ori and the Blind Forest: Definitive Edition: launcher, customizable touch controls,
graphics options, good on low-end and high-end phones. **Players must be able to build it on the phone, with no PC**
(D15, a release condition). Only our own code is published.

## Where it stands

| Part | State |
| --- | --- |
| Converter (`converter/`) | Runs **in the app, on the phone** (D15 met on the S24 Ultra: about 9-13 minutes, 751 MB of memory, resumable, optional delete-as-you-go). |
| App (`converter/HybridClrSpike/`, still package `com.oriport.gamedlltest`) | Launcher, setup and game in one 38 MB APK without game files. Title, menus, prologue and Sunken Glades play at about 60 fps. Most other areas have never been played. |
| Touch controls | One button per ability, floating stick, layout editor; touch icons in the game's prompts (2026-12-10). |
| Controllers | Work (virtual Xbox pad); a real one, the triggers and vibration untested. |
| Launcher (`unity/Assets/OriPort/Android`) | Setup, Play, FPS counter, touch and vibration settings, log export. Folder picker untested beyond its permission screen. |
| PC pipeline (`builder/`) | Development reference only: rebuilds the game as a Unity project to compare against. |

## Resume here

1. User tests left: Bash aiming, skill tree, saving a button layout, screen lock and phone calls during play.
2. The folder picker: needs the user to allow "All files access" on the phone. The converted game is set aside there as `files/game.ok`
   (rename to `game` afterwards); the PC game files are in `Download/Ori`.
3. Then: the user's testers; more areas.

## Left before a release

- Before testers: final app ID, name, icon (still Unity's) and signing key (changing it later means reinstalling); a short how-to.
- Setup on a phone with little memory; memory cards; replacing or clearing Unity's DLLs in the kit (licence); NU1903 advisory (D20).
- Textures to ASTC for phones without DXT support (Unity unpacks them: far more memory); slower phones.
- The Theater videos (not converted). A real controller.
- A clean-install test from scratch.

## Known problems

- Two game shaders and a few engine ones don't translate (7 of 3,846; list in converter/README step 7).
- Blocky steps along foreground ground edges, cause unknown (not the flipped screen copy: still there after that fix). The user
  is fine with them. Soft sprites with hard edges (pale blob over Naru, title corners): not rechecked since the fix.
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
