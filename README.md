# Ori BF Port: Ori and the Blind Forest: Definitive Edition on Android

An unofficial Android port of *Ori and the Blind Forest: Definitive Edition*, built from **your own copy** of the game.

This repository contains only original code: the launcher, touch controls, controller support, the Android platform
layer, compatibility code for the parts of the old Unity engine the game used, mobile shader translation, and the
converter that turns your game files into something a phone can run. **It contains no game code, art, sound or other
game content, and the app ships none.** You need to own the game (the Steam version) to use it.

> **Early access.** Version 1.0.0 was the first public release; what changed since is in [release/CHANGES.md](release/CHANGES.md). It is playable from start to finish on the phones it was
> tested on, but expect rough edges. Bug reports with the app's exported logs are very welcome.

## What it does

- Runs the PC game's own code and content on Android (arm64), converted on the phone itself from your game files.
  No PC is needed after you have copied the game to the phone.
- A launcher: set up the game, performance options (presets, resolution from 100% down to 40%, particles, water reflections,
  motion blur), a performance overlay, controls, and an "export logs" button for bug reports.
- Customisable touch controls that show the game's own buttons, plus game controller support.
- Steam Cloud save sync (Steam tab): sign in with the Steam app's QR code — no password — and your saves follow
  your account between the PC and the phone. See [steam/README.md](steam/README.md).
- Aims at 60 fps, with frame pacing for 90 and 120 Hz screens (144 Hz untested); the game's logic always runs at its
  original 60 steps a second. Mid-range phones may stay below 60 in busy places: try the Low or Lowest preset. A 30 fps mode at full game speed
  is there as a last resort.
- A one-time graphics warm-up at first start, so new areas and cutscenes don't stutter.

## Requirements

- An arm64 Android phone or tablet, Android 8.0 or newer, OpenGL ES 3.0. 4 GB of RAM or more is recommended.
- About 5 GB of free space while setting up (less afterwards).
- Your own Steam copy of *Ori and the Blind Forest: Definitive Edition* (the `oriDE_Data` folder from your PC install).

## Installing

1. Download `Ori-BF-Port-<version>.apk` from the Releases page and install it (allow installing from unknown sources).
2. Copy your game folder (`Ori DE`, containing `oriDE_Data`) from your PC to the phone.
3. Open Ori BF Port, choose **Set up the game**, and pick the copied folder. The conversion runs on the phone and takes a
   while; your saves are kept in the app's own folder.
4. Press **Play**. The first start prepares the graphics once (a minute or two, with a progress line).

Updating: install the new APK over the old one. From 0.1.5 onwards no new setup is needed unless the release notes say so.

## Reporting bugs

In the launcher, use **Export logs** and attach the zip to an issue, with what happened and where in the game.
The logs contain your phone's model and the app's own messages, no personal data.

## Repository layout

| Folder | What is in it |
| --- | --- |
| `unity/Assets/OriPort/` | The app's code: Android launcher and activities (Java), the platform layer, touch controls, the game glue, and compatibility stand-ins for removed Unity components. |
| `converter/` | The converter: reads the game's Unity 5 files and writes Unity 2022 bundles, translates the game's Direct3D shaders to GLSL ES, patches the game's code for the new engine. Runs on the phone (.NET 8 NativeAOT) and on a PC. See `converter/README.md`. |
| `steam/` | The Steam Cloud save sync: the native CM code (from TboiDroid Duo), the JNI glue and the build script. See `steam/README.md`. |
| `builder/` | The PC pipeline used during development. |
| `ui-kits/` | The launcher and touch-control UI kits this app's look is based on. |
| `docs/` | Status, decisions, a changelog and what we learned about the game and the engine. Start at `docs/STATUS.md`. |
| `release/` | Version numbers and the release notes (`release/CHANGES.md`). |

## Building from source

The app is a Unity 2022.3.62f3 project using [HybridCLR](https://github.com/focus-creative-games/hybridclr) v9.1.0 to run
the game's own (converted) code. The converter needs the .NET 8 SDK with NativeAOT and the Android NDK for the phone build.
`docs/guides/setup.md` describes the development setup.

Honest note: parts of the APK build are still driven by helper scripts that live outside this repository (they point at
local folders), so building the APK from this repository alone is not yet a one-step process. Making that reproducible
is on the list (`docs/BACKLOG.md`).

## Credits

- **Port:** [Deez-coder](https://github.com/Deez-coder)
- **Engineering:** Claude, an AI model by [Anthropic](https://www.anthropic.com), wrote much of the port's code with Deez-coder.
- **Testers:** a big thank you to everyone who tested the early builds, played through the bugs and sent their logs. This port is better because of you.

### Third-party code

- [HybridCLR](https://github.com/focus-creative-games/hybridclr) (MIT), used through Unity's package manager.
- [AssetsTools.NET](https://github.com/nesrak1/AssetsTools.NET) (MIT) and [Mono.Cecil](https://github.com/jbevain/cecil) (MIT), NuGet packages of the converter.
- The launcher and touch-control UI kits come from *SMO Android Port* (GPL-3.0-or-later).
- The Steam Cloud sync is based on **TboiDroid Duo** by [espi0207](https://github.com/espi0207/tboidroid-duo)
  (GPL-3.0-only), which took its Steam code from [erofey88's isaac-switch-native](https://github.com/erofey88/isaac-switch-native)
  (GPL-3.0). Modified here for this port: class names, log lines, no achievements, and the save logic is new.
  Attribution and the licence notes are in [steam/README.md](steam/README.md).
- Built with Unity; Unity is a trademark of Unity Technologies.

## Legal

Ori BF Port is a fan project. It is not affiliated with, endorsed or sponsored by Moon Studios, Xbox Game Studios or
Microsoft. *Ori and the Blind Forest* and all related names, art and content belong to their owners. This project
distributes no game files; please buy the game.

## Licence

Ori BF Port's own code is licensed under the GNU General Public License v3.0 or later. See [LICENSE](LICENSE).

## Server

if your interested in following my ports, please join my server (https://discord.gg/mPpBUskh8d) and the V alpha server (https://discord.gg/SjUrKYhWjc) :D
