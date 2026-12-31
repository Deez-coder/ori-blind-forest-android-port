# What's new in each version

Every version given out has its own number, newest first. The number is at the top of the app.

## 1.0.4 (2026-12-31)

- Fixed: on Samsung phones with an Exynos chip and Xclipse graphics (for example Galaxy S22 Exynos, A55, A56, A57) the game closed at "Getting graphics ready", about 14%.
  Setup gave them textures their graphics chip can't read, so the game ran out of memory. Found by a player, thank you!
- **If your phone is affected, the app says so and asks you to set up the game once more**, from the same PC files. Your saves are kept. Everyone else: just
  install it over the old version, no new setup needed.
- Exported logs name the graphics chip, its texture formats and the format the game was set up with.

## 1.0.3 (2026-12-27)

- New: **Fixed joystick** (Controls tab, off by default). The joystick stays in one place instead of appearing wherever your thumb lands.
- A second finger or your palm on the left side no longer makes the joystick jump.
- The app asks for a 60 Hz screen in a second way, for phones that stayed at 120 Hz, which costs battery and heat. Not confirmed on such a phone yet.
- Performance overlay: processor use was wrong (it could show any number). It now shows the share of the whole processor, 100% = all cores busy.
  Also corrected: the frame rate right after starting, "1% low" (now over the last 1000 frames), game code time (now an average), the slowest frame
  after coming back to the game. The temperature says that it is the battery's.
- The log shows how much power the phone uses when it isn't charging.
- The launcher now says that "Keep the speed" (Graphics tab, "When the phone can't keep 60 fps") only works at 30 fps or more. Below that the game
  still slows down.

Just install it over the old version; no new setup needed.

## 1.0.2 (2026-12-15)

Speed, aimed at 60 fps on mid-range phones:

- The touch buttons cost much less: the whole screen of buttons was repainted by the processor at every movement of the stick, so the game slowed
  down while Ori moved. Measured on a Galaxy S24 Ultra: about a fifth of the processor time they took before.
- The game's code runs in a build made for speed instead of small size.
- The app asks Android for a faster processor when a frame takes long (Android 12 and later, on phones that support it; can be switched off).
- New switches in the launcher (Graphics tab, Performance): water reflections and motion blur. The presets use them.
- New: "When the phone can't keep 60 fps": slow down, as the game was made, or keep the speed and skip pictures.
- New: a 30 fps mode at full game speed, as a last resort. No preset turns it on.
- Controls tab: "Buttons react to touch" can be switched off.
- The launcher's preset and resolution buttons no longer break their labels over two lines on an upright phone.
- For the white streaks some players see in places they don't belong: not fixed yet. Pause the game while they are on the screen, then export the
  logs; the log now names every effect on the screen.

Just install it over the old version; no new setup needed.

## 1.0.1 (2026-12-14)

- New **Performance** settings in the launcher (Graphics tab):
  - Presets: High, Balanced, Low, Lowest.
  - Resolution from 100% down to 40% (40% is new; the game's own options list it too).
  - Particles: Full, Reduced or Low, for fewer sparks, dust and glow specks on slower phones.
- They apply the next time the game starts. Your current settings are kept.

Just install it over 1.0.0; no new setup needed.

## 1.0.0 (2026-12-14): the first release

The first public release of Ori BF Port, in early access. Every version before it was a test build.

- Ori and the Blind Forest: Definitive Edition on Android, converted on the phone from your own copy of the game.
- A launcher: setting up the game, graphics options, a performance overlay, controls, saves, and exporting logs for bug reports.
- Customisable touch controls that show the game's own buttons, and game controller support.
- A one-time graphics warm-up at the first start, for fewer drops when entering new areas or starting cutscenes.
- A Credits page in the launcher.

From a test build: just install it over the old one; from 0.1.5 or later no new setup is needed. From before 0.1.5 the game has to be set up again.

## Test builds (before the first release)

### 1.0.4 (test build, 2026-12-14)

- The glowing white specks that pour out of the Ginso Tree's portals no longer keep going in places Ori isn't near (after dying or loading a
  save near a portal, or when its area was left).

From 0.1.5 or later: just install it. From before: the game also has to be set up again (see 0.1.5).

### 1.0.0 (test build, 2026-12-12)

The first release (early access). Installs over every earlier version, including earlier builds that were also called 1.0.0.

- The graphics are made ready once, the first time the game starts after installing: a minute or two, with a progress line. Tap to skip for
  now; it carries on where it was next time. Far fewer drops when entering new areas or starting cutscenes.
- New areas are brought in the way the PC version does it, which keeps the frame rate steadier.
- Sideways from the first frame: no more stretched picture when the game is started with the phone upright.
- The exported logs say much more about slow moments (deaths, checkpoints, areas loading) and give the app's internal build number.

From 0.1.5 or later: just install it. From before: the game also has to be set up again (see 0.1.5).

### 1.0.3 (test build, 2026-12-12)

- The exported logs list every slightly slow frame in the seconds before and after Ori dies, and where the game is looking when it loads an area,
  to find the remaining stutter when dying. The log's info now also gives the app's internal build number.

From 0.1.5 or later: just install it. From before: the game also has to be set up again (see 0.1.5).

### 0.1.12 (test build, 2026-12-12)

- Fewer short drops when entering a new area or starting a cutscene: the first time the game starts, it gets all its graphics ready (a minute or two, with a
  progress line; tap to skip for now). Later starts go straight to the game.
- The exported logs now say what was happening at each long frame.

From 0.1.5 or later: just install it. From before: the game also has to be set up again (see 0.1.5).

### 0.1.11 (test build, 2026-12-12)

- Fixed: starting the game with the phone held upright could leave the picture stretched (the Unity logo showed upright, then turned).
- Rocks and ropes are checked a bit less often, so that check costs less time.
- The exported logs now say what makes slow frames slow, to work on the frame drops.

From 0.1.5 or later: just install it. From before: the game also has to be set up again (see 0.1.5).

### 0.1.10 (test build, 2026-12-11)

- Should fix the rock below the spinning maces in Sunken Glades, also in saves where it's already stuck: a broken hanging vine nearby upset the game's physics, and the save kept it.

From 0.1.5 or later: just install it. From before: the game also has to be set up again (see 0.1.5).

### 0.1.9 (test build, 2026-12-11)

- Broken rocks and enemies are now repaired at once, also ones that were saved broken. This should fix the rock below the spinning maces in Sunken Glades; not proven yet.
- The exported logs say more about rocks that can't be grabbed.

From 0.1.5 or later: just install it. From before: the game also has to be set up again (see 0.1.5).

### 0.1.8 (test build, 2026-12-11)

- Fixed: the Soul Link button did not appear after the first energy cell (since 0.1.6).
- If a rock or an enemy breaks (stuck, gone or shaking), the game may put it back, and the exported logs now say what happened. Not a sure fix yet.

From 0.1.5 or later: just install it. From before: the game also has to be set up again (see 0.1.5).

### 0.1.7 (test build, 2026-12-11)

- Fixed: the game ran in slow motion (about 45 fps) on phones and tablets with a 90 or 144 Hz screen.
- The performance overlay can be moved and made bigger or smaller, and you pick which numbers it shows (Graphics page).
- The Pause and Map buttons sit a bit lower, so they no longer cover the keystones. (Buttons you moved yourself stay where you put them.)
- The exported logs now show the frame rate.

From 0.1.5 or 0.1.6: just install it. From before: the game also has to be set up again (see 0.1.5).

### 0.1.6 (test build, 2026-12-11)

- Fixed: some enemies' death explosions and gibs kept going. (0.1.5's fix was for something else.)
- Fixed: a button that did nothing at the end of the prologue.
- The joystick stays where you put your thumb down, instead of following it around the screen.
- New: "Set up the game again" stays on the app's Game page, also when the game is up to date.

From 0.1.5: just install it. The first Play takes a few seconds longer. From before: the game also has to be set up again (see 0.1.5).

### 0.1.5 (test build, 2026-12-11)

- Fixed: water surfaces were missing everywhere, and so were their reflections. Lava and a few effects had the same fault.
- Fixed, not tried in the game yet: shots had a plain white trail, sometimes a long white beam (shooting plants).
- Fixed, not tried in the game yet: some enemies' death explosion played over and over.
- Phones that can't read the PC's picture format (they ran out of memory and the game closed): setup now converts the
  pictures for them. Not tried on such a phone yet. Other phones keep the original pictures.
- Push blocks are moved by the game itself again: the fault 0.1.4 worked around was gone with a new save.

**The game has to be set up again for this, from the same PC files** (the app asks). Saves are kept.

### 0.1.4 (test build, 2026-12-11)

- Push blocks: Ori now moves them in a different way, to stop them falling through the ground when grabbed.
- New: export and import saves, on the app's Game page.
- The exported logs now cover the last five times the game was started.

From 0.1.2 or 0.1.3: just install it. From 0.1.0: the game also has to be set up again (see 0.1.2).

### 0.1.3 (test build, 2026-12-10)

- Fixed: with touch controls, the button to pick up Sein was missing, so the game couldn't go on.
- New: "Show every button" (Controls page, off at first) shows all the touch buttons, also for abilities Ori doesn't have yet.

From 0.1.2: just install it. From 0.1.0: the game also has to be set up again (see 0.1.2).

### 0.1.2 (test build, 2026-12-10)

- Fixed: jagged, pixelated edges on props and ground, and props that were hidden or clipped into each other.
- Fixed: floating logs that were missing, which made the first lake impassable. Hanging platforms and vines had the same fault.
- The exported logs now show memory use and crash reports.

**The game has to be set up again for this, from the same PC files** (the app asks). Saves are kept.

(0.1.1 was never given out.)

### 0.1.0 (test build, 2026-12-10)

The first version for testers: setup on the phone from your own copy of the game, touch controls, controllers,
performance overlay.
