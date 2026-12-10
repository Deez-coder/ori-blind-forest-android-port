/* Gamepad - controllers (Bluetooth, USB) for the game.
 *
 * Android already names every maker's buttons and sticks alike (KEYCODE_BUTTON_A, AXIS_X...); OriGameActivity hands the
 * events here first, and what is used goes no further, so Unity never also takes it for a keyboard. The state stays in
 * static fields, read by OriPortAndroid.cs once a frame.
 *
 * GPL-3.0-or-later. */
package com.oriport.android;

import android.content.Context;
import android.hardware.input.InputManager;
import android.os.Build;
import android.os.CombinedVibration;
import android.os.VibrationEffect;
import android.os.Vibrator;
import android.os.VibratorManager;
import android.view.InputDevice;
import android.view.KeyEvent;
import android.view.MotionEvent;

final class Gamepad implements InputManager.InputDeviceListener {
    /* Button bits: the game's XboxControllerInput.Button numbers, d-pad 16..19 (as the touch controls'). Sticks: -1..1, up is +. */
    public static volatile int sButtons;
    public static volatile float sLX, sLY, sRX, sRY;
    public static volatile boolean sInUse;       /* the last input came from a controller, not from a finger */
    public static volatile boolean sLost;        /* the controller in use went away; until the next input */

    static final int A = 0, X = 1, Y = 2, B = 3, LT = 4, RT = 5, LB = 6, RB = 7, LS = 8, RS = 9, SELECT = 10, START = 11,
                     UP = 16, DOWN = 17, LEFT = 18, RIGHT = 19;

    private static volatile int sDevice = -1;    /* the controller used last */
    private int keys, axes;
    private final Runnable gone;

    /* gone: called when the controller in use is disconnected. */
    Gamepad(Context c, Runnable gone) {
        this.gone = gone;
        ((InputManager) c.getSystemService(Context.INPUT_SERVICE)).registerInputDeviceListener(this, null);
    }
    void close(Context c) { ((InputManager) c.getSystemService(Context.INPUT_SERVICE)).unregisterInputDeviceListener(this); release(); rumble(0, 0); }

    /* Nothing stays held while the game is away. */
    void release() { keys = axes = sButtons = 0; sLX = sLY = sRX = sRY = 0f; }

    /* True: the event was the controller's and is dealt with. */
    boolean key(KeyEvent e) {
        int bit = bit(e.getKeyCode());
        if (bit < 0 || !fromPad(e)) return false;
        if (e.getAction() == KeyEvent.ACTION_DOWN) keys |= 1 << bit;
        else if (e.getAction() == KeyEvent.ACTION_UP) keys &= ~(1 << bit);
        sButtons = keys | axes;
        used(e.getDeviceId());
        return true;
    }

    boolean motion(MotionEvent e) {
        if (!e.isFromSource(InputDevice.SOURCE_JOYSTICK) || e.getAction() != MotionEvent.ACTION_MOVE) return false;
        InputDevice d = e.getDevice();
        float lx = e.getAxisValue(MotionEvent.AXIS_X), ly = -e.getAxisValue(MotionEvent.AXIS_Y);
        boolean z = d == null || d.getMotionRange(MotionEvent.AXIS_Z) != null;         /* a few put the right stick on RX/RY */
        float rx = e.getAxisValue(z ? MotionEvent.AXIS_Z : MotionEvent.AXIS_RX), ry = -e.getAxisValue(z ? MotionEvent.AXIS_RZ : MotionEvent.AXIS_RY);
        float lt = Math.max(e.getAxisValue(MotionEvent.AXIS_LTRIGGER), e.getAxisValue(MotionEvent.AXIS_BRAKE));
        float rt = Math.max(e.getAxisValue(MotionEvent.AXIS_RTRIGGER), e.getAxisValue(MotionEvent.AXIS_GAS));
        float hx = e.getAxisValue(MotionEvent.AXIS_HAT_X), hy = e.getAxisValue(MotionEvent.AXIS_HAT_Y);
        int a = (lt > 0.5f ? 1 << LT : 0) | (rt > 0.5f ? 1 << RT : 0)
              | (hx < -0.5f ? 1 << LEFT : 0) | (hx > 0.5f ? 1 << RIGHT : 0) | (hy < -0.5f ? 1 << UP : 0) | (hy > 0.5f ? 1 << DOWN : 0);
        axes = a;
        sLX = lx; sLY = ly; sRX = rx; sRY = ry;
        sButtons = keys | axes;
        /* A stick that only drifts is not someone playing. */
        if (a != 0 || lx * lx + ly * ly > 0.1f || rx * rx + ry * ry > 0.1f) used(e.getDeviceId());
        return true;
    }

    private static void used(int device) { sDevice = device; sInUse = true; sLost = false; }

    /* A real controller: it says so, and it has a stick (some fingerprint sensors claim to be gamepads) or the key is a
     * button only controllers have. */
    private static boolean fromPad(KeyEvent e) {
        if (KeyEvent.isGamepadButton(e.getKeyCode())) return true;
        InputDevice d = e.getDevice();
        return d != null && d.supportsSource(InputDevice.SOURCE_JOYSTICK) && d.getMotionRange(MotionEvent.AXIS_X) != null;
    }

    private static int bit(int key) {
        switch (key) {
            case KeyEvent.KEYCODE_BUTTON_A: case KeyEvent.KEYCODE_DPAD_CENTER: return A;
            case KeyEvent.KEYCODE_BUTTON_B: return B;
            case KeyEvent.KEYCODE_BUTTON_X: return X;
            case KeyEvent.KEYCODE_BUTTON_Y: return Y;
            case KeyEvent.KEYCODE_BUTTON_L1: return LB;
            case KeyEvent.KEYCODE_BUTTON_R1: return RB;
            case KeyEvent.KEYCODE_BUTTON_L2: return LT;
            case KeyEvent.KEYCODE_BUTTON_R2: return RT;
            case KeyEvent.KEYCODE_BUTTON_THUMBL: return LS;
            case KeyEvent.KEYCODE_BUTTON_THUMBR: return RS;
            case KeyEvent.KEYCODE_BUTTON_START: case KeyEvent.KEYCODE_MENU: return START;
            case KeyEvent.KEYCODE_BUTTON_SELECT: case KeyEvent.KEYCODE_BACK: return SELECT;      /* some send Back for it */
            case KeyEvent.KEYCODE_DPAD_UP: return UP;
            case KeyEvent.KEYCODE_DPAD_DOWN: return DOWN;
            case KeyEvent.KEYCODE_DPAD_LEFT: return LEFT;
            case KeyEvent.KEYCODE_DPAD_RIGHT: return RIGHT;
            default: return -1;
        }
    }

    @Override public void onInputDeviceAdded(int id) { }
    @Override public void onInputDeviceChanged(int id) { }
    @Override public void onInputDeviceRemoved(int id) {
        if (id != sDevice) return;
        release();
        sDevice = -1;
        if (sInUse) { sInUse = false; sLost = true; gone.run(); }
    }

    /* Called from the game's thread when the strength changes: 0..1 for the heavy and the light motor; stays on until 0, 0. */
    public static void rumble(float low, float high) {
        try {
            InputDevice d = InputDevice.getDevice(sDevice);
            if (d == null) return;
            if (Build.VERSION.SDK_INT >= 31) {
                VibratorManager m = d.getVibratorManager();
                int[] ids = m.getVibratorIds();
                if (low <= 0f && high <= 0f || !sInUse) { m.cancel(); return; }
                if (ids.length >= 2) {
                    CombinedVibration.ParallelCombination c = CombinedVibration.startParallel();
                    if (low > 0f) c.addVibrator(ids[0], shake(low));
                    if (high > 0f) c.addVibrator(ids[1], shake(high));
                    m.vibrate(c.combine());
                } else if (ids.length == 1) m.vibrate(CombinedVibration.createParallel(shake(Math.max(low, high))));
                return;
            }
            Vibrator v = d.getVibrator();
            if (v == null || !v.hasVibrator()) return;
            if (low <= 0f && high <= 0f || !sInUse) v.cancel(); else v.vibrate(shake(Math.max(low, high)));
        } catch (RuntimeException ignored) { }      /* a controller going away, or one that can't */
    }
    private static VibrationEffect shake(float strength) { return VibrationEffect.createOneShot(5000, Math.max(1, Math.min(255, Math.round(strength * 255)))); }
}
