/* PerfOverlay - the performance overlay's settings (graphics.ini: perf_overlay, perf_<stat>, perf_pos), and a picture of it for the
 * layout editor. The game draws the real one: OriPortPerfOverlay.cs, which has the same sums. GPL-3.0-or-later. */
package com.oriport.android;

import android.graphics.Canvas;
import android.graphics.Paint;
import android.graphics.RectF;
import android.graphics.Typeface;

import java.util.ArrayList;
import java.util.List;
import java.util.Locale;

final class PerfOverlay {
    /* The order of OriPortPerfOverlay.cs's Stat. */
    static final String[] KEYS = {"fps", "slowest", "low", "code", "res", "hz", "cpu", "memory", "temp", "graph"};
    static final String[] NAMES = {"Frame rate", "Slowest frame", "1% low", "Game code time", "Resolution", "Screen refresh rate",
                                   "Processor use", "Memory", "Temperature", "Frame graph"};
    private static final String[] SAMPLE = {"60 fps", "16.9 ms slowest", "1% low 59 fps", "game code 9.5 ms", "2340 x 1080", "screen 60 Hz",
                                            "CPU use 18%", "Memory 850 MB (free 2900)", "battery 36.5 C"};
    private static final int[][] ROWS = {{0, 1}, {2, 3}, {4, 5, 6}, {7, 8}};
    static final int GRAPH = 9;

    float x, y, size = 1f;
    boolean placed, on;
    final boolean[] show = new boolean[KEYS.length];
    final RectF box = new RectF();
    private final Paint text = new Paint(Paint.ANTI_ALIAS_FLAG), fill = new Paint();

    /* Versions before 0.1.7 wrote "fps" or "full": written out as today's settings. */
    static void upgrade(Ini ini) {
        String v = ini.get("perf_overlay", "off");
        if (!v.equalsIgnoreCase("fps") && !v.equalsIgnoreCase("full")) return;
        for (String k : KEYS) if (ini.get("perf_" + k, null) == null) ini.set("perf_" + k, v.equalsIgnoreCase("full") || isDefault(k) ? "on" : "off");
        ini.set("perf_overlay", "on");
    }
    static boolean isDefault(String key) { return key.equals("fps") || key.equals("slowest"); }
    static boolean isOn(Ini ini) { return !ini.get("perf_overlay", "off").equalsIgnoreCase("off"); }

    void load(Ini ini) {
        upgrade(ini);
        on = isOn(ini);
        for (int i = 0; i < KEYS.length; i++) show[i] = ini.get("perf_" + KEYS[i], isDefault(KEYS[i]) ? "on" : "off").equalsIgnoreCase("on");
        reset();
        String[] p = ini.get("perf_pos", "").trim().split("\\s+");
        if (p.length >= 2) { placed = true; x = TouchLayout.clamp(TouchLayout.num(p[0], 0), 0, 1); y = TouchLayout.clamp(TouchLayout.num(p[1], 0), 0, 1); }
        if (p.length >= 3) size = TouchLayout.clamp(TouchLayout.num(p[2], 1f), 0.5f, 2.5f);
    }
    void reset() { placed = false; size = 1f; }
    void resize(float d) { size = TouchLayout.clamp(Math.round((size + d) * 10f) / 10f, 0.5f, 2.5f); placed = true; }

    void save(Ini ini) {
        if (placed) ini.set("perf_pos", String.format(Locale.ROOT, "%.3f %.3f %.2f", x, y, size));
        else ini.remove("perf_pos");
    }

    /* Its left top corner to (left, top), in pixels of a w x h window. */
    void moveTo(float left, float top, float w, float h) {
        placed = true;
        x = TouchLayout.clamp(left / Math.max(1f, w - box.width()), 0, 1);
        y = TouchLayout.clamp(top / Math.max(1f, h - box.height()), 0, 1);
    }

    void draw(Canvas c, float w, float h) {
        List<String> rows = new ArrayList<>();
        for (int[] r : ROWS) {
            StringBuilder s = new StringBuilder();
            for (int i : r) if (show[i]) { if (s.length() > 0) s.append("   "); s.append(SAMPLE[i]); }
            if (s.length() > 0) rows.add(s.toString());
        }
        boolean graph = show[GRAPH];
        if (rows.isEmpty() && !graph) rows.add("nothing to show");
        float unit = h / 100f, u = unit * size, font = Math.max(8f, u * 2.4f), row = font * 1.25f, padX = u, padY = u * 0.6f;
        text.setTypeface(Typeface.DEFAULT_BOLD);
        text.setTextSize(font);
        text.setColor(0xEBFFFFFF);
        float inner = graph ? u * 30f : 0f, gap = graph && !rows.isEmpty() ? u * 0.8f : 0f, graphH = graph ? u * 8.5f : 0f;
        for (String s : rows) inner = Math.max(inner, text.measureText(s));
        float bw = inner + padX * 2, bh = rows.size() * row + gap + graphH + padY * 2;
        if (!placed) { x = TouchLayout.clamp(unit * 20f / Math.max(1f, w - bw), 0, 1); y = TouchLayout.clamp(unit * 0.9f / Math.max(1f, h - bh), 0, 1); }
        float left = x * (w - bw), top = y * (h - bh);
        box.set(left, top, left + bw, top + bh);
        fill.setColor(0x8C000000);
        c.drawRect(box, fill);
        for (int i = 0; i < rows.size(); i++) c.drawText(rows.get(i), left + padX, top + padY + i * row + font, text);
        if (!graph) return;
        float gy = top + padY + rows.size() * row + gap;
        fill.setColor(0x96000000);
        c.drawRect(left + padX, gy, left + padX + inner, gy + graphH, fill);
        fill.setColor(0xE650DC78);
        c.drawRect(left + padX, gy + graphH * 0.67f, left + padX + inner, gy + graphH, fill);
    }
}
