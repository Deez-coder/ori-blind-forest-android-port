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
import android.view.Display;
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
    public static volatile float sScreenRate;                /* the screen's rate in Hz (OriPortFrameRate.cs) */
    /* Written by OriPortAndroid.cs each frame: how long the game worked on it (microseconds), and the frame rate it aims at (SpeedHint). */
    public static volatile int sWorkUs, sTargetFps;
    public static volatile String sDataRoot;
    public static volatile String sConfigDir;

    static android.content.Context sApp;
    private static long sCpu, sWall;

    /* For the performance overlay (called from the game's thread): memory this game uses and what is free, in MB, the
     * battery's temperature, how hot Android says the phone is, and processor use (100 = one core). */
    public static String stats() {
        long used = 0;
        try (java.io.BufferedReader r = new java.io.BufferedReader(new java.io.FileReader("/proc/self/status"))) {
            for (String l; (l = r.readLine()) != null; ) if (l.startsWith("VmRSS:")) { used = Long.parseLong(l.replaceAll("\\D", "")) / 1024; break; }
        } catch (java.io.IOException ignored) { }
        android.app.ActivityManager.MemoryInfo m = new android.app.ActivityManager.MemoryInfo();
        ((android.app.ActivityManager) sApp.getSystemService(ACTIVITY_SERVICE)).getMemoryInfo(m);
        Intent b = sApp.registerReceiver(null, new android.content.IntentFilter(Intent.ACTION_BATTERY_CHANGED));
        float temp = b == null ? 0 : b.getIntExtra(android.os.BatteryManager.EXTRA_TEMPERATURE, 0) / 10f;
        String[] heat = {"", "warm", "hot", "very hot", "too hot", "too hot", "too hot"};
        int h = Build.VERSION.SDK_INT >= 29 ? ((android.os.PowerManager) sApp.getSystemService(POWER_SERVICE)).getCurrentThermalStatus() : 0;
        long cpu = android.os.Process.getElapsedCpuTime(), wall = android.os.SystemClock.elapsedRealtime();
        long use = sWall == 0 || wall == sWall ? 0 : (cpu - sCpu) * 100 / (wall - sWall);
        sCpu = cpu; sWall = wall;
        return used + "|" + (m.availMem >> 20) + "|" + temp + "|" + heat[Math.max(0, Math.min(h, 6))] + "|" + use;
    }

    TouchControlsView touch;
    final TouchControlsView.State state = new TouchControlsView.State();
    Gamepad pad;
    boolean running;
    SpeedHint hint;

    @Override protected void onCreate(Bundle b) {
        String root = getIntent() != null ? getIntent().getStringExtra(EXTRA_DATA_ROOT) : null;
        sApp = getApplicationContext();
        File ext = getExternalFilesDir(null);
        sDataRoot = root != null ? root : (ext != null ? new File(ext, "game").getAbsolutePath() : null);
        File config = new File(ext, "config");
        config.mkdirs();
        sConfigDir = config.getAbsolutePath();
        /* The touch controls are painted by the graphics chip, not by the processor, which the game needs. Unity's build writes
         * hardwareAccelerated="false" into the manifest for this activity whatever ours says, so it is asked for here, before the window has content. */
        getWindow().setFlags(WindowManager.LayoutParams.FLAG_HARDWARE_ACCELERATED, WindowManager.LayoutParams.FLAG_HARDWARE_ACCELERATED);
        super.onCreate(b);

        getWindow().addFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON);
        /* With touch controls a finger is down the whole session; Android 15+ would keep the display at its top refresh
         * rate meanwhile (seen on Samsung). Kit lesson. */
        if (Build.VERSION.SDK_INT >= 35) getWindow().setFrameRateBoostOnTouchEnabled(false);

        askForSixty();

        touch = new TouchControlsView(this, new File(config, "controls.ini"), new File(ext, "icons"));
        File icons = new File(ext, "icons");
        new Thread(() -> new TouchRenderer(icons).writePrompts(new File(icons, "prompts"))).start();
        touch.setListener(this);
        pad = new Gamepad(this, touch::controllerGone);
        FrameLayout over = new FrameLayout(this);
        touch.addTo(over);
        addContentView(over, new FrameLayout.LayoutParams(-1, -1));
        touch.postDelayed(() -> android.util.Log.i("OriPort", "touch controls painted by the " + (touch.isHardwareAccelerated() ? "graphics chip" : "processor")), 3000);
        if (!"off".equalsIgnoreCase(new Ini(new File(config, "graphics.ini")).get("speed_hint", "on"))) hint = new SpeedHint();
    }

    private long rateRead;

    /* The game runs at 60 fps. A screen at 144 or 90 Hz can't show that evenly (OriPortFrameRate.cs), so ask for 60 Hz, or 120. Only a wish:
     * some makers ignore it. */
    private void askForSixty() {
        Display d = getWindowManager().getDefaultDisplay();
        Display.Mode now = d.getMode(), best = null;
        for (Display.Mode m : d.getSupportedModes()) {
            if (m.getPhysicalWidth() != now.getPhysicalWidth() || m.getPhysicalHeight() != now.getPhysicalHeight()) continue;
            float r = m.getRefreshRate();
            if (Math.abs(r - 60f) > 1f && Math.abs(r - 120f) > 1f) continue;
            if (best == null || r < best.getRefreshRate()) best = m;
        }
        if (best == null) return;
        WindowManager.LayoutParams p = getWindow().getAttributes();
        p.preferredDisplayModeId = best.getModeId();
        getWindow().setAttributes(p);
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
        if (frameTimeNanos - rateRead > 500_000_000L) { rateRead = frameTimeNanos; sScreenRate = getWindowManager().getDefaultDisplay().getRefreshRate(); }
        if (hint != null) { int us = sWorkUs; sWorkUs = 0; hint.frame(this, frameTimeNanos, us, sTargetFps); }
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

    @Override protected void onDestroy() { if (hint != null) hint.close(); pad.close(this); super.onDestroy(); }
}
