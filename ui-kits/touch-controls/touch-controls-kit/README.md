# Touch controls kit

The on-screen controller of SMO Android Port, packaged for another Android port: the look, the touch rules, the layout
editor and the settings file, as plain Java that works over any game surface. Hand this folder to whoever builds the new
app. It goes with the launcher UI kit (same `Ini` class, same `controls.ini`).

![preview](preview.png)

`preview.png` is drawn from the original shader's own shapes (B held, the camera stick pushed): what the controls look
like over a game at the default opacity.

## What it looks like

- A Switch-style layout over the game: A B X Y on the right (A right, as on the console), L ZL top left, R ZR top right,
  minus and plus at the top, the d-pad bottom left, the right stick's click and a shake button near the face buttons, a
  house icon for the game's menu, and the two sticks.
- Every button: a dark fill (7% grey) at the player's opacity (45% by default), a white outline and a white icon drawn
  with strokes 0.15 of the button's radius wide, round ends. The outline and icon are twice as opaque as the fill, so the
  controls stay readable over bright scenes at low opacity. Pressed: white fill, dark outline and icon.
- Shapes: circles; rounded tabs for L R (ZL / ZR with the outer top corner rounder); a cross for plus, a bar for minus.
- Icons are drawn from straight strokes (no font): the letters, filled triangles for the d-pad, a ring with an R and a
  small arrow for the stick click, a wave for shake, a house for the menu.
- The sticks: a thin grey ring as the base and a knob (a button with a ring and L or R inside). Each stick appears where
  the finger lands; at rest it shows at its resting place.
- A small ring at the top centre switches the controls off and on; it stays, faint, while they are off.

## Files

| File | What it is |
| --- | --- |
| `src/com/example/touch/TouchControlsView.java` | The controls as one View: drawing, touches, settings. Put it over the game's surface and call `read()` once a frame. |
| `src/com/example/touch/TouchRenderer.java` | Draws one control on a Canvas: the shapes, icons and colours (the original shader's look). |
| `src/com/example/touch/TouchLayout.java` | The controls, their places and sizes as made, the console button bits, `pos_` lines in and out. |
| `src/com/example/touch/TouchLayoutEditorActivity.java` | The editor: drag a control, Smaller / Bigger, Put back, Reset all, Save. |
| `src/com/example/touch/Ini.java` | The settings file reader and writer (the same as in the launcher kit). |
| `src/com/example/touch/ExampleGameActivity.java` | A game screen with the controls over it, their state handed on each frame, controllers hiding them. Start from this. |
| `reference/` | The original files, to read only: `nnpad_android.c` (the touch rules in C, controllers, motion, the controller-key bindings), `touch_controls_render.c` (excerpts of the renderer: letter tables, the GLSL shapes and the present pass's per-button shaders), `LayoutEditorActivity.java` (the original editor). |

## How to use it

1. Copy `src/` into the app and rename the package `com.example.touch` to the app's own (the `package` lines and the
   folder). If the launcher kit is in the app too, keep one `Ini` class.
2. Add the editor to the manifest, landscape and full screen like the game:
   ```xml
   <activity android:name=".TouchLayoutEditorActivity" android:exported="false"
       android:screenOrientation="sensorLandscape"
       android:theme="@android:style/Theme.DeviceDefault.NoActionBar"
       android:configChanges="orientation|screenSize|smallestScreenSize|screenLayout|keyboard|keyboardHidden" />
   ```
   Open it from the launcher (a button "Edit touch layout").
3. In the game's activity, put a `TouchControlsView` over the game's surface in the same `FrameLayout`, call
   `read(state)` once a frame (the example uses `Choreographer`; a game with its own input thread can call it there,
   it is thread safe) and give the state to the game as player 1's controller.
4. Call `controllerUsed()` when a controller sends input, so the controls step aside (`touch = auto`).
5. Handle `onExit()` (the house button): open the game's menu or ask to leave.

No resources, layouts, AndroidX or Gradle plugins are needed. Minimum API 30; `setFrameRateBoostOnTouchEnabled` in the
example is API 35 and guarded. It compiles with `javac -source 11 -target 11` against `android.jar` and `d8 --min-api 30`.

## The state handed to the game

```java
TouchControlsView.State s = touch.read(state);
s.buttons   // bits 1L << TouchLayout.B_A ... B_DOWN, in the Switch's order (A B X Y, stick clicks, L R ZL ZR, + -, d-pad)
s.lx, s.ly  // left stick, -1..1, y up positive
s.rx, s.ry  // right stick (the camera), -1..1, y up positive
s.shake     // the shake button is held (the original swings the motion sensors for 120 ms: Cappy's throw in Odyssey)
```

Map the bits to the game's own input in one place. A game that reads a Switch pad (an NX port) takes them as they are.

## The touch rules

They are the original's, and they came from players' reports; worth keeping as they are:

- A finger on a button holds it; the hit area is 1.25 times the drawn radius, since thumbs land a little off.
- Sliding a finger across A B X Y presses the one under it (rolling the thumb from B to A).
- Any other touch on the left is a floating left stick centred where the finger landed; full throw is one ring radius.
- Any other touch on the right is the camera. `camera_touch = stick` (the default): a floating right stick; held off its
  centre, the camera keeps turning, faster the further out, and nothing happens within 8% of the centre.
  `camera_touch = drag`: the right stick follows the finger's speed (smoothed over two frames).
- The line between left and right lies between the two sticks' resting places, 10% of the width to the right of the
  middle, so a moved stick moves its side with it.
- Several fingers at once (up to 10), each keeps what it started as until it lifts.
- The controls hide while a controller is in use and come back at the next touch. The ring at the top switches them off
  entirely, for players with a controller who still touch the screen by accident.

## controls.ini

In `<external files>/config/controls.ini`, shared with the launcher (see the launcher kit for the file's rules):

```ini
touch = auto            ; auto | on | off
touch_opacity = 0.45    ; 0.1 .. 1
touch_scale = 1.00      ; 0.6 .. 1.6, every control
camera_touch = stick    ; stick | drag
camera_speed = 1.00     ; 0.2 .. 4
pos_A = 0.930 0.700 1.00   ; x y size: parts of the window's width and height, size 1 = as made (the editor writes these)
```

The view reads the file at start and again when it changes (checked about once a second), so the launcher or the editor
can change it while the game runs. The launcher kit's `slider` / `choice` widgets make the settings page:
`choice(ini, "touch", "Show touch controls", {"auto","on","off"}, {"Auto","Always","Off"}, "auto", ...)`,
`slider(ini, "touch_opacity", "Opacity", 10, 100, 5, 45, "%", 0.01f, null)`,
`slider(ini, "touch_scale", "Size", 60, 160, 5, 100, "%", 0.01f, null)`, and so on.

## How the original differs

The original draws the controls inside its own renderer (the Vulkan present pass, one small square per button, the shape
worked out per pixel from signed distance functions) and reads touches in C from the NativeActivity's input queue
(`reference/`). That keeps them on the game's frame and costs no extra layer. This kit uses an Android View instead, which
works with any engine and needs no shader work; SurfaceFlinger composites it over the game. Two lessons from the
original that apply to both:

- Letter tables indexed in a loop cost an Adreno 750 whole milliseconds a frame as shader constants (20 ms of GPU time and
  a hot phone, until they moved to a uniform buffer). In a shader port, keep them in a uniform or storage buffer.
- Every touch raised the display to its top refresh rate for as long as a finger stayed down (Samsung, Android 16), which
  with touch controls is the whole session. `Window.setFrameRateBoostOnTouchEnabled(false)` (API 35) turns that off;
  the example does it.

## License

From SMO Android Port, which is licensed under GPL-3.0-or-later.
