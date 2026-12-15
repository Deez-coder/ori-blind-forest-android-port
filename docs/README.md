# Ori BF Port (OriPort): Ori and the Blind Forest DE on Android

An Android port built from **your own** Steam copy of *Ori and the Blind Forest: Definitive Edition*. This repository
contains only original code: launcher, touch controls, Android platform layer, mobile shaders, compatibility shims,
patches and the builder. It contains no game code or assets, and never will.

- **Target build:** Steam, Unity 5.3.2, `Assembly-CSharp.dll` SHA-256 `18e70a4c…1d88` (full list in `knowledge/the-game.md`).
- **State:** released publicly as **Ori BF Port** (early access; 1.0.0 on 2026-12-14, newest 1.0.2 on 2026-12-15): playable on phones, conversion included (D15). Source and releases: https://github.com/Deez-coder/ori-blind-forest-android-port (see `STATUS.md`).
- **How it will work:** install the APK, give it your own game files, and it converts them on the phone. No PC needed.

## Docs

| File | What |
| --- | --- |
| `STATUS.md` | Where things stand and the next step. Start here. |
| `knowledge/` | What we know about the game and the port, one file per topic, each with its pitfalls. Start at its `README.md`. |
| `DECISIONS.md` | Architecture choices and the alternatives that were rejected. |
| `CHANGELOG.md` | Dated changes. |
| `BACKLOG.md` | Features for later. |
| `guides/setup.md` | Setting up a development PC. |
| `research/no-pc-build.md` | Research behind building on the phone. |
| `../converter/README.md` | The converter, step by step. |
| `../builder/README.md` | The PC pipeline (development reference). |

General Unity/Android porting knowledge goes to the shared knowledge base: `<shared knowledge base>`.

## Private workspace (never commit)

`<private workspace>\`: `decomp/` (ILSpy output), `extracted/` (AssetRipper project), `tools/`, `notes/RELOG.md`.

## Licence

GPL-3.0-or-later (the UI kits are GPL-3.0-or-later).
