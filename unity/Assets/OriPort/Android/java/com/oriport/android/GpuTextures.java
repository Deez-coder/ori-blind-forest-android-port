/* GpuTextures - which texture format the game must be converted to for this phone's graphics chip.
 *
 * The PC's format is DXT. Unity reads it only on chips that list exactly GL_EXT_texture_compression_s3tc; elsewhere it unpacks every texture to 4-8
 * times the memory, and Android kills the game while the shaders are prepared. Those phones get ETC2, which every OpenGL ES 3 chip reads.
 * Up to 1.0.3 a name that only contained "texture_compression_s3tc" counted too. Samsung's Xclipse chips (Exynos) list
 * GL_EXT_texture_compression_s3tc_srgb without the plain one, so their games were made with DXT. Found by a player with a Galaxy S22.
 *
 * GPL-3.0-or-later. */
package com.oriport.android;

import android.opengl.EGL14;
import android.opengl.EGLConfig;
import android.opengl.EGLContext;
import android.opengl.EGLDisplay;
import android.opengl.EGLSurface;
import android.opengl.GLES20;

import java.io.BufferedReader;
import java.io.File;
import java.io.FileOutputStream;
import java.io.FileReader;
import java.io.IOException;

final class GpuTextures {
    static final String DXT = "dxt", ETC2 = "etc2";

    private static boolean asked;
    private static String extensions, renderer = "?";

    /* The graphics chip's extensions, or null if it can't be asked. */
    static synchronized String extensions() {
        if (!asked) { asked = true; try { ask(); } catch (RuntimeException e) { android.util.Log.w("OriPort", "graphics chip: " + e); } }
        return extensions;
    }
    private static void ask() {
        EGLDisplay d = EGL14.eglGetDisplay(EGL14.EGL_DEFAULT_DISPLAY);
        int[] v = new int[2], n = new int[1];
        EGLConfig[] c = new EGLConfig[1];
        if (!EGL14.eglInitialize(d, v, 0, v, 1)) return;
        if (!EGL14.eglChooseConfig(d, new int[]{EGL14.EGL_RENDERABLE_TYPE, EGL14.EGL_OPENGL_ES2_BIT, EGL14.EGL_SURFACE_TYPE, EGL14.EGL_PBUFFER_BIT, EGL14.EGL_NONE}, 0, c, 0, 1, n, 0) || n[0] == 0) return;
        EGLContext x = EGL14.eglCreateContext(d, c[0], EGL14.EGL_NO_CONTEXT, new int[]{EGL14.EGL_CONTEXT_CLIENT_VERSION, 2, EGL14.EGL_NONE}, 0);
        EGLSurface s = EGL14.eglCreatePbufferSurface(d, c[0], new int[]{EGL14.EGL_WIDTH, 1, EGL14.EGL_HEIGHT, 1, EGL14.EGL_NONE}, 0);
        if (EGL14.eglMakeCurrent(d, s, s, x)) { extensions = GLES20.glGetString(GLES20.GL_EXTENSIONS); renderer = String.valueOf(GLES20.glGetString(GLES20.GL_RENDERER)); }
        EGL14.eglMakeCurrent(d, EGL14.EGL_NO_SURFACE, EGL14.EGL_NO_SURFACE, EGL14.EGL_NO_CONTEXT);
        EGL14.eglDestroySurface(d, s);
        EGL14.eglDestroyContext(d, x);
    }

    /* The whole name, as Unity asks for it. */
    static boolean readsDxt(String has) {
        if (has != null) for (String e : has.trim().split("\\s+")) if (e.equals("GL_EXT_texture_compression_s3tc")) return true;
        return false;
    }

    /* What the game data in this folder was made with. Without a note: what versions up to 1.0.3 chose on this phone. */
    static String madeWith(File game, String has) {
        try (BufferedReader r = new BufferedReader(new FileReader(new File(game, "textures.txt")))) { return ETC2.equals(r.readLine()) ? ETC2 : DXT; }
        catch (IOException e) { return has == null || has.contains("texture_compression_s3tc") ? DXT : ETC2; }
    }
    static void note(File game, String format) throws IOException {
        try (FileOutputStream o = new FileOutputStream(new File(game, "textures.txt"))) { o.write((format + "\n").getBytes("UTF-8")); }
    }

    /* For a setup that starts or carries on. ETC2 if the chip can't be asked: it works everywhere, only slightly less sharp. But a setup begun
     * with DXT is not thrown away for a mere guess. */
    static String choose(File game, String has, boolean unfinished) {
        if (has == null && unfinished) return madeWith(game, null);
        return readsDxt(has) ? DXT : ETC2;
    }
    /* Made for DXT, and this chip is known not to read it: must be set up again. */
    static boolean wrong(File game, String has) { return has != null && !readsDxt(has) && DXT.equals(madeWith(game, has)); }

    /* For the exported logs. */
    static String report(File game) {
        String has = extensions();
        StringBuilder b = new StringBuilder("graphics chip " + renderer + "\ntextures made as " + madeWith(game, has) + ", this phone needs " + (has == null ? "? (can't be asked)" : readsDxt(has) ? DXT : ETC2) + "\ntexture formats");
        if (has != null) for (String e : has.trim().split("\\s+")) if (e.contains("texture_compression")) b.append(' ').append(e);
        return b.append('\n').toString();
    }
}
