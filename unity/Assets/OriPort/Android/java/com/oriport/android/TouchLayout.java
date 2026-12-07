/* TouchLayout - the controls, where they sit as made, and the player's own places from controls.ini.
 *
 * From the touch controls kit (SMO Android Port), adapted for OriPort:
 *   - the face buttons sit where an Xbox pad has them (A bottom, B right, X left, Y top), because Ori's prompts and
 *     defaults are Xbox ones (A jump, X Spirit Flame, B Charge Flame, Y Bash). Each keeps its own letter;
 *   - HIDDEN switches off controls Ori has no use for (motion shake, the right stick's click, Plus: the house
 *     button already opens the game's menu). Hidden controls are neither drawn nor touchable, also in the editor;
 *   - the bit values stay the kit's own order (the view's touch rules depend on it: face buttons are bits <= B_Y,
 *     the d-pad ends at B_DOWN). OriGameActivity maps them to the game's buttons in one table.
 *
 * Positions are parts of the window's width (x) and height (y); radii are parts of the window's height, so a control stays
 * round on any screen. The player's layout is one line per moved control, "pos_<KEY> = x y size" (size 1 = as made),
 * written by TouchLayoutEditorActivity; a control without a line keeps its place as made. LSTICK and RSTICK are where the
 * two sticks rest when no finger holds them (a stick appears where the finger lands, so this is only its resting place). */
package com.oriport.android;

import java.util.Locale;

public final class TouchLayout {
    /* The buttons the controls press, as bits of TouchControlsView.State.buttons (the kit's order). */
    public static final int B_A = 0, B_B = 1, B_X = 2, B_Y = 3, B_LS = 4, B_RS = 5, B_L = 6, B_R = 7, B_ZL = 8, B_ZR = 9,
                            B_PLUS = 10, B_MINUS = 11, B_LEFT = 12, B_UP = 13, B_RIGHT = 14, B_DOWN = 15;
    /* Not pad buttons: SHAKE asks for a shake of the controller (motion), EXIT for the in-game menu. */
    public static final int B_SHAKE = 32, B_EXIT = 33;

    /* Icons (TouchRenderer draws them): 1-4 A B X Y, 5 a house (menu), 6 7 L R, 8 9 ZL ZR, 10 11 + -, 12-15 arrows up
     * right down left, 16 the right stick's click, 17 a wave (shake), 18 19 the sticks' knobs. */
    public static final String[] KEYS = {"A", "B", "X", "Y", "L", "ZL", "R", "ZR", "MINUS", "PLUS", "R3", "SHAKE", "LEFT", "RIGHT", "UP", "DOWN", "EXIT", "LSTICK", "RSTICK"};
    public static final int[] BIT = {B_A, B_B, B_X, B_Y, B_L, B_ZL, B_R, B_ZR, B_MINUS, B_PLUS, B_RS, B_SHAKE, B_LEFT, B_RIGHT, B_UP, B_DOWN, B_EXIT, -1, -1};
    public static final int[] ICON = {1, 2, 3, 4, 6, 8, 7, 9, 11, 10, 16, 17, 15, 13, 12, 14, 5, 18, 19};
    public static final boolean[] HIDDEN = {false, false, false, false, false, false, false, false, false, true, true, true,
                                            false, false, false, false, false, false, false};
    public static final float[][] DEF = {      /* x, y, radius (parts of the height) */
        {0.855f, 0.835f, 0.070f}, {0.930f, 0.700f, 0.070f}, {0.780f, 0.700f, 0.070f}, {0.855f, 0.565f, 0.070f},     /* A B X Y as on an Xbox pad: A bottom */
        {0.090f, 0.200f, 0.060f}, {0.090f, 0.070f, 0.055f}, {0.910f, 0.200f, 0.060f}, {0.910f, 0.070f, 0.055f},     /* LB LT top left, RB RT top right */
        {0.420f, 0.060f, 0.045f}, {0.580f, 0.060f, 0.045f}, {0.690f, 0.880f, 0.050f}, {0.690f, 0.540f, 0.055f},     /* Select (map) Start, R3, SHAKE */
        {0.250f, 0.870f, 0.042f}, {0.330f, 0.870f, 0.042f}, {0.290f, 0.790f, 0.042f}, {0.290f, 0.950f, 0.042f},     /* the d-pad, bottom left */
        {0.250f, 0.060f, 0.040f},                                                                                     /* EXIT: the game's menu */
        {0.140f, 0.700f, 0.130f}, {0.560f, 0.720f, 0.130f}};                                                         /* the sticks at rest: radius of the ring */
    public static final int N = KEYS.length, NBUTTONS = 17, LSTICK = 17, RSTICK = 18;
    /* the on/off ring at the top centre: always there, faint while the controls are off */
    public static final float TOGGLE_X = 0.500f, TOGGLE_Y = 0.060f, TOGGLE_R = 0.032f;
    /* a stick's knob, in parts of its ring */
    public static final float KNOB = 0.06f / 0.13f;

    public final float[] x = new float[N], y = new float[N], size = new float[N];

    public TouchLayout() { reset(); }

    public void reset() { for (int i = 0; i < N; i++) { x[i] = DEF[i][0]; y[i] = DEF[i][1]; size[i] = 1f; } }
    public void reset(int i) { x[i] = DEF[i][0]; y[i] = DEF[i][1]; size[i] = 1f; }
    public float radius(int i, float scale) { return DEF[i][2] * scale * size[i]; }

    public void load(Ini ini) {
        reset();
        for (int i = 0; i < N; i++) {
            String v = ini.get("pos_" + KEYS[i], null);
            if (v == null) continue;
            String[] p = v.trim().split("\\s+");
            if (p.length >= 2) { x[i] = clamp(num(p[0], x[i]), 0, 1); y[i] = clamp(num(p[1], y[i]), 0, 1); }
            if (p.length >= 3) size[i] = clamp(num(p[2], 1f), 0.5f, 2.5f);
        }
    }

    /* Only controls the player moved or resized get a line; the others lose theirs. */
    public void save(Ini ini) {
        for (int i = 0; i < N; i++) {
            boolean moved = Math.abs(x[i] - DEF[i][0]) > 0.001f || Math.abs(y[i] - DEF[i][1]) > 0.001f || Math.abs(size[i] - 1f) > 0.001f;
            if (moved) ini.set("pos_" + KEYS[i], String.format(Locale.ROOT, "%.3f %.3f %.2f", x[i], y[i], size[i]));
            else ini.remove("pos_" + KEYS[i]);
        }
    }

    static float num(String s, float def) { try { return Float.parseFloat(s.trim()); } catch (Exception e) { return def; } }
    static float clamp(float v, float a, float b) { return v < a ? a : v > b ? b : v; }
}
