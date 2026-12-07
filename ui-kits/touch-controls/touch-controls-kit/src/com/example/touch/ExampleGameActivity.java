/* ExampleGameActivity - how the pieces fit: the game's surface, the touch controls over it, their state handed to the
 * game once a frame, controllers hiding the controls.
 *
 * Replace the SurfaceView with the game's own (or use the game's GameActivity / SurfaceView and add the TouchControlsView
 * to the same FrameLayout), and nativeInput() with the game's input entry. A NativeActivity has no view tree to put a View
 * in: there, use a plain Activity with a SurfaceView like this one (the original draws its controls in its own renderer
 * instead; see the README).
 * Taken from SMO Android Port, 2026-11. */
package com.example.touch;

import android.app.Activity;
import android.os.Build;
import android.os.Bundle;
import android.util.Log;
import android.view.Choreographer;
import android.view.InputDevice;
import android.view.KeyEvent;
import android.view.MotionEvent;
import android.view.SurfaceView;
import android.view.WindowManager;
import android.widget.FrameLayout;

import java.io.File;

public class ExampleGameActivity extends Activity implements Choreographer.FrameCallback, TouchControlsView.Listener {
    TouchControlsView touch;
    final TouchControlsView.State state = new TouchControlsView.State();
    boolean running;

    @Override protected void onCreate(Bundle b) {
        super.onCreate(b);
        getWindow().addFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON);
        /* Every touch raised the display to its top refresh rate for as long as a finger stayed down (Samsung, Android 16):
         * with touch controls that is the whole session, and the phone ran warm. Android 15 lets an app turn that off. */
        if (Build.VERSION.SDK_INT >= 35) getWindow().setFrameRateBoostOnTouchEnabled(false);
        TouchLayoutEditorActivity.fullScreen(this);

        FrameLayout root = new FrameLayout(this);
        root.addView(new SurfaceView(this), new FrameLayout.LayoutParams(-1, -1));      /* the game draws here */
        touch = new TouchControlsView(this, new File(new File(getExternalFilesDir(null), "config"), "controls.ini"));
        touch.setListener(this);
        root.addView(touch, new FrameLayout.LayoutParams(-1, -1));
        setContentView(root);
    }
    @Override public void onWindowFocusChanged(boolean focus) { super.onWindowFocusChanged(focus); if (focus) TouchLayoutEditorActivity.fullScreen(this); }

    @Override protected void onResume() { super.onResume(); running = true; Choreographer.getInstance().postFrameCallback(this); }
    @Override protected void onPause() { super.onPause(); running = false; }

    /* Once a display frame: the controls' state to the game. A game with its own input thread may call touch.read() there instead. */
    @Override public void doFrame(long frameTimeNanos) {
        if (!running) return;
        touch.read(state);
        nativeInput(state.buttons, state.lx, state.ly, state.rx, state.ry, state.shake);
        Choreographer.getInstance().postFrameCallback(this);
    }

    /* The game's input entry. For example, in C:
     *   JNIEXPORT void JNICALL Java_com_example_touch_ExampleGameActivity_nativeInput(JNIEnv *e, jobject o, jlong buttons,
     *       jfloat lx, jfloat ly, jfloat rx, jfloat ry, jboolean shake) { ... player 1's pad ... }
     * and here: static { System.loadLibrary("mygame"); }  native void nativeInput(...); */
    void nativeInput(long buttons, float lx, float ly, float rx, float ry, boolean shake) {
        if (buttons != 0 || lx != 0 || ly != 0 || rx != 0 || ry != 0 || shake)
            Log.d("touch", String.format("buttons %x  left %.2f %.2f  right %.2f %.2f  shake %b", buttons, lx, ly, rx, ry, shake));
    }

    /* A controller in use: with touch = auto the controls step aside until the next touch. Pass the events on to the game too. */
    @Override public boolean dispatchKeyEvent(KeyEvent e) {
        int s = e.getSource();
        if ((s & InputDevice.SOURCE_GAMEPAD) == InputDevice.SOURCE_GAMEPAD || (s & InputDevice.SOURCE_JOYSTICK) == InputDevice.SOURCE_JOYSTICK) touch.controllerUsed();
        return super.dispatchKeyEvent(e);
    }
    @Override public boolean dispatchGenericMotionEvent(MotionEvent e) {
        if ((e.getSource() & InputDevice.SOURCE_JOYSTICK) == InputDevice.SOURCE_JOYSTICK) touch.controllerUsed();
        return super.dispatchGenericMotionEvent(e);
    }

    @Override public void onExit() { finish(); }      /* the EXIT button: the original opens its in-game menu here */
}
