# OriPort: Ori and the Blind Forest DE on Android

An Android port built from **your own** Steam copy of *Ori and the Blind Forest: Definitive Edition*. This repository
contains only original code: launcher, touch controls, Android platform layer, mobile shaders, compatibility shims,
patches and the builder. It contains no game code or assets, and never will.

- **Target build:** Steam, Unity 5.3.2, `Assembly-CSharp.dll` SHA-256 `18e70a4c…1d88` (full list in `KNOWLEDGE.md`).
- **State:** reverse-engineering and architecture (see `STATUS.md`). Nothing runs yet.
- **How it will work:** run the builder on your PC → it makes a personal APK + a data pack from your install →
  install the APK, import the data pack in the launcher, play.

## Docs

| File | What |
| --- | --- |
| `STATUS.md` | Where things stand and the next step. Start here. |
| `KNOWLEDGE.md` | Confirmed facts about the game build. |
| `DECISIONS.md` | Architecture choices and the alternatives that were rejected. |
| `PITFALLS.md` | Dead ends and tool problems. |
| `CHANGELOG.md` | Dated changes. |
| `BACKLOG.md` | Features for after the port is playable (custom touch buttons, ...). |

General Unity/Android porting knowledge goes to the shared knowledge base: `<shared knowledge base>`.

## Private workspace (never commit)

`<private workspace>\`: `decomp/` (ILSpy output), `extracted/` (AssetRipper project), `tools/`, `notes/RELOG.md`.

## Licence

GPL-3.0-or-later (the UI kits are GPL-3.0-or-later).
