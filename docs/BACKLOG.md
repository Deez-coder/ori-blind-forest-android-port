# Backlog (after the port is playable)

Ideas and requests to do once the game runs well on phones. Not started; the first goal is a playable build.

## Custom touch buttons (user request, 2026-12-07)

Touch buttons defined by **game action** instead of mirroring an Xbox pad. Ideas to explore:

- Buttons labelled and drawn for Ori's actions (Jump, Bash, Spirit Flame, Charge Flame, Glide/Grab, Charge Jump,
  Map, Ability menu) instead of A/B/X/Y/LT/RT.
- The player adds, removes, places and resizes buttons, and picks which action each one does (several buttons
  may share an action; a button may do two actions).
- Optional helpers: hold-to-toggle (e.g. glide without holding), context buttons that only show when usable
  (Bash near a target, Grab near a wall), combined Jump+Glide.
- Presets: "Simple", "Full", the player's own; saved in controls.ini like today's layout.

Where it fits: the overlay already sends a button bitmask to `OriPortVirtualPad`. Action buttons can stay on that
path (each action maps to the game's pad button), or go straight to the game's actions (`Core.Input.*`) for
toggles and context buttons. The layout editor from the touch kit is the base for the editing screen.

## Other later items

- Local achievements in the launcher (Steam ones are offline on Android, D9).
- Launcher navigable with a gamepad/d-pad (check KitActivity focus handling).
- Save import/export between PC and phone (PC `.sav` compatibility still to test).
