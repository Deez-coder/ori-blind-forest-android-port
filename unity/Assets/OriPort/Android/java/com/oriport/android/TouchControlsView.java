/* TouchControlsView - Ori's touch controls, as one Android View over the game.
 *
 * The game says what is going on (setUi: OriPortTouchState.cs, every frame), and the controls follow it:
 *   - in play: a stick on the left (it appears where the finger lands and stays there), and a button for each ability Ori has (a button appears when the ability
 *     does, or when there is something to use it on). Bash and Light Burst aim by dragging on the button itself. Charge
 *     Jump: hold, let go to jump. Stomp pushes the stick straight down. Pause held for a second opens the layout editor;
 *   - in menus and on the map the buttons step aside: a tap is a click where the finger is, a swipe moves the selection,
 *     on the map a drag scrolls and two fingers zoom; Back (and a tick, and the save slots' copy and delete) stay.
 * touch = auto: the buttons hide while a controller is in use (controllerUsed()) and come back at the next touch.
 *
 * Settings, from <files>/config/controls.ini (read at start and again when the file changes, about once a second):
 *   stick_fixed = off | on (on: the stick stays at its place in the layout and is steered from its middle; a touch must start near it)
 *   touch_motion = on | off (off: the stick and the buttons stay as they are while touched)
 *   touch = auto | on | off   touch_opacity = 0.1..1 (0.8)   touch_scale = 0.6..1.6 (1.0)   pos_<KEY> = x y size (TouchLayout)
 *
 * Threads: touches arrive on the UI thread; read() may be called from any thread. A press is held at least 70 ms, so the
 * game (60 steps a second) never misses a quick tap. GPL-3.0-or-later.
 *
 * Drawing: this view covers the screen, so it repaints only when a button appears, goes or is pressed (refresh()). The stick, which moves
 * with the finger all the time Ori runs, is two small views of its own (Part) that are only moved. Until 1.0.1 every touch movement
 * repainted the whole screen, and without hardware acceleration: the processor's work, while it was busiest. */
package com.oriport.android;

import android.content.Context;
import android.graphics.Canvas;
import android.os.SystemClock;
import android.view.MotionEvent;
import android.view.View;
import android.widget.FrameLayout;

import java.io.File;

public class TouchControlsView extends View {
    /* What the controls hold. Buttons: the game's numbers, d-pad 16..19, 24 = the mouse button. Sticks -1..1, up positive.
     * cursorX/Y: the pointer, parts of the window from the bottom left. wheel: adds up (pinches on the map). */
    public static final class State { public int buttons; public float lx, ly, cursorX = 0.5f, cursorY = 0.5f, wheel; }
    public interface Listener { void onEditLayout(); }

    /* setUi's bits (OriPortTouchState.cs writes them) */
    static final int MODE = 7, MENU = 0, GAME = 1, MAPS = 2, STORY = 3;
    static final int AIM_BASH = 1 << 3, AIM_BURST = 1 << 4, CHARGED = 1 << 5, CLIMBING = 1 << 6, CAREFUL = 1 << 7;
    static final int SHOW_SHIFT = 8, SLOTS = 1 << 20, NAV = 1 << 21, RESUME = 1 << 22;
    static final int DPAD_UP = 16, DPAD_DOWN = 17, DPAD_LEFT = 18, DPAD_RIGHT = 19, MOUSE = 24;

    static final long MIN_PRESS = 70, CLICK = 90, JUMP_HOLD = 130, EDIT_HOLD = 1000;
    static final float SLOP = 0.03f, SWIPE = 0.11f;          /* window heights: what makes a touch a swipe; one step of one */

    final TouchLayout layout = new TouchLayout();
    final TouchRenderer draw;
    final Ini ini;
    Listener listener;

    boolean showAll;                                         /* every button in play, whether Ori has the ability or not */
    int touchMode;                                           /* 0 auto, 1 always, 2 off */
    float opacity = 0.8f, scale = 1f;
    boolean motion = true, fixed;
    static final float NEAR = 1.7f;                          /* a fixed stick takes touches this far from its middle, in parts of its ring */
    long iniTime = -1, iniCheckedAt;
    int ui;

    /* fingers: kind 1 the stick, 2 a button, 3 a menu touch, 4 ignored */
    static final class Finger { int id, kind, button; float x0, y0, x, y; long down; boolean swiped, cancelled; }
    final Finger[] fingers = new Finger[10];
    final long[] until = new long[TouchLayout.TOTAL];        /* a let-go button still counts as held until then */
    long clickFrom, clickUntil, chargeJumpUntil;
    final int[] swipes = new int[8];
    int swipeBit, swipeCount;
    long swipeUntil, swipeNext;
    float curX = 0.5f, curY = 0.5f, wheel, pinch = -1, aspect = 19.5f / 9f;
    long lastTouch, lastPad;

    public TouchControlsView(Context c, File controlsIni, File iconDir) {
        super(c);
        for (int i = 0; i < fingers.length; i++) fingers[i] = new Finger();
        draw = new TouchRenderer(iconDir);
        ini = new Ini(controlsIni);
        base = new Part(c, false); knob = new Part(c, true);
        reload();
    }

    /* Puts the controls over the game: the stick's parts under this view, which gets the touches. */
    public void addTo(FrameLayout f) {
        f.addView(base, new FrameLayout.LayoutParams(1, 1));
        f.addView(knob, new FrameLayout.LayoutParams(1, 1));
        f.addView(this, new FrameLayout.LayoutParams(-1, -1));
    }

    /* The stick's ring, or its knob. */
    final class Part extends View {
        final boolean isKnob; boolean held; float r; int side;
        Part(Context c, boolean k) { super(c); isKnob = k; setVisibility(INVISIBLE); }
        @Override public boolean hasOverlappingRendering() { return false; }    /* see-through without an extra layer */
        @Override protected void onDraw(Canvas c) {
            float m = side / 2f;
            if (isKnob) draw.button(c, TouchRenderer.KNOB, m, m, r, 1f, held); else draw.stickBase(c, m, m, r, 1f);
        }
        void put(float cx, float cy, float radius, float op, boolean h) {
            int s = (int) Math.ceil(radius * 2f * (isKnob ? TouchRenderer.PAD : 1.06f)) + 4;
            if (s != side) { side = s; android.view.ViewGroup.LayoutParams p = getLayoutParams(); if (p != null) { p.width = p.height = s; setLayoutParams(p); } }
            if (radius != r || h != held) { r = radius; held = h; invalidate(); }
            setTranslationX(Math.round(cx - s / 2f)); setTranslationY(Math.round(cy - s / 2f));
            setAlpha(op);
            if (getVisibility() != VISIBLE) setVisibility(VISIBLE);
        }
        void hide() { if (getVisibility() == VISIBLE) setVisibility(INVISIBLE); }
    }
    final Part base, knob;

    /* What the buttons look like now, as a number: a repaint only when it changes. */
    private long painted = -1;
    private int looks;                                       /* goes up when the settings or the window change */
    private long look() {
        long s = looks * 31L + (painting() ? 1 : 0);
        int seen = 0, held = 0, aim = aim();
        for (int i = 0; i < TouchLayout.TOTAL; i++) if (i != TouchLayout.STICK && shown(i)) seen |= 1 << i;
        for (Finger f : fingers) if (f.kind == 2 && (motion || f.button == aim)) {
            held |= 1 << f.button;
            if (f.button == aim) s = s * 31 + Float.floatToIntBits(f.x) * 17L + Float.floatToIntBits(f.y);   /* the aiming knob follows the finger */
        }
        s = s * 31 + seen; s = s * 31 + held; s = s * 31 + aim;
        return s * 31 + (ui & CLIMBING);
    }
    boolean painting() { return visible() || touchMode == 2 && menu(ui); }

    private final Runnable stick = this::placeStick;
    synchronized void refresh() {
        long now = look();
        if (now != painted) { painted = now; postInvalidate(); }
        if (android.os.Looper.myLooper() == android.os.Looper.getMainLooper()) placeStick(); else post(stick);
    }
    synchronized void placeStick() {
        float W = getWidth(), H = getHeight();
        if (W <= 0 || !painting() || !shown(TouchLayout.STICK)) { base.hide(); knob.hide(); return; }
        float r = layout.radius(TouchLayout.STICK, scale) * H, cx = layout.x[TouchLayout.STICK] * W, cy = layout.y[TouchLayout.STICK] * H, kx = cx, ky = cy;
        Finger on = null;
        if (motion) for (Finger f : fingers) if (f.kind == 1) on = f;
        if (on != null) {                                    /* the base stays where the finger landed; the knob stays inside it */
            cx = on.x0 * W; cy = on.y0 * H;
            float dx = on.x * W - cx, dy = on.y * H - cy, m = (float) Math.sqrt(dx * dx + dy * dy), k = m > r ? r / m : 1f;
            kx = cx + dx * k; ky = cy + dy * k;
        }
        float op = aim() < 0 ? opacity : opacity * 0.3f;
        base.put(cx, cy, r, op, false);
        knob.put(kx, ky, r * TouchLayout.KNOB, op, on != null);
    }
    public void setListener(Listener l) { listener = l; }

    /* ------------------------------------------------------------ settings */
    public synchronized void reload() {
        String t = ini.get("touch", "auto");
        touchMode = "off".equalsIgnoreCase(t) ? 2 : "on".equalsIgnoreCase(t) ? 1 : 0;
        showAll = "on".equalsIgnoreCase(ini.get("show_all", "off"));
        opacity = TouchLayout.clamp(TouchLayout.num(ini.get("touch_opacity", "0.8"), 0.8f), 0.1f, 1f);
        scale = TouchLayout.clamp(TouchLayout.num(ini.get("touch_scale", "1.0"), 1f), 0.6f, 1.6f);
        layout.load(ini);
        layout.setAspect(aspect);
        motion = !"off".equalsIgnoreCase(ini.get("touch_motion", "on"));
        fixed = "on".equalsIgnoreCase(ini.get("stick_fixed", "off"));
        iniTime = ini.file.lastModified();
        looks++;
        refresh();
    }
    void reloadIfChanged() {
        long now = System.currentTimeMillis();
        if (now - iniCheckedAt < 1000) return;
        iniCheckedAt = now;
        if (ini.file.lastModified() != iniTime) reload();
    }

    public synchronized void controllerUsed() {
        lastPad = SystemClock.uptimeMillis();
        refresh();
    }
    /* The controller was disconnected: the buttons come back. */
    public synchronized void controllerGone() { lastPad = 0; refresh(); }
    synchronized boolean visible() { return touchMode == 1 || (touchMode == 0 && lastTouch >= lastPad); }

    static boolean menu(int u) { int m = u & MODE; return m == MENU || m == MAPS; }

    /* What the game is doing. Going in or out of a menu lets go of everything: those fingers meant something else. */
    public synchronized void setUi(int u) {
        if (u == ui) return;
        if (menu(u) != menu(ui)) {
            for (Finger f : fingers) if (f.kind != 0 && !(f.kind == 2 && f.button == TouchLayout.PAUSE)) f.kind = 4;
            clickUntil = chargeJumpUntil = swipeUntil = 0; swipeCount = 0; pinch = -1;
        }
        ui = u;
        refresh();
    }
    boolean shown(int i) {
        if (menu(ui)) {
            if ((ui & RESUME) != 0) return i == TouchLayout.JUMP;   /* "Game paused: press [jump] to resume" (any touch does) */
            if ((ui & NAV) == 0) return false;
            switch (i) {
                case TouchLayout.BACK: case TouchLayout.OK: return true;
                case TouchLayout.COPY: case TouchLayout.DELETE: return (ui & SLOTS) != 0;
                case TouchLayout.LEGEND: case TouchLayout.FOCUS: return (ui & MODE) == MAPS;
                default: return false;
            }
        }
        if (touchMode == 2) return false;
        if (showAll) return i < TouchLayout.N;
        if ((ui & MODE) == STORY) return i == TouchLayout.JUMP || i == TouchLayout.PAUSE || i == TouchLayout.STICK;
        return i < TouchLayout.N && (i == TouchLayout.STICK || (ui >> (SHOW_SHIFT + i) & 1) != 0);
    }

    /* ------------------------------------------------------------ geometry */
    float distH(float ax, float ay, float bx, float by) { float dx = (ax - bx) * aspect, dy = ay - by; return (float) Math.sqrt(dx * dx + dy * dy); }
    int hitButton(float x, float y) {
        int best = -1; float bd = 1e9f;
        for (int i = 0; i < TouchLayout.TOTAL; i++) {
            if (i == TouchLayout.STICK || !shown(i)) continue;
            float r = layout.radius(i, scale), d = distH(x, y, layout.x[i], layout.y[i]);
            if (d < r * 1.22f && d / r < bd) { bd = d / r; best = i; }
        }
        return best;
    }
    /* Buttons a finger may slide between without lifting. */
    static boolean slides(int i) { return i == TouchLayout.JUMP || i == TouchLayout.FLAME || i == TouchLayout.DASH || i == TouchLayout.STOMP; }

    @Override protected void onSizeChanged(int w, int h, int ow, int oh) {
        if (h <= 0) return;
        aspect = (float) w / h;
        synchronized (this) { layout.setAspect(aspect); looks++; }
        refresh();
    }

    /* ------------------------------------------------------------ touches */
    @Override public boolean onTouchEvent(MotionEvent e) {
        int kind = e.getActionMasked(), idx = e.getActionIndex();
        float W = getWidth(), H = getHeight();
        synchronized (this) {
            long now = lastTouch = SystemClock.uptimeMillis();
            if (kind == MotionEvent.ACTION_DOWN) for (Finger g : fingers) g.kind = 0;     /* the first finger: nothing else can still be down */
            for (int i = 0; i < e.getPointerCount(); i++) {
                int id = e.getPointerId(i);
                float x = e.getX(i) / W, y = e.getY(i) / H;
                boolean cancel = kind == MotionEvent.ACTION_CANCEL;
                boolean down = !(cancel || ((kind == MotionEvent.ACTION_UP || kind == MotionEvent.ACTION_POINTER_UP) && i == idx));
                Finger f = null;
                for (Finger g : fingers) if (g.kind != 0 && g.id == id) f = g;
                if (!down) { if (f != null) { if (!cancel) lift(f, now); f.kind = 0; } continue; }
                if (f != null) { f.x = x; f.y = y; moved(f); continue; }
                for (Finger g : fingers) if (g.kind == 0) { f = g; break; }
                if (f == null) continue;
                f.id = id; f.x0 = f.x = x; f.y0 = f.y = y; f.down = now; f.swiped = f.cancelled = false;
                int b = hitButton(x, y);
                if (b >= 0) { f.kind = 2; f.button = b; if (b == TouchLayout.DASH) keepCharge(); }
                else if (menu(ui)) { f.kind = 3; point(f); }
                else startStick(f);
            }
            pinch();
        }
        refresh();
        return true;
    }
    /* One finger steers; another one (a palm, a second thumb) is ignored until the first is lifted. */
    void startStick(Finger f) {
        f.kind = 4;
        if (touchMode == 2) return;
        for (Finger g : fingers) if (g.kind == 1) return;
        float cx = layout.x[TouchLayout.STICK], cy = layout.y[TouchLayout.STICK];
        if (fixed ? distH(f.x, f.y, cx, cy) > layout.radius(TouchLayout.STICK, scale) * NEAR : f.x >= 0.45f) return;
        if (fixed) { f.x0 = cx; f.y0 = cy; }
        f.kind = 1;
    }
    void point(Finger f) { curX = f.x; curY = 1f - f.y; }
    int menuFingers() { int n = 0; for (Finger f : fingers) if (f.kind == 3) n++; return n; }

    void moved(Finger f) {
        if (f.kind == 2) {
            if (slides(f.button)) {
                int b = hitButton(f.x, f.y);
                if (b >= 0 && b != f.button && slides(b)) { f.button = b; if (b == TouchLayout.DASH) keepCharge(); }
            }
            if (f.button == TouchLayout.CHARGE && distH(f.x, f.y, layout.x[f.button], layout.y[f.button]) > layout.radius(f.button, scale) * 2.2f) f.cancelled = true;
        } else if (f.kind == 3) {
            if (!f.swiped && distH(f.x, f.y, f.x0, f.y0) > SLOP) f.swiped = true;
            if (!f.swiped) return;
            if ((ui & MODE) == MAPS) { point(f); return; }   /* the map follows the finger */
            float dx = (f.x - f.x0) * aspect, dy = f.y - f.y0;
            if (Math.max(Math.abs(dx), Math.abs(dy)) < SWIPE || menuFingers() > 1) return;
            if (swipeCount < swipes.length)                  /* a menu list: the selection follows the finger */
                swipes[swipeCount++] = Math.abs(dx) > Math.abs(dy) ? (dx > 0 ? DPAD_RIGHT : DPAD_LEFT) : (dy > 0 ? DPAD_DOWN : DPAD_UP);
            f.x0 = f.x; f.y0 = f.y;
        }
    }
    void lift(Finger f, long now) {
        if (f.kind == 2) {
            until[f.button] = f.down + MIN_PRESS;
            if (f.button == TouchLayout.CHARGE && !f.cancelled && (ui & CHARGED) != 0) chargeJumpUntil = now + JUMP_HOLD;
        } else if (f.kind == 3 && !f.swiped && menuFingers() == 1) {
            point(f);
            if ((ui & CAREFUL) == 0) { clickFrom = now + 35; clickUntil = clickFrom + CLICK; }       /* careful (the skill tree): a tap only looks, the tick buys */
        }
    }
    /* Dash while Charge Jump is held is a Charge Dash: letting go must not jump as well. */
    void keepCharge() { for (Finger f : fingers) if (f.kind == 2 && f.button == TouchLayout.CHARGE) f.cancelled = true; }
    void pinch() {
        Finger a = null, b = null;
        if ((ui & MODE) == MAPS) for (Finger f : fingers) if (f.kind == 3) { if (a == null) a = f; else if (b == null) b = f; }
        if (b == null) { pinch = -1; return; }
        a.swiped = b.swiped = true;
        float d = distH(a.x, a.y, b.x, b.y);
        if (pinch >= 0) wheel += (d - pinch) * 4f;
        pinch = d;
    }

    /* ------------------------------------------------------------ the state, once a frame */
    public synchronized State read(State o) {
        reloadIfChanged();
        long now = SystemClock.uptimeMillis();
        int bits = 0;
        o.lx = o.ly = 0;
        boolean stomp = until[TouchLayout.STOMP] > now, mapDrag = false;
        for (int i = 0; i < TouchLayout.TOTAL; i++) if (until[i] > now && TouchLayout.BIT[i] >= 0) bits |= 1 << TouchLayout.BIT[i];
        for (Finger f : fingers) {
            if (f.kind == 1) {
                float r = layout.radius(TouchLayout.STICK, scale) * 0.8f, dx = (f.x - f.x0) * aspect / r, dy = (f.y - f.y0) / r;
                float m = Math.max(1f, (float) Math.sqrt(dx * dx + dy * dy));
                o.lx = dx / m; o.ly = -dy / m;
            } else if (f.kind == 2) {
                if (f.button == TouchLayout.STOMP) stomp = true;
                else bits |= 1 << TouchLayout.BIT[f.button];
                if (f.button == TouchLayout.PAUSE && now - f.down > EDIT_HOLD) { f.kind = 4; if (listener != null) post(() -> listener.onEditLayout()); }
            } else if (f.kind == 3 && f.swiped && (ui & MODE) == MAPS && menuFingers() == 1) mapDrag = true;
        }
        if (stomp) { o.lx = 0; o.ly = -1; }
        if (now < chargeJumpUntil) bits |= 1 << TouchLayout.BIT[TouchLayout.CHARGE] | 1 << TouchLayout.BIT[TouchLayout.JUMP];
        int aim = aim();                                     /* aiming: the drag on the button is the stick */
        if (aim >= 0) for (Finger f : fingers) if (f.kind == 2 && f.button == aim) {
            float dx = (f.x - f.x0) * aspect, dy = f.y - f.y0, m = (float) Math.sqrt(dx * dx + dy * dy);
            if (m > 0.02f) { float k = (aim == TouchLayout.BASH ? 1f : Math.min(1f, m / 0.09f)) / m; o.lx = dx * k; o.ly = -dy * k; }
        }
        if (now >= swipeNext && swipeCount > 0) {            /* menus: one swipe step at a time, with a gap, so each is a press */
            swipeBit = swipes[0]; System.arraycopy(swipes, 1, swipes, 0, --swipeCount);
            swipeUntil = now + MIN_PRESS; swipeNext = swipeUntil + 50;
        }
        if (now < swipeUntil) bits |= 1 << swipeBit;
        if (now >= clickFrom && now < clickUntil || mapDrag) bits |= 1 << MOUSE;
        o.buttons = bits;
        o.cursorX = curX; o.cursorY = curY; o.wheel = wheel;
        return o;
    }
    int aim() { return (ui & AIM_BASH) != 0 ? TouchLayout.BASH : (ui & AIM_BURST) != 0 ? TouchLayout.BURST : -1; }

    /* ------------------------------------------------------------ drawing */
    @Override protected synchronized void onDraw(Canvas c) {
        float W = getWidth(), H = getHeight();
        if (!painting()) return;
        int aim = aim();
        for (int i = 0; i < TouchLayout.TOTAL; i++) {
            if (i == TouchLayout.STICK || !shown(i)) continue;
            float cx = layout.x[i] * W, cy = layout.y[i] * H, r = layout.radius(i, scale) * H;
            Finger on = null;
            for (Finger f : fingers) if (f.kind == 2 && f.button == i && (motion || aim == i)) on = f;
            boolean aiming = aim == i && on != null;
            float op = aim < 0 ? opacity : aiming ? 1f : opacity * 0.3f;
            draw.button(c, i == TouchLayout.GLIDE && (ui & CLIMBING) != 0 ? TouchRenderer.CLIMB : i, cx, cy, r, op, on != null);
            if (aiming) {                                    /* where it points */
                float dx = (on.x - on.x0) * W, dy = (on.y - on.y0) * H, m = (float) Math.sqrt(dx * dx + dy * dy);
                if (m > r) { dx *= r / m; dy *= r / m; }
                draw.button(c, TouchRenderer.KNOB, cx + dx, cy + dy, r * 0.5f, 1f, true);
            }
        }
    }
}
