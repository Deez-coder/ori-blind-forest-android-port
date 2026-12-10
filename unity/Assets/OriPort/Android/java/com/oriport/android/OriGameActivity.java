/* OriGameActivity - the game: Unity's player with the touch controls over it.
 *
 * Runs in its own ":game" process (see AndroidManifest.xml), started only by OriLauncherActivity, so leaving the game ends
 * that process and the launcher stays. The touch state is read once a display frame and left in static fields; the
 * Unity side (OriPortAndroid.cs) reads them through cached JNI field IDs, without allocating, the first time the game
 * asks for input each frame.
 *
 * GPL-3.0-or-later. Touch controls and look from the user's touch controls kit (SMO Android Port). */
package com.oriport.android;

import android.content.Intent;
import android.os.Build;
import android.os.Bundle;
import android.view.Choreographer;
import android.view.KeyEvent;
import android.view.MotionEvent;
import android.view.WindowManager;
import android.widget.FrameLayout;

import com.unity3d.player.UnityPlayerActivity;

import java.io.File;

public class OriGameActivity extends UnityPlayerActivity implements Choreographer.FrameCallback, TouchControlsView.Listener {
    public static final String EXTRA_DATA_ROOT = "com.oriport.android.DATA_ROOT";

    /* Read by OriPortAndroid.cs. Button bits are the game's XboxControllerInput.Button numbers; d-pad bits 16..19, the
     * mouse button 24. sCursorX/Y: the pointer, parts of the window from the bottom left. sWheel adds up. */
    public static volatile int sButtons;
    public static volatile float sLX, sLY, sCursorX = 0.5f, sCursorY = 0.5f, sWheel;
    /* Written by OriPortAndroid.cs: what the game is doing (TouchControlsView.setUi). */
    public static volatile int sUi;
    public static volatile String sDataRoot;
    public static volatile String sConfigDir;

    TouchControlsView touch;
    final TouchControlsView.State state = new TouchControlsView.State();
    Gamepad pad;
    boolean running;

    @Override protected void onCreate(Bundle b) {
        String root = getIntent() != null ? getIntent().getStringExtra(EXTRA_DATA_ROOT) : null;
        File ext = getExternalFilesDir(null);
        sDataRoot = root != null ? root : (ext != null ? new File(ext, "game").getAbsolutePath() : null);
        File config = new File(ext, "config");
        config.mkdirs();
        sConfigDir = config.getAbsolutePath();
        super.onCreate(b);

        getWindow().addFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON);
        /* With touch controls a finger is down the whole session; Android 15+ would keep the display at its top refresh
         * rate meanwhile (seen on Samsung). Kit lesson. */
        if (Build.VERSION.SDK_INT >= 35) getWindow().setFrameRateBoostOnTouchEnabled(false);

        touch = new TouchControlsView(this, new File(config, "controls.ini"), new File(ext, "icons"));
        File icons = new File(ext, "icons");
        new Thread(() -> new TouchRenderer(icons).writePrompts(new File(icons, "prompts"))).start();
        touch.setListener(this);
        pad = new Gamepad(this, touch::controllerGone);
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
        pad.release(); Gamepad.rumble(0f, 0f);
        sButtons = 0; sLX = sLY = 0f;     /* nothing stays held while away */
    }

    @Override public void doFrame(long frameTimeNanos) {
        if (!running) return;
        touch.setUi(sUi);
        touch.read(state);
        sLX = state.lx; sLY = state.ly; sCursorX = state.cursorX; sCursorY = state.cursorY; sWheel = state.wheel;
        sButtons = state.buttons;
        Choreographer.getInstance().postFrameCallback(this);
    }

    /* Pause held for a second: the layout editor, over the paused game. */
    @Override public void onEditLayout() { startActivity(new Intent(this, TouchLayoutEditorActivity.class)); }

    /* Controllers come first; a controller in use makes the touch controls step aside (touch = auto) until the next touch. */
    @Override public boolean dispatchKeyEvent(KeyEvent e) {
        if (pad.key(e)) { touch.controllerUsed(); return true; }
        return super.dispatchKeyEvent(e);
    }

    @Override public boolean dispatchGenericMotionEvent(MotionEvent e) {
        if (pad.motion(e)) { if (Gamepad.sInUse) touch.controllerUsed(); return true; }
        return super.dispatchGenericMotionEvent(e);
    }

    @Override public boolean dispatchTouchEvent(MotionEvent e) {
        Gamepad.sInUse = false;
        return super.dispatchTouchEvent(e);
    }

    @Override protected void onDestroy() { pad.close(this); super.onDestroy(); }
}
