/* InstallService - turns the player's own copy of the game into data this app can play, on the phone (D15, D20, D21).
 *
 * Runs the converter (a native program in this app's library folder) and reads its progress. A foreground service with a
 * wake lock, so it goes on with the screen off. Stopped or killed halfway, starting it again carries on.
 *
 * GPL-3.0-or-later. */
package com.oriport.android;

import android.app.ActivityManager;
import android.app.Notification;
import android.app.NotificationChannel;
import android.app.NotificationManager;
import android.app.PendingIntent;
import android.app.Service;
import android.content.Context;
import android.content.Intent;
import android.content.pm.ServiceInfo;
import android.content.res.AssetManager;
import android.opengl.EGL14;
import android.opengl.EGLConfig;
import android.opengl.EGLContext;
import android.opengl.EGLDisplay;
import android.opengl.EGLSurface;
import android.opengl.GLES20;
import android.os.Build;
import android.os.IBinder;
import android.os.PowerManager;

import java.io.BufferedReader;
import java.io.File;
import java.io.FileOutputStream;
import java.io.InputStream;
import java.io.InputStreamReader;
import java.io.OutputStream;

public class InstallService extends Service {
    static final String DELETE = "delete", AGAIN = "again", STOP = "stop", CHANNEL = "install";

    /* What the launcher shows. */
    static volatile boolean running;
    static volatile int done, total;
    static volatile String error;          /* why the last run ended badly, or null */

    private volatile Process process;
    private volatile boolean stopping;

    static File gameDir(Context c) { return new File(c.getExternalFilesDir(null), "game"); }
    static boolean installed(Context c) { return new File(gameDir(c), "installed.txt").isFile(); }
    /* The game was set up by an older version of the app and should be set up again (Install.cs, Format). */
    static final String FORMAT = "4";
    static boolean outdated(Context c) {
        if (!installed(c)) return false;
        try (BufferedReader r = new BufferedReader(new java.io.FileReader(new File(gameDir(c), "installed.txt")))) { return !FORMAT.equals(r.readLine()); }
        catch (java.io.IOException e) { return true; }
    }
    /* Fixes to the game's code need no new setup: the converter makes them in the code it patched before (CodeUpdate.cs, CodeVersion). */
    static final String CODE = "1";
    static boolean codeOutdated(Context c) {
        if (!installed(c)) return false;
        try (BufferedReader r = new BufferedReader(new java.io.FileReader(new File(gameDir(c), "dlls/code.txt")))) { return !CODE.equals(r.readLine()); }
        catch (java.io.IOException e) { return true; }
    }
    static void updateCode(Context c) throws Exception {
        Process p = new ProcessBuilder(new File(c.getApplicationInfo().nativeLibraryDir, "liboriportconverter.so").getPath(), "codeupdate", new File(gameDir(c), "dlls").getPath())
                .redirectErrorStream(true).start();
        String last = "";
        try (BufferedReader r = new BufferedReader(new InputStreamReader(p.getInputStream()))) { for (String l; (l = r.readLine()) != null; ) { last = l; android.util.Log.i("OriPort", "codeupdate: " + l); } }
        if (p.waitFor() != 0) throw new java.io.IOException(last);
    }
    static boolean unfinished(Context c) { return !installed(c) && new File(gameDir(c), "work").isDirectory(); }

    @Override public IBinder onBind(Intent i) { return null; }

    @Override public int onStartCommand(Intent i, int flags, int id) {
        if (i == null || i.getBooleanExtra(STOP, false)) { halt(); if (!running) stopSelf(); return START_NOT_STICKY; }
        if (running) return START_NOT_STICKY;
        running = true; stopping = false; done = total = 0; error = null;
        ((NotificationManager) getSystemService(NOTIFICATION_SERVICE)).createNotificationChannel(
                new NotificationChannel(CHANNEL, "Game setup", NotificationManager.IMPORTANCE_LOW));
        if (Build.VERSION.SDK_INT >= 29) startForeground(1, notification(), ServiceInfo.FOREGROUND_SERVICE_TYPE_DATA_SYNC);
        else startForeground(1, notification());
        /* From the start, also what is there already. Only until that has begun: carrying on later must not start over. */
        boolean delete = i.getBooleanExtra(DELETE, false), again = i.getBooleanExtra(AGAIN, false) && installed(this);
        new Thread(() -> {
            PowerManager.WakeLock wake = ((PowerManager) getSystemService(POWER_SERVICE)).newWakeLock(PowerManager.PARTIAL_WAKE_LOCK, "oriport:install");
            wake.acquire(3 * 60 * 60 * 1000L);
            String bad;
            try { bad = convert(delete, again); } catch (Exception e) { bad = e.toString(); }
            wake.release();
            if (stopping) bad = null;
            error = bad; running = false;
            stopForeground(STOP_FOREGROUND_REMOVE);
            if ((installed(this) && !outdated(this)) || bad != null)
                ((NotificationManager) getSystemService(NOTIFICATION_SERVICE)).notify(2, base(bad == null ? "The game is ready to play" : "The game setup stopped").setAutoCancel(true).build());
            stopSelf();
        }, "install").start();
        return START_NOT_STICKY;
    }

    /* Android allows this kind of service six hours a day; what is done stays done. */
    @Override public void onTimeout(int id, int type) { halt(); }
    @Override public void onDestroy() { halt(); super.onDestroy(); }

    private void halt() { stopping = true; Process p = process; if (p != null) p.destroyForcibly(); }

    /* Returns what went wrong, or null. */
    private String convert(boolean delete, boolean again) throws Exception {
        GameFolder from = GameFolder.saved(this, new Ini(new File(new File(getExternalFilesDir(null), "config"), "install.ini")));
        if (from == null) return "the game folder can't be read any more: choose it again";
        File kit = new File(getFilesDir(), "kit"), out = gameDir(this), icons = new File(getExternalFilesDir(null), "icons");
        KitActivity.deleteTree(kit);
        unpack(getAssets(), "kit", kit);
        out.mkdirs(); icons.mkdirs();

        /* The game's small files now; the big ones (and the levels) when the converter asks for them. */
        File source = new File(out, "work/source"), list = new File(getFilesDir(), "files.txt");
        source.mkdirs();
        java.util.Map<String, GameFolder.Entry> files = from.list(from.id);
        StringBuilder lines = new StringBuilder();
        for (java.util.Map.Entry<String, GameFolder.Entry> f : files.entrySet()) {
            if (stopping) return null;
            String n = f.getKey();
            GameFolder.Entry e = f.getValue();
            if (e.dir) {
                boolean videos = n.equals("StreamingAssets");
                if (!videos && !n.equals("Managed") && !n.equals("Resources")) continue;
                File d = new File(source, n);
                d.mkdirs();
                for (java.util.Map.Entry<String, GameFolder.Entry> k : from.list(e.id).entrySet()) {
                    if (k.getValue().dir) continue;
                    if (videos) new File(d, k.getKey()).createNewFile();       /* only their names matter */
                    else from.copy(k.getValue(), new File(d, k.getKey()));
                }
            } else if (n.endsWith(".assets") || n.startsWith("globalgamemanagers")) from.copy(e, new File(source, n));
            else lines.append(e.size).append(' ').append(n).append('\n');
        }
        try (OutputStream o = new FileOutputStream(list)) { o.write(lines.toString().getBytes("UTF-8")); }

        ActivityManager.MemoryInfo m = new ActivityManager.MemoryInfo();
        ((ActivityManager) getSystemService(ACTIVITY_SERVICE)).getMemoryInfo(m);
        long gb = m.totalMem >> 30;
        int jobs = gb < 4 ? 1 : gb < 6 ? 2 : gb < 8 ? 3 : 4;
        java.util.ArrayList<String> cmd = new java.util.ArrayList<>(java.util.Arrays.asList(
                new File(getApplicationInfo().nativeLibraryDir, "liboriportconverter.so").getPath(),
                "install", source.getPath(), kit.getPath(), out.getPath(), "--icons", icons.getPath(), "--jobs", String.valueOf(jobs), "--files", list.getPath()));
        if (delete) cmd.add("--delete");
        if (again) cmd.add("--again");
        if (!readsDxt()) cmd.add("--etc2");
        ProcessBuilder pb = new ProcessBuilder(cmd).redirectErrorStream(true);
        pb.environment().put("TMPDIR", getCacheDir().getPath());
        pb.environment().put("HOME", getFilesDir().getPath());
        if (stopping) return null;
        Process p = process = pb.start();
        String bad = null, last = "";
        long shown = 0;
        java.io.PrintStream to = new java.io.PrintStream(p.getOutputStream(), true, "UTF-8");
        java.util.concurrent.ExecutorService copiers = java.util.concurrent.Executors.newFixedThreadPool(2);
        try (BufferedReader r = new BufferedReader(new InputStreamReader(p.getInputStream()))) {
            for (String line; (line = r.readLine()) != null; ) {
                last = line;
                if (line.startsWith("progress ")) {
                    String[] w = line.split(" ");
                    done = Integer.parseInt(w[1]); total = Integer.parseInt(w[2]);
                    long now = System.currentTimeMillis();
                    if (now - shown > 1000) { shown = now; ((NotificationManager) getSystemService(NOTIFICATION_SERVICE)).notify(1, notification()); }
                } else if (line.startsWith("need ")) {
                    String n = line.substring(5);
                    copiers.execute(() -> {
                        String answer;
                        try { from.copy(files.get(n), new File(source, n)); answer = "ok " + n; }
                        catch (Exception e) { answer = "fail " + n + " " + String.valueOf(e.getMessage()).replace('\n', ' '); }
                        synchronized (to) { to.println(answer); }
                    });
                } else if (line.startsWith("gone ")) {
                    GameFolder.Entry e = files.get(line.substring(5));
                    try { if (e != null) from.delete(e.id); } catch (Exception ignored) { }      /* it only costs space */
                } else if (line.startsWith("error ")) bad = line.substring(6);
            }
        } catch (java.io.IOException e) { if (!stopping) throw e; }
        finally { copiers.shutdownNow(); }
        int code = p.waitFor();
        if (code == 0) return null;
        return bad != null ? bad : "the converter stopped (" + code + "): " + last;
    }

    /* Whether this phone's GPU reads the PC's texture format. If not, the converter writes another one: Unity would unpack them, using far
     * too much memory. True if it can't tell. */
    private static boolean readsDxt() {
        EGLDisplay d = EGL14.eglGetDisplay(EGL14.EGL_DEFAULT_DISPLAY);
        int[] v = new int[2], n = new int[1];
        EGLConfig[] c = new EGLConfig[1];
        if (!EGL14.eglInitialize(d, v, 0, v, 1)) return true;
        if (!EGL14.eglChooseConfig(d, new int[]{EGL14.EGL_RENDERABLE_TYPE, EGL14.EGL_OPENGL_ES2_BIT, EGL14.EGL_SURFACE_TYPE, EGL14.EGL_PBUFFER_BIT, EGL14.EGL_NONE}, 0, c, 0, 1, n, 0) || n[0] == 0) return true;
        EGLContext x = EGL14.eglCreateContext(d, c[0], EGL14.EGL_NO_CONTEXT, new int[]{EGL14.EGL_CONTEXT_CLIENT_VERSION, 2, EGL14.EGL_NONE}, 0);
        EGLSurface s = EGL14.eglCreatePbufferSurface(d, c[0], new int[]{EGL14.EGL_WIDTH, 1, EGL14.EGL_HEIGHT, 1, EGL14.EGL_NONE}, 0);
        String has = EGL14.eglMakeCurrent(d, s, s, x) ? GLES20.glGetString(GLES20.GL_EXTENSIONS) : null;
        EGL14.eglMakeCurrent(d, EGL14.EGL_NO_SURFACE, EGL14.EGL_NO_SURFACE, EGL14.EGL_NO_CONTEXT);
        EGL14.eglDestroySurface(d, s);
        EGL14.eglDestroyContext(d, x);
        return has == null || has.contains("texture_compression_s3tc");
    }

    /* A folder of the APK's assets, as files: the converter is a separate program and can't read them in place. */
    private static void unpack(AssetManager am, String path, File to) throws java.io.IOException {
        String[] kids = am.list(path);
        if (kids != null && kids.length > 0) { to.mkdirs(); for (String k : kids) unpack(am, path + "/" + k, new File(to, k.endsWith(".dll.bytes") ? k.substring(0, k.length() - 6) : k)); return; }
        try (InputStream in = am.open(path); OutputStream o = new FileOutputStream(to)) { KitActivity.pipe(in, o); }
    }

    private Notification.Builder base(String title) {
        return new Notification.Builder(this, CHANNEL).setSmallIcon(android.R.drawable.stat_sys_download).setContentTitle(title)
                .setContentIntent(PendingIntent.getActivity(this, 0, new Intent(this, OriLauncherActivity.class), PendingIntent.FLAG_IMMUTABLE));
    }
    private Notification notification() {
        int d = done, t = total;
        return base("Setting up the game").setOngoing(true).setOnlyAlertOnce(true).setProgress(t, d, t == 0).setContentText(t == 0 ? "Starting…" : (int) (d * 100L / t) + "%").build();
    }
}
