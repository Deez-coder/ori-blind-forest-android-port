/* TouchLayout - Ori's touch controls: which there are, where they sit as made, and the player's own places (controls.ini).
 *
 * One button per thing Ori does (not a picture of a gamepad). A control as made hangs off a screen edge, at a distance
 * counted in window heights, so the thumbs find the same cluster on a wide phone and a squarer tablet. A control the
 * player moved has a line "pos_<KEY> = x y size" (x, y parts of the window, size 1 = as made), written by
 * TouchLayoutEditorActivity. Radii are parts of the window's height. GPL-3.0-or-later; began as SMO Android Port's. */
package com.oriport.android;

import java.util.Locale;

public final class TouchLayout {
    /* In play. The order is the order of the "show" bits the game sends (OriPortTouchState.cs). */
    public static final int JUMP = 0, FLAME = 1, BASH = 2, DASH = 3, GLIDE = 4, CHARGE = 5, BURST = 6, STOMP = 7, SOUL = 8,
                            MAP = 9, PAUSE = 10, STICK = 11, N = 12;
    /* In menus (not editable). */
    public static final int BACK = 12, OK = 13, COPY = 14, DELETE = 15, LEGEND = 16, FOCUS = 17, TOTAL = 18;

    public static final String[] KEYS = {"JUMP", "FLAME", "BASH", "DASH", "GLIDE", "CHARGE", "BURST", "STOMP", "SOUL", "MAP", "PAUSE", "STICK"};
    public static final String[] NAMES = {"Jump", "Spirit Flame", "Bash", "Dash", "Glide / Grab", "Charge Jump", "Light Burst", "Stomp",
                                          "Soul Link", "Map", "Pause", "Move"};
    /* The game's button (XboxControllerInput.Button number) each one presses; -1 none (STOMP pushes the stick down). */
    public static final int[] BIT = {0, 1, 2, 7, 5, 4, 6, -1, 3, 10, 11, -1, 3, 0, 1, 2, 2, 1};
    /* Edge (0 left, 1 right), distance from it, y, radius: all in window heights. */
    static final float[][] DEF = {
        {1, 0.185f, 0.796f, 0.100f}, {1, 0.417f, 0.861f, 0.083f}, {1, 0.375f, 0.667f, 0.076f}, {1, 0.264f, 0.544f, 0.072f},   /* JUMP FLAME BASH DASH */
        {1, 0.581f, 0.713f, 0.072f}, {1, 0.091f, 0.597f, 0.056f}, {1, 0.532f, 0.505f, 0.061f}, {1, 0.619f, 0.891f, 0.054f},   /* GLIDE CHARGE BURST STOMP */
        {0, 0.542f, 0.861f, 0.057f}, {1, 0.241f, 0.072f, 0.041f}, {1, 0.116f, 0.072f, 0.041f}, {0, 0.278f, 0.731f, 0.139f},   /* SOUL MAP PAUSE STICK */
        {0, 0.150f, 0.105f, 0.060f}, {1, 0.150f, 0.880f, 0.070f}, {1, 0.300f, 0.105f, 0.050f}, {1, 0.150f, 0.105f, 0.050f},   /* BACK OK COPY DELETE */
        {1, 0.150f, 0.105f, 0.050f}, {1, 0.300f, 0.105f, 0.050f}};                                                            /* LEGEND FOCUS */
    public static final float KNOB = 0.43f;          /* the stick's knob, in parts of its ring */

    public final float[] x = new float[TOTAL], y = new float[TOTAL], size = new float[TOTAL];
    final boolean[] moved = new boolean[TOTAL];
    float aspect = 19.5f / 9f;

    public TouchLayout() { reset(); }
    public void reset() { for (int i = 0; i < TOTAL; i++) reset(i); }
    public void reset(int i) { moved[i] = false; size[i] = 1f; place(i); }
    void place(int i) { x[i] = DEF[i][0] == 0 ? DEF[i][1] / aspect : 1f - DEF[i][1] / aspect; y[i] = DEF[i][2]; }
    public void setAspect(float a) { aspect = a; for (int i = 0; i < TOTAL; i++) if (!moved[i]) place(i); }
    public void move(int i, float nx, float ny) { moved[i] = true; x[i] = clamp(nx, 0, 1); y[i] = clamp(ny, 0, 1); }
    public float radius(int i, float scale) { return DEF[i][3] * (i < N ? scale : 1f) * size[i]; }

    public void load(Ini ini) {
        reset();
        for (int i = 0; i < N; i++) {
            String v = ini.get("pos_" + KEYS[i], null);
            if (v == null) continue;
            String[] p = v.trim().split("\\s+");
            if (p.length >= 2) move(i, num(p[0], x[i]), num(p[1], y[i]));
            if (p.length >= 3) size[i] = clamp(num(p[2], 1f), 0.5f, 2.5f);
        }
    }
    /* Only controls the player moved or resized get a line; the others lose theirs. */
    public void save(Ini ini) {
        for (int i = 0; i < N; i++) {
            if (moved[i] || Math.abs(size[i] - 1f) > 0.001f) ini.set("pos_" + KEYS[i], String.format(Locale.ROOT, "%.3f %.3f %.2f", x[i], y[i], size[i]));
            else ini.remove("pos_" + KEYS[i]);
        }
    }

    static float num(String s, float def) { try { return Float.parseFloat(s.trim()); } catch (Exception e) { return def; } }
    static float clamp(float v, float a, float b) { return v < a ? a : v > b ? b : v; }
}
