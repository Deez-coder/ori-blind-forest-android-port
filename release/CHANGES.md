# What's new in each version

Every version given out has its own number, newest first. The number is at the top of the app.

## 1.0.3 (2026-12-12)

- The exported logs list every slightly slow frame in the seconds before and after Ori dies, and where the game is looking when it loads an area,
  to find the remaining stutter when dying. The log's info now also gives the app's internal build number.

From 0.1.5 or later: just install it. From before: the game also has to be set up again (see 0.1.5).

## 1.0.0 (2026-12-12)

The first release. (Replaces the earlier test builds called 1.0.0; it installs over them and over 1.0.1 and 1.0.2.)

- No more stutter when running or falling into a new area, for example just before dying on spikes: the game brought new areas in much more
  eagerly than on the PC, taking up to 50 ms of a frame. It now does it the PC's way.
- The graphics warm-up covers the whole game. It runs once, the first time the game starts after this update: a minute or two, with a progress
  line. Tap to skip for now; it carries on where it was next time.
- The exported logs say when Ori dies, when the game goes back to a checkpoint, and what each slow frame came after.

From 0.1.5 or later: just install it. From before: the game also has to be set up again (see 0.1.5).

## 1.0.2 (2026-12-12)

- The exported logs say more about the short stutter after dying: every frame over 40 ms in the 10 seconds after it, and whether the engine's memory
  cleanup ran in that frame.

From 0.1.5 or later: just install it. From before: the game also has to be set up again (see 0.1.5).

## 1.0.1 (2026-12-12)

- The exported logs now say when Ori dies and when the game goes back to the last checkpoint, and slow frames say how long after that they came
  (to find the stutter when dying). The graphics warm-up no longer fills up the log.

From 0.1.5 or later: just install it. From before: the game also has to be set up again (see 0.1.5).

## 0.1.12 (2026-12-12)

- Fewer short drops when entering a new area or starting a cutscene: the first time the game starts, it gets all its graphics ready (a minute or two, with a
  progress line; tap to skip for now). Later starts go straight to the game.
- The exported logs now say what was happening at each long frame.

From 0.1.5 or later: just install it. From before: the game also has to be set up again (see 0.1.5).

## 0.1.11 (2026-12-12)

- Fixed: starting the game with the phone held upright could leave the picture stretched (the Unity logo showed upright, then turned).
- Rocks and ropes are checked a bit less often, so that check costs less time.
- The exported logs now say what makes slow frames slow, to work on the frame drops.

From 0.1.5 or later: just install it. From before: the game also has to be set up again (see 0.1.5).

## 0.1.10 (2026-12-11)

- Should fix the rock below the spinning maces in Sunken Glades, also in saves where it's already stuck: a broken hanging vine nearby upset the game's physics, and the save kept it.

From 0.1.5 or later: just install it. From before: the game also has to be set up again (see 0.1.5).

## 0.1.9 (2026-12-11)

- Broken rocks and enemies are now repaired at once, also ones that were saved broken. This should fix the rock below the spinning maces in Sunken Glades; not proven yet.
- The exported logs say more about rocks that can't be grabbed.

From 0.1.5 or later: just install it. From before: the game also has to be set up again (see 0.1.5).

## 0.1.8 (2026-12-11)

- Fixed: the Soul Link button did not appear after the first energy cell (since 0.1.6).
- If a rock or an enemy breaks (stuck, gone or shaking), the game may put it back, and the exported logs now say what happened. Not a sure fix yet.

From 0.1.5 or later: just install it. From before: the game also has to be set up again (see 0.1.5).

## 0.1.7 (2026-12-11)

- Fixed: the game ran in slow motion (about 45 fps) on phones and tablets with a 90 or 144 Hz screen.
- The performance overlay can be moved and made bigger or smaller, and you pick which numbers it shows (Graphics page).
- The Pause and Map buttons sit a bit lower, so they no longer cover the keystones. (Buttons you moved yourself stay where you put them.)
- The exported logs now show the frame rate.

From 0.1.5 or 0.1.6: just install it. From before: the game also has to be set up again (see 0.1.5).

## 0.1.6 (2026-12-11)

- Fixed: some enemies' death explosions and gibs kept going. (0.1.5's fix was for something else.)
- Fixed: a button that did nothing at the end of the prologue.
- The joystick stays where you put your thumb down, instead of following it around the screen.
- New: "Set up the game again" stays on the app's Game page, also when the game is up to date.

From 0.1.5: just install it. The first Play takes a few seconds longer. From before: the game also has to be set up again (see 0.1.5).

## 0.1.5 (2026-12-11)

- Fixed: water surfaces were missing everywhere, and so were their reflections. Lava and a few effects had the same fault.
- Fixed, not tried in the game yet: shots had a plain white trail, sometimes a long white beam (shooting plants).
- Fixed, not tried in the game yet: some enemies' death explosion played over and over.
- Phones that can't read the PC's picture format (they ran out of memory and the game closed): setup now converts the
  pictures for them. Not tried on such a phone yet. Other phones keep the original pictures.
- Push blocks are moved by the game itself again: the fault 0.1.4 worked around was gone with a new save.

**The game has to be set up again for this, from the same PC files** (the app asks). Saves are kept.

## 0.1.4 (2026-12-11)

- Push blocks: Ori now moves them in a different way, to stop them falling through the ground when grabbed.
- New: export and import saves, on the app's Game page.
- The exported logs now cover the last five times the game was started.

From 0.1.2 or 0.1.3: just install it. From 0.1.0: the game also has to be set up again (see 0.1.2).

## 0.1.3 (2026-12-10)

- Fixed: with touch controls, the button to pick up Sein was missing, so the game couldn't go on.
- New: "Show every button" (Controls page, off at first) shows all the touch buttons, also for abilities Ori doesn't have yet.

From 0.1.2: just install it. From 0.1.0: the game also has to be set up again (see 0.1.2).

## 0.1.2 (2026-12-10)

- Fixed: jagged, pixelated edges on props and ground, and props that were hidden or clipped into each other.
- Fixed: floating logs that were missing, which made the first lake impassable. Hanging platforms and vines had the same fault.
- The exported logs now show memory use and crash reports.

**The game has to be set up again for this, from the same PC files** (the app asks). Saves are kept.

(0.1.1 was never given out.)

## 0.1.0 (2026-12-10)

The first version for testers: setup on the phone from your own copy of the game, touch controls, controllers,
performance overlay.
