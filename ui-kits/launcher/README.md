# Launcher UI kit

The launcher look of SMO Android Port, packaged for another Android port. Hand this folder to whoever builds the new
app: everything needed is here, and nothing in it is tied to Super Mario Odyssey.

## What it looks like

- A dark screen (`#101318`). The game's name in large bold white at the top, a small grey line under it (version, a short
  description).
- A row of tabs under that, which scrolls sideways. The selected tab is white text on a rounded dark pill; the others are grey.
- Below, a scrolling column of rounded cards (`#1B2029`, 16 dp corners). Each card starts with a small blue capitalised header
  with letter spacing (`PERFORMANCE`), then its rows.
- Rows: status lines (grey label left, bold value right, green when fine, yellow when not), setting widgets with grey help
  text under them, full-width rounded buttons.
- Setting widgets: a choice is a row of equal segments, the selected one blue (`#3B82F6`) with white text. A slider is a
  blue SeekBar with "Label: value" above it. A toggle is a Switch with a solid blue track when on and a dark grey one when off.
- One red button (`#E5393B`) for the main action, Play. Blue buttons for the next step the user should take, dark grey
  (`#242A35`) for everything else.
- A grey note under the cards for page-wide remarks ("Changes apply the next time the game starts.").

The full palette is at the top of `KitActivity.java`.

## Files

| File | What it is |
| --- | --- |
| `src/com/example/launcher/KitActivity.java` | The base class: page, tabs, cards, every widget, dialogs, file helpers. Generic. |
| `src/com/example/launcher/Ini.java` | The settings file reader and writer shared with the native code. Generic. |
| `src/com/example/launcher/ExampleLauncherActivity.java` | A complete launcher in the original's layout (Game, Graphics, Controls, Advanced, Mods) with placeholder texts and settings. Start from this. |
| `AndroidManifest-snippet.xml` | The launcher and game activity entries for the manifest. |
| `reference/` | The original SMO Android Port files, to read only: the full launcher (game import, save export and import, controller rebinding, benchmark, Vulkan and CPU checks) and the in-game menu (a side panel over the paused game in the same look). Copy pieces from here when the new app needs them. |

## How to use it

1. Copy `src/` into the app's Java sources and rename the package `com.example.launcher` to the app's own (the
   `package` line in each file and the folder path).
2. Add the entries from `AndroidManifest-snippet.xml` to the manifest, with the app's package and the native library's name.
3. Change `ExampleLauncherActivity`: `title()`, `subtitle()`, `tabs()`, the pages' cards and settings, `gameInstalled()`,
   and `GAME_ACTIVITY` (or start the game activity by its class once it exists).
4. Make the native side read the same ini files (see below).

No resources, layouts, themes, AndroidX or Gradle plugins are needed. Minimum API 30 (the original's `minSdkVersion`); the
code uses nothing newer than API 31 (`Build.SOC_MANUFACTURER` / `SOC_MODEL` in Export logs; drop those two lines for
older phones). It compiles with plain `javac -source 11 -target 11` against `android.jar`, then `d8`, which is how SMO
Android Port builds it, and equally inside a normal Gradle Android project.

## Writing a page

Each tab is rebuilt from scratch when shown and after every choice or slider change, so a page is a plain function that
reads the current files and adds views. Conditions are ordinary `if`s (a warning shown only while an option is on).

```java
@Override protected void buildPage(int tab) {
    Ini g = new Ini(new File(config, "graphics.ini"));
    LinearLayout c = card();
    c.addView(header("Performance"));
    c.addView(slider(g, "fps_cap", "FPS limit", 20, 60, 5, 60, "", 1f, "60 = no limit."));
    c.addView(choice(g, "boost", "CPU boost", new String[]{"auto", "on", "off"},
            new String[]{"Auto", "Always", "Off"}, "auto", "Help text under the row."));
    if ("on".equals(g.get("boost", "auto"))) c.addView(warning("Warmer phone, shorter battery."));
    c.addView(toggle(g, "fps_counter", "FPS counter", "on", "off", "on", null));
    Button b = button("Do something", CARD2);
    b.setOnClickListener(v -> background("Working…", () -> { /* off the UI thread */ }, () -> show(tab)));
    c.addView(b, fullWidth(48));
    content.addView(c);
    content.addView(note("Changes apply the next time the game starts."));
}
```

Widgets:

- `choice(ini, key, label, values, names, default, help)`: segments; `values` go in the file, `names` are shown (a name may
  hold `\n` for a second line).
- `slider(ini, key, label, min, max, step, default, unit, scale, help)`: the file gets `value * scale` with two decimals.
  `scale = 0.01f` with unit `"%"` stores 0.75 for 75%; `scale = 1f` stores the number as shown.
- `toggle(ini, key, label, onValue, offValue, default, help)`: a switch. It does not rebuild the page (the switch would
  stop animating); override `onToggle` to react.
- `statusLine(label, value, colour)`, `header`, `note`, `warning`, `text(s, sizeSp, colour, bold)`, `button(s, colour)`,
  `space(dp)`, `card()`.
- `background(message, work, done)`, `confirm(question, verb, yes)`, `toast`, `unzip(uri, folder, fresh)`, `deleteTree`.
- `KitActivity.styleSwitch(switch, density)` is static, for switches in a game overlay or in-game menu.

## The settings contract with the native side

The launcher and the game share plain text files in the app's external files folder
(`/sdcard/Android/data/<package>/files/config/`):

```ini
; graphics.ini - comments start with ';'
resolution_scale = 1.00
fps_cap = 60
fps_counter = on
```

- One `key = value` per line. The launcher changes a value on its own line and leaves every other line alone, so the native
  code may write the file first with an explanation above each key, and the explanations stay.
- Keys are matched without regard to case. A key that is missing means the default, which both sides must agree on (the
  launcher's `default` argument and the native code's own).
- Values are short words (`on`, `off`, `auto`) or numbers with a dot (`0.75`).
- The native code reads the files at start. Settings that may change while the game runs (touch controls, overlay) can be
  read again when the file's time changes; SMO Android Port does that for controls.ini about once a second.
- `Reset` deletes the file, which puts every key back to its default.

## Habits worth keeping

These came from testers' reports on the original:

- Every setting has help text that says what it does in plain words, and what it costs (heat, battery, sharpness).
- A setting that has a catch shows a yellow warning only while the catch applies.
- Say on the page when changes take effect ("the next time the game starts" versus "while the game runs").
- Export logs exists from the first build: the native log, the settings, logcat, and the phone's model, chip and Android
  version, in one .zip a player can send. It is worth more than any other diagnostic.
- Long work (copying game files, installing a .zip) runs in `background()` behind a dialog. Dialogs are closed with
  `dismissSafely` because the screen may have been rebuilt meanwhile (rotation), which once crashed the original.
- Play stays disabled and grey until the game files are in place, and says why ("Import game files first").

## License

From SMO Android Port, which is licensed under GPL-3.0-or-later.
