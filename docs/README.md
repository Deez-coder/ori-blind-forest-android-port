# OriPort: Ori and the Blind Forest DE on Android

An Android port built from **your own** Steam copy of *Ori and the Blind Forest: Definitive Edition*. This repository
contains only original code: launcher, touch controls, Android platform layer, mobile shaders, compatibility shims,
patches and the builder. It contains no game code or assets, and never will.

- **Target build:** Steam, Unity 5.3.2, `Assembly-CSharp.dll` SHA-256 `18e70a4c…1d88` (full list in `KNOWLEDGE.md`).
- **State:** playable on a phone as a private test app, (see `STATUS.md`). The conversion also runs on the phone, but
  not yet from an app, so nothing is released (D15).
- **How it will work:** install the APK, give it your own game files, and it converts them on the phone. No PC needed.

## Docs

| File | What |
| --- | --- |
| `STATUS.md` | Where things stand and the next step. Start here. |
| `KNOWLEDGE.md` | Confirmed facts about the game build. |
| `DECISIONS.md` | Architecture choices and the alternatives that were rejected. |
| `PITFALLS.md` | Dead ends and tool problems. |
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
