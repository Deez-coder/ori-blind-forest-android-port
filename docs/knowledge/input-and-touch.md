# Input, controllers and touch

## Input (confirmed by reading the decompiled code, 2026-12-07)
- `PlayerInput` builds the game's actions (Jump, SpiritFlame, SoulFlame, Bash, ChargeJump, Glide/Grab, menus...)
  from compound inputs. All gamepad bindings go through `SmartInput.XboxControllerInput.GetAxis(Axis)` /
  `GetButton(Button, int userIndex)`. Button: A 0, X 1, Y 2, B 3, LT 4, RT 5, LB 6, RB 7, LS 8, RS 9, Select 10,
  Start 11 (+ Button10/11 = 12/13). Axis: LeftStickX/Y 0/1, RightStickX/Y 2/3, DpadX/Y 4/5.
- Default pad mapping (`AddControllerControls`): A Jump, X Spirit Flame, B Soul Flame (Charge Flame? `?`), Y Bash,
  LT Charge Jump / zoom out, RT Glide + Grab / zoom in, LB/RB shoulders, Select/Start, sticks. Menus: d-pad or
  left stick past 0.5, A confirm, B cancel, LT/RT page.
- Hardware reads: `MoonInput` (Unity Input with Windows joystick axis numbers) and the J2i XInput wrapper
  (`XboxController.StartPolling/StopPolling/RetrieveController/Vibrate` → native XInputInterface), used only in
  `XboxControllerInput` and `Core/Devices/XboxControllerManager`.
- Builder rules (5): `OriPortVirtualPad` answers first in GetAxis/GetButton (Exclusive on Android); XInput
  polling/vibration skipped on Android, rumble → the gamepad. (Until D22: Input System. It needed `com.unity.inputsystem` 1.7.0 and
  `activeInputHandler: 2` (Both) — compiles with 0 errors (code-only project).

## Controller support (checked 2026-12-07)
- `PlayerInput.RefreshControlScheme` always adds controller + Xbox One + keyboard bindings; nothing is gated on
  "controller connected". Button prompts (`ButtonIconUtility`), rumble (`ControllerShakeLogic`) and a charge-jump
  rule follow `PlayerInput.WasKeyboardUsedLast`, which is false after any controller-path input (our virtual pad
  feeds ControllerButtonInput / ControllerAxisInput), so controller prompts show for gamepad *and* touch input.
- `XboxLiveController.OnControllerStateChange` (Xbox Live event, no other callers) shows the pause screen
  (`Game.UI.Menu.ShowResumeScreen`) when the controller disconnects. It never fires on Android, so there is no false
  "reconnect" screen; Gamepad.java and the glue recreate the behaviour (tested 2026-12-10).
- Android gamepad rumble depends on the controller and Android version `?`.

## Touch controls and prompts on the phone (2026-12-10)

- The touch view takes every touch, so Unity's own input sees none; the game's mouse reads go to `OriPortPointer`.
- `OriPort.Glue.dll` is our code compiled against the game's types (`unity/Assets/OriPort/GameGlue`), loaded after
  Assembly-CSharp; it reports the UI state (menu/play/map, known abilities, aiming) that decides which buttons show.
- Prompt icons: `MoonIconRenderer` draws `<icon>e</>` as an object per letter from `TextBoxIconsFontGenerator.Icons`. We add
  icons under unused letters and swap `[Jump]`-style tokens when touch is in use. A gamepad keeps the originals.
- Losing focus in play shows the game's "Game paused" screen; any touch resumes.

## Pitfalls

### Prompt icons lost their edges: the game's icon mesh (2026-12-10)

The game draws each prompt icon on a mesh trimmed to its own picture, so a new texture on it shows only its middle. Replace the
mesh as well. The first "fix" redrew the joystick picture without looking at why its ring was missing.

### A button in the prologue that does nothing: the stand-in Ori's abilities (2026-12-11)

The Ori prefab of the prologue's last part has Climb on and 3 energy by default, so Grab and Soul Link showed. Ability buttons now wait for the Spirit Flame, which comes
before every other ability (but not before the first energy: 0.1.6 and 0.1.7 hid Soul Link there, fixed in 0.1.8). Worked out from the prefab's data; the user played the part on 0.1.6 and the button is gone. The stick's base also no longer trails the finger (user request).

### Pause covered the keystones: where the HUD sits (2026-12-11, user report)

From the HUD prefab (`seinHUD`, resources.assets) and `guiCamera` (orthographic size 3.9375): the keystones are 0.07 to 0.16 window heights from the right edge and 0.03 to
0.16 down; the map stones mirror them at the left. Pause (0.116, 0.072) was on top of the keystones; Pause and Map now sit at 0.215 down.
