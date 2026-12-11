/* TouchLayoutEditorActivity - the touch controls' editor: drag a control where it suits the player, make it bigger or
 * smaller, Save writes the pos_ lines of controls.ini (TouchLayout).
 *
 * Landscape and full screen, like the game's window, so a place here is the same place in the game. The controls are
 * drawn by the game's own renderer (TouchRenderer); the one being moved is outlined in yellow. The tools sit in a dark
 * panel at the top middle, where no control sits as made. The performance overlay (PerfOverlay) is moved here as well when it is
 * on; with EXTRA_OVERLAY only that (the launcher's Graphics page). The game reads the file again while it runs.
 * Start it with an Intent; the file is EXTRA_FILE (a path) or <external files>/config/controls.ini.
 * Taken from SMO Android Port (LayoutEditorActivity), 2026-11. */
package com.oriport.android;

import android.app.Activity;
import android.content.Context;
import android.graphics.Canvas;
import android.graphics.Color;
import android.graphics.Paint;
import android.graphics.Typeface;
import android.graphics.drawable.GradientDrawable;
import android.os.Build;
import android.os.Bundle;
import android.view.Gravity;
import android.view.MotionEvent;
import android.view.View;
import android.view.WindowInsets;
import android.view.WindowInsetsController;
import android.view.WindowManager;
import android.widget.Button;
import android.widget.FrameLayout;
import android.widget.LinearLayout;
import android.widget.TextView;

import java.io.File;

public class TouchLayoutEditorActivity extends Activity {
    public static final String EXTRA_FILE = "controls_ini", EXTRA_OVERLAY = "overlay_only";
    static final int OVERLAY = TouchLayout.TOTAL;       /* sel, drag: the performance overlay */
    final PerfOverlay perf = new PerfOverlay();
    Ini graphics;
    boolean overlayOnly;
    static final int BG = 0xFF2B3340, PANEL = 0xE0101318, TOOL = 0xFF242A35, ACCENT = 0xFFE5393B, TEXT = 0xFFECEFF4, PICK = 0xFFFFD54F;

    final TouchLayout layout = new TouchLayout();
    TouchRenderer draw;
    Ini ini;
    float scale = 1f, opacity = 0.8f;
    int sel = -1;
    Board board;
    TextView info;

    /* Full screen with the bars hidden until a swipe (the game's window does the same, so the places match). */
    public static void fullScreen(Activity a) {
        a.getWindow().getDecorView();      /* made here: without it getInsetsController() throws before setContentView */
        if (Build.VERSION.SDK_INT >= 28)
            a.getWindow().getAttributes().layoutInDisplayCutoutMode = WindowManager.LayoutParams.LAYOUT_IN_DISPLAY_CUTOUT_MODE_SHORT_EDGES;
        if (Build.VERSION.SDK_INT >= 30) {
            a.getWindow().setDecorFitsSystemWindows(false);
            WindowInsetsController c = a.getWindow().getInsetsController();
            if (c != null) {
                c.hide(WindowInsets.Type.systemBars());
                c.setSystemBarsBehavior(WindowInsetsController.BEHAVIOR_SHOW_TRANSIENT_BARS_BY_SWIPE);
            }
        } else {
            /* OriPort: Android 8-10 (API 26-29) have no WindowInsetsController; the immersive-sticky flags do the same. */
            a.getWindow().getDecorView().setSystemUiVisibility(View.SYSTEM_UI_FLAG_IMMERSIVE_STICKY
                    | View.SYSTEM_UI_FLAG_FULLSCREEN | View.SYSTEM_UI_FLAG_HIDE_NAVIGATION
                    | View.SYSTEM_UI_FLAG_LAYOUT_STABLE | View.SYSTEM_UI_FLAG_LAYOUT_FULLSCREEN
                    | View.SYSTEM_UI_FLAG_LAYOUT_HIDE_NAVIGATION);
        }
    }
    @Override public void onWindowFocusChanged(boolean focus) { super.onWindowFocusChanged(focus); if (focus) fullScreen(this); }

    @Override protected void onCreate(Bundle b) {
        super.onCreate(b);
        fullScreen(this);
        String path = getIntent().getStringExtra(EXTRA_FILE);
        draw = new TouchRenderer(new File(getExternalFilesDir(null), "icons"));
        ini = new Ini(path != null ? new File(path) : new File(new File(getExternalFilesDir(null), "config"), "controls.ini"));
        scale = TouchLayout.clamp(TouchLayout.num(ini.get("touch_scale", "1.0"), 1f), 0.6f, 1.6f);
        opacity = TouchLayout.clamp(TouchLayout.num(ini.get("touch_opacity", "0.8"), 0.8f), 0.25f, 1f);
        layout.load(ini);
        graphics = new Ini(new File(new File(getExternalFilesDir(null), "config"), "graphics.ini"));
        perf.load(graphics);
        overlayOnly = getIntent().getBooleanExtra(EXTRA_OVERLAY, false);
        if (overlayOnly) { perf.on = true; sel = OVERLAY; }

        FrameLayout page = new FrameLayout(this);
        page.setBackgroundColor(BG);
        board = new Board(this);
        page.addView(board, new FrameLayout.LayoutParams(-1, -1));

        LinearLayout bar = new LinearLayout(this);
        bar.setOrientation(LinearLayout.VERTICAL);
        bar.setGravity(Gravity.CENTER_HORIZONTAL);
        GradientDrawable bg = new GradientDrawable();
        bg.setColor(PANEL);
        bg.setCornerRadius(dp(14));
        bar.setBackground(bg);
        bar.setPadding(dp(10), dp(8), dp(10), dp(8));
        info = new TextView(this);
        info.setTextColor(TEXT);
        info.setTextSize(13);
        info.setGravity(Gravity.CENTER);
        bar.addView(info);
        LinearLayout row1 = new LinearLayout(this), row2 = new LinearLayout(this);
        row1.addView(tool("Smaller", v -> resize(-0.1f)));
        row1.addView(tool("Bigger", v -> resize(0.1f)));
        row1.addView(tool("Put back", v -> { if (sel == OVERLAY) perf.reset(); else if (sel >= 0) layout.reset(sel); changed(); }));
        row2.addView(tool("Reset all", v -> { if (!overlayOnly) { layout.reset(); sel = -1; } if (perf.on) perf.reset(); changed(); }));
        row2.addView(tool("Cancel", v -> finish()));
        row2.addView(tool("Save", v -> { if (!overlayOnly) layout.save(ini); if (perf.on) perf.save(graphics); finish(); }));
        bar.addView(row1);
        bar.addView(row2);
        FrameLayout.LayoutParams lp = new FrameLayout.LayoutParams(-2, -2, overlayOnly ? Gravity.CENTER : Gravity.CENTER_HORIZONTAL | Gravity.TOP);
        if (!overlayOnly) lp.topMargin = dp(70);
        page.addView(bar, lp);
        setContentView(page);
        changed();
    }

    void resize(float d) {
        if (sel < 0) return;
        if (sel == OVERLAY) { perf.resize(d); changed(); return; }
        layout.size[sel] = TouchLayout.clamp(Math.round((layout.size[sel] + d) * 10f) / 10f, 0.5f, 2.5f);
        changed();
    }
    void changed() {
        info.setText(sel == OVERLAY ? "Performance overlay: size " + Math.round(perf.size * 100) + "%. Drag it to move it."
                : sel < 0 ? "Drag a control to move it. Tap one, then Smaller / Bigger."
                : name(sel) + ": size " + Math.round(layout.size[sel] * 100) + "%");
        board.invalidate();
    }
    static String name(int i) {
        return TouchLayout.NAMES[i];
    }

    Button tool(String s, View.OnClickListener l) {
        Button b = new Button(this);
        b.setText(s);
        b.setAllCaps(false);
        b.setTextColor(Color.WHITE);
        b.setTextSize(13);
        GradientDrawable g = new GradientDrawable();
        g.setColor("Save".equals(s) ? ACCENT : TOOL);
        g.setCornerRadius(dp(10));
        b.setBackground(g);
        b.setOnClickListener(l);
        LinearLayout.LayoutParams lp = new LinearLayout.LayoutParams(dp(92), dp(40));
        lp.setMargins(dp(3), dp(4), dp(3), 0);
        b.setLayoutParams(lp);
        return b;
    }
    int dp(int v) { return Math.round(v * getResources().getDisplayMetrics().density); }

    /* The board: a faint grid, the controls as the game draws them, dragged by a finger. */
    class Board extends View {
        final Paint grid = new Paint(), pick = new Paint(Paint.ANTI_ALIAS_FLAG), label = new Paint(Paint.ANTI_ALIAS_FLAG);
        float grabDx, grabDy;
        int drag = -1;

        Board(Context c) {
            super(c);
            grid.setColor(0x22FFFFFF);
            pick.setStyle(Paint.Style.STROKE);
            pick.setColor(PICK);
            label.setTextAlign(Paint.Align.CENTER);
            label.setTypeface(Typeface.DEFAULT_BOLD);
            label.setColor(Color.WHITE);
        }
        float r(int i) { return layout.radius(i, scale) * getHeight(); }
        @Override protected void onSizeChanged(int w, int h, int ow, int oh) { if (h > 0) layout.setAspect((float) w / h); }

        @Override protected void onDraw(Canvas c) {
            float w = getWidth(), h = getHeight();
            for (int i = 1; i < 10; i++) { c.drawLine(w * i / 10, 0, w * i / 10, h, grid); c.drawLine(0, h * i / 10, w, h * i / 10, grid); }
            float op = Math.max(opacity, 0.5f);
            for (int i = 0; i < TouchLayout.N && !overlayOnly; i++) {
                float cx = layout.x[i] * w, cy = layout.y[i] * h, rr = r(i);
                if (i == TouchLayout.STICK) { draw.stickBase(c, cx, cy, rr, op); draw.button(c, TouchRenderer.KNOB, cx, cy, rr * TouchLayout.KNOB, op, false); }
                else draw.button(c, i, cx, cy, rr, op, false);
                label.setTextSize(dp(10));
                c.drawText(TouchLayout.NAMES[i], cx, Math.min(h - dp(3), cy + rr + dp(12)), label);
                if (i == sel) { pick.setStrokeWidth(dp(3)); c.drawCircle(cx, cy, rr + dp(4), pick); }
            }
            if (perf.on) {
                perf.draw(c, w, h);
                if (sel == OVERLAY) { pick.setStrokeWidth(dp(3)); c.drawRect(perf.box, pick); }
            }
        }

        @Override public boolean onTouchEvent(MotionEvent e) {
            float w = getWidth(), h = getHeight();
            switch (e.getActionMasked()) {
                case MotionEvent.ACTION_DOWN: {
                    drag = -1;
                    float best = 1e9f;
                    for (int i = 0; i < TouchLayout.N && !overlayOnly; i++) {
                        float dx = e.getX() - layout.x[i] * w, dy = e.getY() - layout.y[i] * h, d = (float) Math.sqrt(dx * dx + dy * dy);
                        if (d < Math.max(r(i), dp(22)) * 1.15f && d < best) { best = d; drag = i; }
                    }
                    float near = dp(12);
                    if (drag < 0 && perf.on && e.getX() > perf.box.left - near && e.getX() < perf.box.right + near
                            && e.getY() > perf.box.top - near && e.getY() < perf.box.bottom + near) drag = OVERLAY;
                    sel = overlayOnly ? OVERLAY : drag;
                    if (drag == OVERLAY) { grabDx = perf.box.left - e.getX(); grabDy = perf.box.top - e.getY(); }
                    else if (drag >= 0) { grabDx = layout.x[drag] * w - e.getX(); grabDy = layout.y[drag] * h - e.getY(); }
                    changed();
                    return true;
                }
                case MotionEvent.ACTION_MOVE:
                    if (drag == OVERLAY) { perf.moveTo(e.getX() + grabDx, e.getY() + grabDy, w, h); invalidate(); }
                    else if (drag >= 0) {
                        layout.move(drag, (e.getX() + grabDx) / w, (e.getY() + grabDy) / h);
                        invalidate();
                    }
                    return true;
                case MotionEvent.ACTION_UP: case MotionEvent.ACTION_CANCEL:
                    drag = -1;
                    return true;
            }
            return super.onTouchEvent(e);
        }
    }
}
