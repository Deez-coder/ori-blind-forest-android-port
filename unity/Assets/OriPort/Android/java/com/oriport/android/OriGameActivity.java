/* OriGameActivity - the game: Unity's player with the touch controls over it.
 *
 * Runs in its own ":game" process (see AndroidManifest.xml), started only by OriLauncherActivity, so leaving the game ends
 * that process and the launcher stays. The touch state is read once a display frame and left in static fields; the
 * Unity side (OriPortAndroid.cs) reads them through cached JNI field IDs, without allocating, the first time the game
 * asks for input each frame.
 *
 * GPL-3.0-or-later. Touch controls and look from the user's touch controls kit (SMO Android Port). */
package com.oriport.android;

import android.os.Build;
import android.os.Bundle;
import android.os.SystemClock;
import android.view.Choreographer;
import android.view.InputDevice;
import android.view.KeyEvent;
import android.view.MotionEvent;
import android.view.WindowManager;
import android.widget.FrameLayout;

import com.unity3d.player.UnityPlayerActivity;

import java.io.File;

public class OriGameActivity extends UnityPlayerActivity implements Choreographer.FrameCallback, TouchControlsView.Listener {
    public static final String EXTRA_DATA_ROOT = "com.oriport.android.DATA_ROOT";

    /* Read by OriPortAndroid.cs. Button bits are the game's XboxControllerInput.Button numbers; d-pad bits 16..19. */
    public static volatile int sButtons;
    public static volatile float sLX, sLY, sRX, sRY;
    public static volatile boolean sGamepadHidesTouch;
    public static volatile String sDataRoot;
    public static volatile String sConfigDir;

    /* Kit bit (TouchLayout.B_*) -> game button bit. */
    static final int[] MAP = new int[16];
    static {
        MAP[TouchLayout.B_A] = 0;          /* A: jump */
        MAP[TouchLayout.B_B] = 3;          /* B: Charge Flame */
        MAP[TouchLayout.B_X] = 1;          /* X: Spirit Flame */
        MAP[TouchLayout.B_Y] = 2;          /* Y: Bash */
        MAP[TouchLayout.B_LS] = 8;
        MAP[TouchLayout.B_RS] = 9;
        MAP[TouchLayout.B_L] = 6;          /* LB */
        MAP[TouchLayout.B_R] = 7;          /* RB */
        MAP[TouchLayout.B_ZL] = 4;         /* LT: Charge Jump */
        MAP[TouchLayout.B_ZR] = 5;         /* RT: glide / grab */
        MAP[TouchLayout.B_PLUS] = 11;      /* Start */
        MAP[TouchLayout.B_MINUS] = 10;     /* Select */
        MAP[TouchLayout.B_UP] = 16;
        MAP[TouchLayout.B_DOWN] = 17;
        MAP[TouchLayout.B_LEFT] = 18;
        MAP[TouchLayout.B_RIGHT] = 19;
    }
    static final int START_BIT = 1 << 11;
    static final long MENU_PULSE_MS = 150;     /* EXIT holds Start this long: one press for the game */

    TouchControlsView touch;
    final TouchControlsView.State state = new TouchControlsView.State();
    boolean running;
    long menuPulseUntil;

    @Override protected void onCreate(Bundle b) {
        String root = getIntent() != null ? getIntent().getStringExtra(EXTRA_DATA_ROOT) : null;
        File ext = getExternalFilesDir(null);
        sDataRoot = root != null ? root : (ext != null ? new File(ext, "data").getAbsolutePath() : null);
        File config = new File(ext, "config");
        config.mkdirs();
        sConfigDir = config.getAbsolutePath();
        super.onCreate(b);

        getWindow().addFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON);
        /* With touch controls a finger is down the whole session; Android 15+ would keep the display at its top refresh
         * rate meanwhile (seen on Samsung). Kit lesson. */
        if (Build.VERSION.SDK_INT >= 35) getWindow().setFrameRateBoostOnTouchEnabled(false);

        touch = new TouchControlsView(this, new File(config, "controls.ini"));
        touch.setListener(this);
        addContentView(touch, new FrameLayout.LayoutParams(-1, -1));
    }

    @Override protected void onResume() {
        super.onResume();
        running = true;
        Choreographer.getInstance().postFrameCallback(this);
    }

    @Override protected void onPause() {
        super.onPause();
        running = false;
        sButtons = 0; sLX = sLY = sRX = sRY = 0f;     /* nothing stays held while away */
    }

    @Override public void doFrame(long frameTimeNanos) {
        if (!running) return;
        touch.read(state);
        int bits = 0;
        long kit = state.buttons;
        for (int i = 0; i < 16; i++) if ((kit >> i & 1L) != 0) bits |= 1 << MAP[i];
        if (SystemClock.uptimeMillis() < menuPulseUntil) bits |= START_BIT;
        sLX = state.lx; sLY = state.ly; sRX = state.rx; sRY = state.ry;
        sButtons = bits;
        Choreographer.getInstance().postFrameCallback(this);
    }

    /* The house button: one press of Start, which opens the game's pause menu. */
    @Override public void onExit() { menuPulseUntil = SystemClock.uptimeMillis() + MENU_PULSE_MS; }

    /* A controller in use: the controls step aside (touch = auto) until the next touch; the events still go to Unity. */
    @Override public boolean dispatchKeyEvent(KeyEvent e) {
        if (isController(e.getSource())) touch.controllerUsed();
        return super.dispatchKeyEvent(e);
    }

    @Override public boolean dispatchGenericMotionEvent(MotionEvent e) {
        if ((e.getSource() & InputDevice.SOURCE_JOYSTICK) == InputDevice.SOURCE_JOYSTICK) touch.controllerUsed();
        return super.dispatchGenericMotionEvent(e);
    }

    static boolean isController(int s) {
        return (s & InputDevice.SOURCE_GAMEPAD) == InputDevice.SOURCE_GAMEPAD
            || (s & InputDevice.SOURCE_JOYSTICK) == InputDevice.SOURCE_JOYSTICK;
    }
}
