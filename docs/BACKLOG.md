# Backlog

Ideas and requests for later. The release blocker (building on the phone) is in `STATUS.md`, not here.

## Custom touch buttons (user request, 2026-12-07)

**Mostly done 2026-12-10** (ability buttons, context buttons, layout editor). Left: choosing actions, presets.

Touch buttons defined by **game action** instead of mirroring an Xbox pad. Ideas to explore:

- Buttons labelled and drawn for Ori's actions (Jump, Bash, Spirit Flame, Charge Flame, Glide/Grab, Charge Jump,
  Map, Ability menu) instead of A/B/X/Y/LT/RT.
- The player adds, removes, places and resizes buttons, and picks which action each one does (several buttons
  may share an action; a button may do two actions).
- Optional helpers: hold-to-toggle (e.g. glide without holding), context buttons that only show when usable
  (Bash near a target, Grab near a wall), combined Jump+Glide.
- Presets: "Simple", "Full", the player's own; saved in controls.ini like today's layout.

Where it fits: the overlay already sends a button bitmask to `OriPortVirtualPad`. Action buttons can stay on that
path (each action maps to the game's pad button), or go straight to the game's actions (`Core.Input.*`) for
toggles and context buttons. The layout editor from the touch kit is the base for the editing screen.

## Other later items

- Local achievements in the launcher (Steam ones are offline on Android, D9).
- Launcher navigable with a gamepad/d-pad (check KitActivity focus handling).
- Save import/export between PC and phone (PC `.sav` compatibility still to test).

## Build without a PC (user asked, 2026-12-08)

**Now the main line (D15), no longer backlog:** route 1 below. Kept for the reasoning.

Players without a PC can't run the builder (AssetRipper and the D3D shader compiler are Windows tools; the Unity
Editor doesn't run on Android). Possible later routes, in order of preference:
1. **On-phone converter:** a shareable APK with only OriPort code (extends D2b). Game code loaded at runtime via
   HybridCLR with the patch rules applied on the device (Mono.Cecil); assets re-serialized from the Unity 5.3
   files into Unity 2022 bundles (needs our own writer, e.g. on AssetsTools.NET: the big unknown); textures
   re-compressed to ASTC on the phone; shaders: only workable once the game uses OriPort's own mobile shaders,
   shipped pre-built (after the mobile shader rewrite). Months of work, high risk.
2. **Build in the player's own cloud account** (GitHub Actions / GameCI): upload their files, download the APK.
   Legal (their account, their copy) but needs a Unity licence in CI and an ~11 GB upload; fragile.
Never: building for someone else and sharing the result (that distributes the game).
Revisit after milestone 1 and the mobile shader rewrite. Research and the deciding spike: `docs/research/no-pc-build.md`.

## Reproducible APK build from the repository (2026-12-14)

`release/release.sh` calls `apk.sh` and the HybridCLR test project from the private workspace. Move the build scripts (with no local paths)
into the repository so anyone can build the APK from a clone, and document it in the root README.

- The APK contains the build folder's path (45 times in `libil2cpp.so`, once in `OriPort.Compat.dll`), in every version so far. Add `-ffile-prefix-map` to the C++ flags and
  `PathMap` to the .NET project, then search the APK for the Windows user name before a release.
