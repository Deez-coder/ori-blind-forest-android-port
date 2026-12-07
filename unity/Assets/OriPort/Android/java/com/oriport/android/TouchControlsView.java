/* TouchControlsView - SMO Android Port's touch controls as one Android View: put it over the game's surface, read its
 * state once a frame and hand that to the game as a controller.
 *
 * What a finger does (as in the original, runtime/android/nnpad_android.c):
 *   - on a button: holds that button (a little generous: 1.25 radii). Sliding over A B X Y presses the one under the finger.
 *   - elsewhere on the left side: a floating left stick where the finger lands (its full throw is one ring radius);
 *   - elsewhere on the right side: the camera. camera_touch = stick (default): a floating right stick, held off its
 *     centre the camera keeps turning; camera_touch = drag: the right stick follows the finger's movement.
 *     The line between the two sides is between the two sticks' resting places, moved 0.10 of the width to the right.
 *   - the small ring at the top centre: switches the controls off and on (touch = off / auto, saved in controls.ini);
 *     while off, touches reach the game no more and only the ring stays, faint.
 *   - SHAKE: State.shake is true while held (the original turned that into a short swing of the motion sensors).
 *   - EXIT: Listener.onExit (the original opens its in-game menu).
 * touch = auto: the controls hide while a controller is in use (call controllerUsed()) and come back at the next touch.
 *
 * Settings, from <files>/config/controls.ini (read at start and again when the file changes, about once a second):
 *   touch = auto | on | off   touch_opacity = 0.1..1 (0.45)   touch_scale = 0.6..1.6 (1.0)
 *   camera_touch = stick | drag   camera_speed = 0.2..4 (1.0)   pos_<KEY> = x y size (TouchLayout)
 *
 * Threads: touches arrive on the UI thread; read() may be called from any thread (the game's input poll). Draws only when
 * something changed (a touch, a setting), so it costs nothing while nobody touches the screen.
 * Taken from SMO Android Port, 2026-11. */
package com.oriport.android;

import android.content.Context;
import android.graphics.Canvas;
import android.view.MotionEvent;
import android.view.View;

import java.io.File;

public class TouchControlsView extends View {
    /* What the controls hold, as a controller would report it. Sticks -1..1 with y UP positive (as Switch sticks). */
    public static final class State {
        public long buttons;                       /* 1L << TouchLayout.B_* */
        public float lx, ly, rx, ry;
        public boolean shake;
    }
    public interface Listener {
        void onExit();                             /* the EXIT button: open the game's menu, or ask to leave */
        default void onToggle(boolean on) { }      /* the on/off ring */
    }

    final TouchLayout layout = new TouchLayout();
    final TouchRenderer draw = new TouchRenderer();
    final Ini ini;
    Listener listener;

    /* settings */
    int touchMode;                                 /* 0 auto, 1 always, 2 off */
    boolean cameraStick = true;
    float opacity = 0.45f, scale = 1f, camera = 1f;
    long iniTime = -1, iniCheckedAt;

    /* fingers: kind 1 left stick, 2 camera, 3 button, 4 the on/off ring, 5 ignored (controls off) */
    static final class Finger { int id, kind, button; float x0, y0, x, y, px, py; }
    final Finger[] fingers = new Finger[10];
    float aspect = 16f / 9f, camX, camY;
    long lastTouch, lastPad;

    public TouchControlsView(Context c, File controlsIni) {
        super(c);
        for (int i = 0; i < fingers.length; i++) fingers[i] = new Finger();
        ini = new Ini(controlsIni);
        reload();
    }
    public void setListener(Listener l) { listener = l; }

    /* ------------------------------------------------------------ settings */
    public synchronized void reload() {
        String t = ini.get("touch", "auto");
        touchMode = "off".equalsIgnoreCase(t) ? 2 : "on".equalsIgnoreCase(t) ? 1 : 0;
        opacity = TouchLayout.clamp(TouchLayout.num(ini.get("touch_opacity", "0.45"), 0.45f), 0.1f, 1f);
        scale = TouchLayout.clamp(TouchLayout.num(ini.get("touch_scale", "1.0"), 1f), 0.6f, 1.6f);
        camera = TouchLayout.clamp(TouchLayout.num(ini.get("camera_speed", "1.0"), 1f), 0.2f, 4f);
        cameraStick = !"drag".equalsIgnoreCase(ini.get("camera_touch", "stick"));
        layout.load(ini);
        iniTime = ini.file.lastModified();
        postInvalidate();
    }
    void reloadIfChanged() {                       /* the launcher or the editor may change the file while the game runs */
        long now = System.currentTimeMillis();
        if (now - iniCheckedAt < 1000) return;
        iniCheckedAt = now;
        if (ini.file.lastModified() != iniTime) reload();
    }

    /* A controller sent input: with touch = auto the controls hide until the next touch. */
    public synchronized void controllerUsed() {
        boolean was = visible();
        lastPad = System.currentTimeMillis();
        if (was && !visible()) postInvalidate();
    }
    synchronized boolean visible() { return touchMode == 1 || (touchMode == 0 && lastTouch >= lastPad); }

    /* ------------------------------------------------------------ geometry (window parts; radii in parts of the height) */
    float distH(float ax, float ay, float bx, float by) { float dx = (ax - bx) * aspect, dy = ay - by; return (float) Math.sqrt(dx * dx + dy * dy); }
    float stickR(int s) { return layout.radius(s == 0 ? TouchLayout.LSTICK : TouchLayout.RSTICK, scale); }
    int stickSide(float x) {                       /* 1 the left stick, 2 the camera */
        float a = layout.x[TouchLayout.LSTICK], b = layout.x[TouchLayout.RSTICK], mid = (a + b) * 0.5f;
        return a <= b ? (x < mid + 0.10f ? 1 : 2) : (x > mid - 0.10f ? 1 : 2);
    }
    int hitButton(float x, float y) {
        int best = -1; float bd = 1e9f;
        for (int i = 0; i < TouchLayout.NBUTTONS; i++) {
            if (TouchLayout.HIDDEN[i]) continue;       /* OriPort: controls the game doesn't use */
            float d = distH(x, y, layout.x[i], layout.y[i]), r = layout.radius(i, scale) * 1.25f;
            if (d < r && d < bd) { bd = d; best = i; }
        }
        return best;
    }
    boolean isFace(int i) { return i >= 0 && TouchLayout.BIT[i] <= TouchLayout.B_Y; }

    @Override protected void onSizeChanged(int w, int h, int ow, int oh) { if (h > 0) aspect = (float) w / h; }

    /* ------------------------------------------------------------ touches */
    @Override public boolean onTouchEvent(MotionEvent e) {
        int kind = e.getActionMasked(), idx = e.getActionIndex();
        float W = getWidth(), H = getHeight();
        boolean exit = false, toggled = false;
        synchronized (this) {
            lastTouch = System.currentTimeMillis();
            for (int i = 0; i < e.getPointerCount(); i++) {
                int id = e.getPointerId(i);
                float x = e.getX(i) / W, y = e.getY(i) / H;
                boolean down = !(kind == MotionEvent.ACTION_CANCEL || ((kind == MotionEvent.ACTION_UP || kind == MotionEvent.ACTION_POINTER_UP) && i == idx));
                Finger f = null;
                for (Finger g : fingers) if (g.kind != 0 && g.id == id) f = g;
                if (!down) { if (f != null) f.kind = 0; continue; }
                if (f == null) {                   /* a new finger */
                    for (Finger g : fingers) if (g.kind == 0) { f = g; break; }
                    if (f == null) continue;
                    f.id = id; f.x0 = f.x = f.px = x; f.y0 = f.y = f.py = y;
                    int b = hitButton(x, y);
                    if (distH(x, y, TouchLayout.TOGGLE_X, TouchLayout.TOGGLE_Y) < TouchLayout.TOGGLE_R * scale * 1.6f) {
                        f.kind = 4;
                        touchMode = touchMode == 2 ? 0 : 2;
                        toggled = true;
                    } else if (touchMode == 2) f.kind = 5;
                    else if (b >= 0) { f.kind = 3; f.button = b; exit |= TouchLayout.BIT[b] == TouchLayout.B_EXIT; }
                    else f.kind = stickSide(x);
                } else {
                    f.x = x; f.y = y;
                    if (f.kind == 3 && isFace(f.button)) { int b = hitButton(x, y); if (isFace(b)) f.button = b; }
                }
            }
        }
        if (toggled) {
            ini.set("touch", touchMode == 2 ? "off" : "auto");
            iniTime = ini.file.lastModified();
            if (listener != null) listener.onToggle(touchMode != 2);
        }
        if (exit && listener != null) listener.onExit();
        invalidate();
        return true;
    }

    /* ------------------------------------------------------------ the state, once a game frame */
    public synchronized State read(State o) {
        if (o == null) o = new State();
        reloadIfChanged();
        o.buttons = 0; o.lx = o.ly = o.rx = o.ry = 0; o.shake = false;
        float cx = 0, cy = 0;
        for (Finger f : fingers) {
            if (f.kind == 3) {
                int bit = TouchLayout.BIT[f.button];
                if (bit == TouchLayout.B_SHAKE) o.shake = true;
                else if (bit <= TouchLayout.B_DOWN) o.buttons |= 1L << bit;
            } else if (f.kind == 1) {
                float[] d = deflect(f, stickR(0));
                o.lx = d[0]; o.ly = -d[1];
            } else if (f.kind == 2 && cameraStick) {           /* the camera stick: its deflection */
                float[] d = deflect(f, stickR(1));
                float k = Math.min(camera, 1f);
                if (d[2] > 0.08f) { cx = d[0] * k; cy = d[1] * k; }
            } else if (f.kind == 2) {                          /* the camera: the finger's movement since the last read */
                cx += (f.x - f.px) * aspect * 40f * camera;
                cy += (f.y - f.py) * 40f * camera;
                f.px = f.x; f.py = f.y;
            }
        }
        if (cameraStick) { camX = cx; camY = cy; }
        else { camX = camX * 0.5f + cx * 0.5f; camY = camY * 0.5f + cy * 0.5f; }
        float c0 = Math.max(-1f, Math.min(1f, camX)), c1 = Math.max(-1f, Math.min(1f, camY));
        if (Math.abs(c0) > 0.02f || Math.abs(c1) > 0.02f) { o.rx = c0; o.ry = -c1; }
        return o;
    }
    /* a stick finger's deflection: x, y (y down) clamped to the unit circle, and its length */
    float[] deflect(Finger f, float r) {
        float dx = (f.x - f.x0) * aspect / r, dy = (f.y - f.y0) / r, m = (float) Math.sqrt(dx * dx + dy * dy);
        if (m > 1) { dx /= m; dy /= m; }
        return new float[]{dx, dy, m};
    }

    /* ------------------------------------------------------------ drawing */
    @Override protected void onDraw(Canvas c) {
        float W = getWidth(), H = getHeight();
        int mode; boolean show; float op;
        long held = 0;
        float[][] stick = new float[2][4];                     /* base x, y, knob x, y (window parts) */
        boolean[] stickHeld = new boolean[2];
        synchronized (this) {
            mode = touchMode; show = visible(); op = opacity;
            for (Finger f : fingers) if (f.kind == 3) held |= 1L << f.button;
            for (int s = 0; s < 2; s++) {
                int k = s == 0 ? TouchLayout.LSTICK : TouchLayout.RSTICK;
                float bx = layout.x[k], by = layout.y[k], kx = bx, ky = by, r = stickR(s);
                for (Finger f : fingers) if (f.kind == s + 1) {
                    bx = f.x0; by = f.y0;
                    float dx = (f.x - bx) * aspect, dy = f.y - by, m = (float) Math.sqrt(dx * dx + dy * dy);
                    if (m > r) { dx *= r / m; dy *= r / m; }
                    kx = bx + dx / aspect; ky = by + dy; stickHeld[s] = kx != bx || ky != by;
                }
                stick[s][0] = bx; stick[s][1] = by; stick[s][2] = kx; stick[s][3] = ky;
            }
        }
        draw.ring(c, TouchLayout.TOGGLE_X * W, TouchLayout.TOGGLE_Y * H, TouchLayout.TOGGLE_R * scale * H, op, mode != 2 ? 0xE6 : 0x73);
        if (!show) return;
        for (int i = 0; i < TouchLayout.NBUTTONS; i++)
            if (!TouchLayout.HIDDEN[i]) draw.button(c, TouchLayout.ICON[i], layout.x[i] * W, layout.y[i] * H, layout.radius(i, scale) * H, op, (held >> i & 1) != 0);
        for (int s = 0; s < 2; s++) {
            if (s == 1 && !cameraStick) continue;
            float r = stickR(s) * H;
            draw.ring(c, stick[s][0] * W, stick[s][1] * H, r, op, TouchRenderer.BASE_GREY);
            draw.button(c, s == 0 ? 18 : 19, stick[s][2] * W, stick[s][3] * H, r * TouchLayout.KNOB, op, stickHeld[s]);
        }
    }
}
