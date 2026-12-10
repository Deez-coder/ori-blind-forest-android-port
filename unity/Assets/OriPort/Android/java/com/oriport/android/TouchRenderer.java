/* TouchRenderer - draws Ori's touch controls on an Android Canvas: a dark glassy disc, a white outline with a soft glow,
 * and the ability's picture.
 *
 * The pictures are the game's own ability icons, taken from the player's copy by the converter (its "icons" step writes
 * <files>/icons/<KEY>.png); without them a button shows its name. Map, pause, Soul Link and the menu buttons are drawn
 * here. Each button is drawn once into a bitmap (per size, plain and held) and then only copied, so a touch costs little.
 * GPL-3.0-or-later. */
package com.oriport.android;

import android.graphics.Bitmap;
import android.graphics.BitmapFactory;
import android.graphics.BlurMaskFilter;
import android.graphics.Canvas;
import android.graphics.Paint;
import android.graphics.Path;
import android.graphics.RadialGradient;
import android.graphics.RectF;
import android.graphics.Shader;
import android.graphics.Typeface;

import java.io.File;
import java.io.FileOutputStream;

public final class TouchRenderer {
    static final float PAD = 1.22f;                  /* a button's bitmap, in its radius: room for the glow */
    static final int CLIMB = TouchLayout.TOTAL, KNOB = CLIMB + 1, COUNT = KNOB + 1;

    final File icons;
    final Bitmap[] picture = new Bitmap[COUNT];
    final boolean[] looked = new boolean[COUNT];
    final Bitmap[][] cache = new Bitmap[COUNT][2];
    final int[][] cacheR = new int[COUNT][2];
    final Paint p = new Paint(Paint.ANTI_ALIAS_FLAG), copy = new Paint(Paint.FILTER_BITMAP_FLAG);
    final Path path = new Path();
    final RectF rect = new RectF();

    public TouchRenderer(File iconDir) { icons = iconDir; }

    static int alpha(float a) { return Math.max(0, Math.min(255, Math.round(a * 255))); }

    /* Control `id` (TouchLayout number, CLIMB for the grab picture, KNOB for the stick) at (cx, cy), radius R pixels. */
    public void button(Canvas c, int id, float cx, float cy, float R, float op, boolean held) {
        int h = held ? 1 : 0, r = Math.max(4, Math.round(R));
        if (cache[id][h] == null || cacheR[id][h] != r) { cache[id][h] = make(id, r, held); cacheR[id][h] = r; }
        copy.setAlpha(alpha(op));
        c.drawBitmap(cache[id][h], Math.round(cx - cache[id][h].getWidth() / 2f), Math.round(cy - cache[id][h].getHeight() / 2f), copy);
    }

    /* The stick's base: a thin ring with four small arrows. */
    public void stickBase(Canvas c, float cx, float cy, float R, float op) {
        p.reset(); p.setAntiAlias(true);
        p.setColor(0x081426); p.setAlpha(alpha(op * 0.25f)); c.drawCircle(cx, cy, R, p);
        stroke(R * 0.03f); p.setColor(0xFFFFFF); p.setAlpha(alpha(op * 0.65f)); c.drawCircle(cx, cy, R, p);
        float a = R * 0.08f, d = R * 0.89f;
        for (int k = 0; k < 4; k++) {
            float ux = k == 1 ? 1 : k == 3 ? -1 : 0, uy = k == 0 ? -1 : k == 2 ? 1 : 0;
            float tx = cx + ux * d, ty = cy + uy * d, bx = cx + ux * (d - a), by = cy + uy * (d - a);
            c.drawLine(bx - uy * a, by + ux * a, tx, ty, p); c.drawLine(bx + uy * a, by - ux * a, tx, ty, p);
        }
    }

    void stroke(float w) { p.setStyle(Paint.Style.STROKE); p.setStrokeWidth(Math.max(1.5f, w)); p.setStrokeCap(Paint.Cap.ROUND); p.setStrokeJoin(Paint.Join.ROUND); }

    Bitmap make(int id, int R, boolean held) {
        int s = Math.round(2 * R * PAD);
        Bitmap b = Bitmap.createBitmap(s, s, Bitmap.Config.ARGB_8888);
        Canvas c = new Canvas(b);
        float m = s / 2f;
        p.reset(); p.setAntiAlias(true);                                       /* the glow */
        stroke(R * (held ? 0.16f : 0.08f)); p.setColor(0xFFFFFFFF); p.setAlpha(held ? 230 : 120);
        p.setMaskFilter(new BlurMaskFilter(R * 0.10f, BlurMaskFilter.Blur.NORMAL));
        c.drawCircle(m, m, R, p);
        p.reset(); p.setAntiAlias(true);                                       /* the disc */
        p.setShader(new RadialGradient(m, m, R, new int[]{0x99081426, 0x99081426, 0x66081426}, new float[]{0f, 0.55f, 1f}, Shader.TileMode.CLAMP));
        c.drawCircle(m, m, R, p);
        p.reset(); p.setAntiAlias(true);
        if (held) { p.setColor(0x50FFFFFF); c.drawCircle(m, m, R, p); p.reset(); p.setAntiAlias(true); }
        Bitmap pic = picture(id);
        if (pic != null) {
            p.setFilterBitmap(true);
            rect.set(m - R * 1.02f, m - R * 1.02f, m + R * 1.02f, m + R * 1.02f);
            c.drawBitmap(pic, null, rect, p);
        } else drawn(c, id, m, R);
        p.reset(); p.setAntiAlias(true);                                       /* the outline */
        stroke(R * (held ? 0.06f : 0.042f)); p.setColor(0xFFFFFFFF); c.drawCircle(m, m, R, p);
        return b;
    }

    /* The buttons as small pictures for the game's own prompts ("press [jump]"): <dir>/<KEY>.png. Read by OriPortPrompts.cs. */
    public void writePrompts(File dir) {
        dir.mkdirs();
        String[] menu = {"BACK", "OK", "COPY", "DELETE", "LEGEND", "FOCUS", "CLIMB"};
        for (int id = 0; id <= CLIMB; id++) {
            Bitmap b = make(id, 52, false);
            if (id == TouchLayout.STICK) b = stickPushed(0, 0);
            save(b, new File(dir, (id < TouchLayout.N ? TouchLayout.KEYS[id] : menu[id - TouchLayout.N]) + ".png"));
        }
        save(stickPushed(0, -1), new File(dir, "UP.png")); save(stickPushed(0, 1), new File(dir, "DOWN.png"));
        save(stickPushed(-1, 0), new File(dir, "LEFT.png")); save(stickPushed(1, 0), new File(dir, "RIGHT.png"));
    }
    static void save(Bitmap b, File f) {
        try (FileOutputStream o = new FileOutputStream(f)) { b.compress(Bitmap.CompressFormat.PNG, 100, o); } catch (Exception ignored) { }
    }

    Bitmap stickPushed(float dx, float dy) {
        Bitmap b = Bitmap.createBitmap(128, 128, Bitmap.Config.ARGB_8888);
        Canvas c = new Canvas(b);
        /* Bolder than the stick on the screen: in a prompt it is the size of a letter. */
        Paint q = new Paint(Paint.ANTI_ALIAS_FLAG);
        q.setColor(0xC0101828); c.drawCircle(64, 64, 52, q);
        q.setStyle(Paint.Style.STROKE); q.setStrokeWidth(7); q.setColor(0xFFFFFFFF); c.drawCircle(64, 64, 52, q);
        q.setStyle(Paint.Style.FILL); c.drawCircle(64 + dx * 22, 64 + dy * 22, 24, q);
        return b;
    }

    Bitmap picture(int id) {
        if (id >= TouchLayout.N && id != CLIMB) return null;
        if (!looked[id]) {
            looked[id] = true;
            File f = new File(icons, (id == CLIMB ? "CLIMB" : TouchLayout.KEYS[id]) + ".png");
            if (f.exists()) picture[id] = BitmapFactory.decodeFile(f.getAbsolutePath());
        }
        return picture[id];
    }

    /* Pictures drawn here, around (m, m), a button of radius u. */
    void drawn(Canvas c, int id, float m, float u) {
        p.reset(); p.setAntiAlias(true); p.setColor(0xFFFFFFFF);
        path.reset();
        switch (id) {
            case KNOB: return;
            case TouchLayout.SOUL:                                             /* a flame */
                path.moveTo(m, m - .62f * u); path.cubicTo(m + .34f * u, m - .22f * u, m + .50f * u, m, m + .40f * u, m + .28f * u);
                path.cubicTo(m + .30f * u, m + .62f * u, m - .30f * u, m + .62f * u, m - .40f * u, m + .28f * u);
                path.cubicTo(m - .46f * u, m + .04f * u, m - .24f * u, m - .04f * u, m - .20f * u, m - .30f * u);
                path.cubicTo(m - .06f * u, m - .20f * u, m, m - .36f * u, m, m - .62f * u); path.close();
                c.drawPath(path, p);
                path.reset(); p.setColor(0xFF12324A);
                path.moveTo(m + .02f * u, m - .06f * u); path.cubicTo(m + .30f * u, m + .30f * u, m + .16f * u, m + .50f * u, m, m + .50f * u);
                path.cubicTo(m - .18f * u, m + .50f * u, m - .26f * u, m + .24f * u, m + .02f * u, m - .06f * u); path.close();
                c.drawPath(path, p); return;
            case TouchLayout.MAP:                                              /* a folded map */
                stroke(.10f * u);
                line(m, u, true, -.46f, -.30f, -.15f, -.44f, .15f, -.30f, .46f, -.44f, .46f, .30f, .15f, .44f, -.15f, .30f, -.46f, .44f);
                line(m, u, false, -.15f, -.44f, -.15f, .30f); line(m, u, false, .15f, -.30f, .15f, .44f);
                c.drawPath(path, p); return;
            case TouchLayout.PAUSE:
                stroke(.18f * u); line(m, u, false, -.18f, -.34f, -.18f, .34f); line(m, u, false, .18f, -.34f, .18f, .34f); c.drawPath(path, p); return;
            case TouchLayout.BACK:                                             /* an arrow left */
                stroke(.13f * u); line(m, u, false, -.02f, -.38f, -.40f, 0, -.02f, .38f); line(m, u, false, -.38f, 0, .42f, 0); c.drawPath(path, p); return;
            case TouchLayout.OK:                                               /* a tick */
                stroke(.14f * u); line(m, u, false, -.42f, .02f, -.12f, .34f, .44f, -.32f); c.drawPath(path, p); return;
            case TouchLayout.COPY:                                             /* two sheets */
                stroke(.10f * u); line(m, u, true, -.40f, -.44f, .14f, -.44f, .14f, .20f, -.40f, .20f); line(m, u, true, -.14f, -.20f, .40f, -.20f, .40f, .44f, -.14f, .44f);
                c.drawPath(path, p); return;
            case TouchLayout.DELETE:                                           /* a bin */
                stroke(.10f * u);
                line(m, u, false, -.40f, -.28f, .40f, -.28f); line(m, u, false, -.14f, -.30f, -.10f, -.44f, .10f, -.44f, .14f, -.30f);
                line(m, u, false, -.30f, -.26f, -.24f, .46f, .24f, .46f, .30f, -.26f);
                c.drawPath(path, p); return;
            case TouchLayout.FOCUS:                                            /* a target: centre the map on Ori */
                stroke(.10f * u); path.addCircle(m, m, .30f * u, Path.Direction.CW);
                line(m, u, false, 0, -.52f, 0, -.22f); line(m, u, false, 0, .52f, 0, .22f); line(m, u, false, -.52f, 0, -.22f, 0); line(m, u, false, .52f, 0, .22f, 0);
                c.drawPath(path, p); return;
            case TouchLayout.LEGEND: label(c, "?", m, u, 1.1f); return;
            case CLIMB: label(c, "Grab", m, u, 0.42f); return;
            default: label(c, TouchLayout.NAMES[id], m, u, 0.42f);
        }
    }
    void line(float m, float u, boolean close, float... xy) {
        path.moveTo(m + xy[0] * u, m + xy[1] * u);
        for (int i = 2; i < xy.length; i += 2) path.lineTo(m + xy[i] * u, m + xy[i + 1] * u);
        if (close) path.close();
    }
    void label(Canvas c, String s, float m, float R, float part) {
        p.reset(); p.setAntiAlias(true); p.setColor(0xFFFFFFFF); p.setTextAlign(Paint.Align.CENTER); p.setTypeface(Typeface.DEFAULT_BOLD);
        p.setTextSize(R * part);
        float w = p.measureText(s), max = R * 1.7f;
        if (w > max) p.setTextSize(R * part * max / w);
        c.drawText(s, m, m - (p.ascent() + p.descent()) / 2f, p);
    }
}
