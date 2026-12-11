# OriPort 0.1.6: guide for testers

OriPort runs **Ori and the Blind Forest: Definitive Edition** on Android, from your own PC copy. The app contains no
game files.

**This is an early test.** Only the start of the game has been played so far. Expect bugs, and please report them.

## What you need

- The game on PC. Only the **Steam** version has been tested.
- An Android phone: Android 8 or newer, 64-bit. At least 4 GB of memory is a guess; trying less is useful too.
- **About 12 GB** of free space with "Delete the game files as it goes" on, or **17 GB** with it off. Afterwards the game
  takes about 3.5 GB.

## Setting it up

1. **On your PC,** in Steam: right-click the game, then Manage > Browse local files. You need the folder **`oriDE_Data`** (about 11 GB).
2. **Copy that folder to your phone** with a USB cable, into a new folder: `Download/Ori`.
3. **Install `OriPort-0.1.6.apk`** on the phone. Android asks whether to allow apps from this source: allow it.
4. Open OriPort and tap **Choose the game folder**. Open `Download`, then `Ori`, tap **Use this folder**, then **Allow**.
   (Android doesn't allow choosing `Download` itself.)
5. Tap **Set up the game**. It takes about 10 minutes on a fast phone and longer on others, above all on phones that need the pictures converted (many Huawei, MediaTek and Pixel phones). Plug the phone in: it gets
   warm. You can use other apps meanwhile. If it stops, tap **Carry on**.
6. Tap **Play**.

When it says "ready", you can delete `Download/Ori`. **If you have the space, keep it for now:** some updates need the game to be set
up again, and then you don't have to copy it again. For the same reason, leave "Delete the game files as it goes" off.

### Updating from an older version

Install 0.1.6 over it. From 0.1.5, that is all. From anything older, set up the game again when the app asks: it needs the PC files once more. Your saves are kept.

## Playing

- **Touch:** buttons appear as Ori learns abilities. Hold **Pause** for a second to move or resize them.
- **Controller:** connect it by Bluetooth or USB; the touch buttons hide.
- **Too slow?** Lower the resolution in the game's own options (Help & Options). Below 60 fps the game runs in slow motion.
- **Saves:** export or import them on the app's Game page.
- **Performance overlay:** in the app, Graphics > Performance overlay. Pick what it shows there, and move or resize it.

## Please try

- Playing as far as you can. **Anywhere you get stuck, crash, or see something broken is the most useful thing to know.**
- A controller, if you have one: every button, the triggers and vibration.
- Locking the screen or getting a call while playing.

**A button missing?** Please report it, then turn on **Show every button** on the app's Controls page to carry on.

## Reporting a problem

In the app: **Advanced > Export logs**. Send the file, and tell us:

- your phone model;
- where you were in the game and what happened;
- a screenshot or video, if you can.

The log holds technical information (phone model, settings, the game's messages). Look it over before sending if you like.

## Known problems

- The Theater's videos don't play.
- The game crashes after the prologue on at least one phone.
- In the settings, an open list overlaps other text; Full Screen and VSync do nothing.

## Please don't share

The `oriDE_Data` folder or the converted game: everyone needs their own copy of the game.
