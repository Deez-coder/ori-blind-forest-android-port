# Testing and working on it

## Pitfalls

### Delete a report before the run that writes it (2026-12-10)

The editor crashed before writing its report, the script printed the previous run's file, and a wrong cause was
documented. Check scripts must remove old output first and treat a missing report as a failure.

### The phone in tests is someone's phone (2026-12-10)

Scripts that tap or take screenshots check for a call and that the game is in front first; a screenshot that caught
something personal is deleted.

### A bug described in the user's words was the bug (2026-12-10)

"A flipped around version of the terrain" was literally the cause, while contrast-boosted screenshots showed nothing. Ask for the
moment it is clearest and take the picture then.

### Docs drift when only the changelog is updated (2026-12-10)

`docs/README.md` still said "Nothing runs yet" and STATUS opened with a three-day-old plan while the game was playable. When a
milestone lands, rewrite STATUS instead of adding lines to it.

### A test that can't fail: the water's test colours (2026-12-11)

A red-to-green pattern on the water looked just like the pink sky behind it, so "no change" meant nothing. A black, blue and green one showed at once
that the water wasn't drawn at all. Before that, the reflection picture being right had pointed away from the real fault: check that the object is
drawn before checking what it shows.

### "The fix doesn't work": the fix wasn't in use (2026-12-11)

A tester ran 0.1.5 without setting the game up again; the launcher said so but also "You can still play without it". Look at `info.txt` ("by an older
version") and at `install.log` before judging a fix in the converter.
