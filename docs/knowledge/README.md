# Knowledge: Ori and the Blind Forest: Definitive Edition (Steam, Windows)

One file per topic, each with its own pitfalls (what went wrong and what fixed it).

Confirmed facts about this target. Every fact names the build it applies to and how it was confirmed.
Unconfirmed items carry `?`. General Unity/Android facts live in the shared knowledge base
(`<shared knowledge base>`), listed at the bottom.

| File | Read it for |
|---|---|
| [the-game.md](the-game.md) | What the original is: build hashes, engine, code, what has to be replaced, how scenes stream |
| [steam-saves-video.md](steam-saves-video.md) | Saves, Steam calls, videos, checks for the platform |
| [input-and-touch.md](input-and-touch.md) | Buttons, controllers, the touch controls, icons in prompts |
| [on-the-phone.md](on-the-phone.md) | Speed, slow motion, freezes, what the first runs showed |
| [shaders.md](shaders.md) | Translating shaders: something invisible or upside down; water, trails |
| [rendering.md](rendering.md) | Something looks wrong: draw order, light, the screen copy, faded materials |
| [particles.md](particles.md) | Effects, legacy particles, the stand-ins for what Unity removed |
| [audio.md](audio.md) | Missing or wrong sound, music |
| [converter.md](converter.md) | Writing the bundles, patching the code, running it on the phone |
| [unity-editor.md](unity-editor.md) | Builds that fail or hang, imports, licences, what the export got wrong |
| [tools-and-setup.md](tools-and-setup.md) | Tools that won't install or run |
| [working-on-it.md](working-on-it.md) | Before testing on a phone, judging a fix or writing docs |

## Adding to it

Put a fact or a pitfall in its topic's file, with the date and how it was confirmed. New topic, new file and a row above. Split a file that covers two
topics. The system is explained in the knowledge base's README.

## Shared knowledge-base topics used

- `unity/README.md` (its guides, and `godot/phone-performance.md` for engine-independent phone measuring)
- `tools/ilspycmd.md`
- `tools/assetripper-headless.md`
