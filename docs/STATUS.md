# Status (resume here)

**Updated:** 2026-12-10

## Goal

A shareable Android port of Ori and the Blind Forest: Definitive Edition: launcher, customizable touch controls,
graphics options, good on low-end and high-end phones. **Players must be able to build it on the phone, with no PC**
(D15, a release condition). Only our own code is published.

## Where it stands

| Part | State |
| --- | --- |
| Converter (`converter/`) | Converts the whole game **on the phone** with `install` (517 s on the S24 Ultra, 733 MB of memory, optional delete-as-you-go: D21), started from adb. Not yet started from an app (D15, the release blocker). |
| Test app (`converter/HybridClrSpike/`, package `com.oriport.gamedlltest`) | Plays on the Galaxy S24 Ultra from converted data: title, menus, prologue, Sunken Glades, about 60 fps, 1.20 GB of memory there. Most other areas have never been played. |
| Touch controls | One button per ability, floating stick, layout editor; touch icons in the game's prompts (2026-12-10). |
| Launcher (`unity/Assets/OriPort/Android`) | Written and used in the older PC-built app. Not in the test app, and it can't start a conversion yet. |
| PC pipeline (`builder/`) | Development reference only: rebuilds the game as a Unity project to compare against. |

## Resume here

1. User tests left: Bash aiming, skill tree, saving a button layout, screen lock and phone calls during play.
2. Then: more areas, more memory, and the converter started from the app (D15, D20).

## Left before a release

- **Converter in the app** (D20, next): start the native program from the app; import of the player's files; progress screen.
  Untested: `install` on a phone with little memory (`--jobs 1`), keeping the originals on the phone, and the game running from
  `install`'s own files. Replace Unity's DLLs among the inputs. Textures to ASTC for phones without DXT; the videos.
- Launcher in the same app, gamepads (the test app lacks the Input System package), slower phones.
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
| `app.sh <tag>` | Patches the game DLLs, builds the glue DLL and the test APK (about 4 min; Unity Hub must be open) |
| `start.sh "<steps>"`, `act.sh`, `hold.sh`, `tile.py` | Start the game, tap, hold, tile screenshots |
| `focus.sh` | Leave-and-return test: counts `UnityMain` CPU ticks |

The phone is the user's own: ask before using it, check that no call is active and that the game is in front, and install only
the test app. A file `all-abilities` in its files folder unlocks every ability (back up the saves first).

PC reference: smoke test, windowed:
`Unity.exe -projectPath <private workspace>/extracted/project/ExportedProject -executeMethod OriPortSmokeTest.Run -oriSeconds 120 -oriOut <folder> -logFile <log>`

## Blockers

None.
