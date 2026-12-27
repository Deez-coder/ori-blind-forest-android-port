/* SpeedHint - tells Android how long the game's threads work on each frame and how long they may (PerformanceHintManager, Android 12+), so it can
 * raise the processor's speed, or move the threads to faster cores, before frames come late. Phones otherwise react to load only after a while:
 * fine standing still, slow when Ori starts to run. Phones without support ignore it (no session). GPL-3.0-or-later. */
package com.oriport.android;

import android.content.Context;
import android.os.Build;
import android.os.PerformanceHintManager;
import android.util.Log;

import java.io.BufferedReader;
import java.io.File;
import java.io.FileReader;

final class SpeedHint {
    private Object session;                                  /* PerformanceHintManager.Session; Object for Android 8-11 */
    private int tries, fps;
    private long next;

    /* Saving power (Android 15+; graphics.ini power_saving = on, off by default: no gain measured on an S24 Ultra): as long as the frames are done in time, the phone may choose slower, cooler cores. More than one frame in 20 over
     * the target within 5 s ends that for half a minute. */
    private final boolean maySave;
    SpeedHint(boolean maySave) { this.maySave = maySave; }
    private boolean saving;
    private int frames, late;
    private long until, window;
    private void savePower(PerformanceHintManager.Session s, long now, int workUs) {
        if (!maySave || Build.VERSION.SDK_INT < 35) return;
        frames++;
        if (workUs * 1000L > target(fps)) late++;
        if (window == 0) window = now + 5_000_000_000L;
        if (now < window) return;
        boolean slow = late * 20 > frames;
        if (slow) until = now + 30_000_000_000L;
        boolean save = !slow && now >= until;
        if (save != saving) { s.setPreferPowerEfficiency(save); saving = save; Log.i("OriPort", "speed hint: " + (save ? "saving power" : "full speed, " + late + " of " + frames + " frames late")); }
        frames = late = 0; window = now + 5_000_000_000L;
    }

    /* Called once a display frame on the UI thread. workUs: the longer of the game's two busy threads in its last frame, 0 = nothing new. */
    void frame(Context c, long now, int workUs, int targetFps) {
        if (Build.VERSION.SDK_INT < 31 || targetFps <= 0) return;
        try {
            if (session == null) {
                if (tries >= 10 || now < next) return;
                next = now + 2_000_000_000L; tries++;
                start(c, targetFps);
                return;
            }
            PerformanceHintManager.Session s = (PerformanceHintManager.Session) session;
            if (targetFps != fps) { fps = targetFps; s.updateTargetWorkDuration(target(fps)); }
            if (workUs > 0) { s.reportActualWorkDuration(workUs * 1000L); savePower(s, now, workUs); }
        } catch (Throwable t) { Log.w("OriPort", "speed hint stopped: " + t); close(); tries = 10; }
    }
    private static long target(int fps) { return 1_000_000_000L / fps * 85 / 100; }     /* a little early, or it only reacts once frames are late */

    private void start(Context c, int targetFps) {
        int main = 0, gfx = 0;
        File[] all = new File("/proc/self/task").listFiles();
        if (all == null) return;
        for (File t : all) {
            String name;
            try (BufferedReader r = new BufferedReader(new FileReader(new File(t, "comm")))) { name = r.readLine(); } catch (java.io.IOException e) { continue; }
            if (name == null) continue;
            if (name.equals("UnityMain")) main = Integer.parseInt(t.getName());
            else if (name.startsWith("UnityGfxDevice")) gfx = Integer.parseInt(t.getName());
        }
        if (main == 0 || gfx == 0 && tries < 5) return;       /* not started yet */
        PerformanceHintManager m = (PerformanceHintManager) c.getSystemService(Context.PERFORMANCE_HINT_SERVICE);
        session = m == null ? null : m.createHintSession(gfx == 0 ? new int[]{main} : new int[]{main, gfx}, target(targetFps));
        fps = targetFps;
        Log.i("OriPort", "speed hint: " + (session == null ? "this phone has none" : "on, " + targetFps + " fps, threads " + main + " and " + gfx));
        if (session == null) tries = 10;
    }

    void close() {
        if (session != null && Build.VERSION.SDK_INT >= 31) try { ((PerformanceHintManager.Session) session).close(); } catch (Throwable ignored) { }
        session = null;
    }
}
