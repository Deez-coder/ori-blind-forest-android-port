/* OriLauncherActivity - OriPort's launcher (the app's entry point), built on the user's launcher UI kit (KitActivity).
 *
 * The game only starts from here ("launcher requirement"): Play is enabled once the player's own copy of the game has been
 * converted on this phone (InstallService).
 *
 * Contract with the game (OriGameActivity + the Unity side):
 *   - settings: <external files>/config/graphics.ini and controls.ini (kit Ini format). The game reads graphics.ini at
 *     start; the touch controls re-read controls.ini while the game runs;
 *   - game data: <external files>/game/ (shared, scenes, dlls), complete once installed.txt is there;
 *   - logs: Unity's player log (Player.log in the external files folder) plus logcat, zipped by Export logs.
 *
 * GPL-3.0-or-later. */
package com.oriport.android;

import android.content.Intent;
import android.content.pm.PackageManager;
import android.net.Uri;
import android.os.Build;
import android.os.Environment;
import android.provider.DocumentsContract;
import android.provider.Settings;
import android.widget.Button;
import android.widget.LinearLayout;
import android.widget.ProgressBar;
import android.widget.TextView;

import java.io.File;
import java.io.FileInputStream;
import java.io.FileOutputStream;
import java.io.InputStream;
import java.io.OutputStream;
import java.nio.charset.StandardCharsets;
import java.util.zip.ZipEntry;
import java.util.zip.ZipOutputStream;

public class OriLauncherActivity extends KitActivity {
    static final int REQ_FOLDER = 1, REQ_LOGS = 2;

    File root, config, data;

    @Override protected void onCreate(android.os.Bundle b) {
        root = getExternalFilesDir(null);                  /* before super.onCreate: it draws the first page */
        config = new File(root, "config");
        data = InstallService.gameDir(this);
        config.mkdirs();
        super.onCreate(b);
    }

    @Override protected String title() { return "OriPort"; }
    @Override protected String subtitle() { return "Android port · " + appVersion() + " · built from your own copy of the game"; }
    @Override protected String[] tabs() { return new String[]{"Game", "Graphics", "Controls", "Advanced"}; }
    @Override protected void buildPage(int t) {
        switch (t) {
            case 0: gamePage(); break;
            case 1: graphicsPage(); break;
            case 2: controlsPage(); break;
            default: advancedPage(); break;
        }
    }

    Ini graphics() { return new Ini(new File(config, "graphics.ini")); }
    Ini controls() { return new Ini(new File(config, "controls.ini")); }

    /* ------------------------------------------------------------ Game: set up once, then Play */
    Ini install() { return new Ini(new File(config, "install.ini")); }

    void gamePage() {
        boolean have = InstallService.installed(this), busy = InstallService.running;
        LinearLayout card = card();
        card.addView(text("Ori and the Blind Forest", 20, TEXT, true));
        card.addView(text("Definitive Edition", 13, DIM, false));
        card.addView(space(12));
        card.addView(statusLine("Game", have ? "ready" : busy ? "setting up" : "not set up yet", have ? OK : WARN));
        if (have) {
            card.addView(space(16));
            Button play = button("▶  Play", ACCENT);
            play.setTextSize(18);
            play.setOnClickListener(v -> startActivity(new Intent(this, OriGameActivity.class)
                    .putExtra(OriGameActivity.EXTRA_DATA_ROOT, data.getAbsolutePath())));
            card.addView(play, fullWidth(56));
        }
        content.addView(card);
        if (busy) progressCard(); else if (!have) setupCard(); else leftoversCard();
    }

    void progressCard() {
        LinearLayout c = card();
        c.addView(header("Setting up the game"));
        TextView line = text("Starting…", 15, TEXT, false);
        ProgressBar bar = new ProgressBar(this, null, android.R.attr.progressBarStyleHorizontal);
        bar.setProgressTintList(android.content.res.ColorStateList.valueOf(ACCENT2));
        c.addView(line);
        c.addView(space(6));
        c.addView(bar, fullWidth(12));
        c.addView(space(8));
        c.addView(text("About 10 minutes on a fast phone, longer on others. You can use other apps or turn the screen off meanwhile. "
                + "The phone will get warm.", 13, DIM, false));
        c.addView(space(10));
        Button stop = button("Stop", CARD2);
        stop.setOnClickListener(v -> confirm("Stop setting up? You can carry on later from where it was.", "Stop",
                () -> startService(new Intent(this, InstallService.class).putExtra(InstallService.STOP, true))));
        c.addView(stop, fullWidth(48));
        content.addView(c);
        bar.post(new Runnable() {
            @Override public void run() {
                if (!bar.isAttachedToWindow()) return;          /* the page was redrawn */
                if (!InstallService.running) { show(tab); return; }
                int d = InstallService.done, t = InstallService.total;
                bar.setIndeterminate(t == 0);
                bar.setMax(t); bar.setProgress(d);
                line.setText(t == 0 ? "Starting…" : (int) (d * 100L / t) + "%");
                bar.postDelayed(this, 500);
            }
        });
    }

    void setupCard() {
        LinearLayout c = card();
        boolean unfinished = InstallService.unfinished(this);
        c.addView(header(unfinished ? "Carry on setting up" : "Set up the game"));
        c.addView(text("You need your own PC copy of Ori and the Blind Forest: Definitive Edition. Put its folder on this phone, and the app "
                + "gets it ready to play. Nothing is sent anywhere.", 13, DIM, false));
        if (InstallService.error != null) { c.addView(space(6)); c.addView(warning("It stopped: " + InstallService.error)); }
        c.addView(space(10));

        File src = source();
        c.addView(statusLine("Game folder", src != null ? "found" : "not chosen", src != null ? OK : WARN));
        if (src != null) c.addView(text(src.getPath(), 11, DIM, false));
        c.addView(space(6));
        Button pick = button(src == null ? "Choose the game folder…" : "Choose another folder…", src == null ? ACCENT2 : CARD2);
        pick.setOnClickListener(v -> {
            if (allFiles()) startActivityForResult(new Intent(Intent.ACTION_OPEN_DOCUMENT_TREE), REQ_FOLDER);
            else confirm("To read the game where it is, instead of copying all 11 GB, the app needs access to your files. On the next screen, "
                    + "turn it on for OriPort, then come back.", "Continue", this::askAllFiles);
        });
        c.addView(pick, fullWidth(48));
        if (src == null) { content.addView(c); return; }

        c.addView(space(8));
        Ini ini = install();
        c.addView(toggle(ini, "delete", "Delete the game files as it goes", "on", "off", "off",
                "Saves about 4 GB of space while setting up. If it fails partway, you may have to copy the game to the phone again."));
        boolean del = "on".equals(ini.get("delete", "off"));
        long free = new android.os.StatFs(root.getPath()).getAvailableBytes(), need = (del ? 1L : 5L) << 30;
        if (unfinished) need = 1L << 30;
        c.addView(statusLine("Free space", String.format(java.util.Locale.getDefault(), "%.1f GB", free / 1073741824.0), free >= need ? DIM : WARN));
        if (free < need) c.addView(warning("It needs about " + (need >> 30) + " GB free" + (del ? "." : ", or 1 GB with the switch above on.")));
        c.addView(space(8));
        Button go = button(unfinished ? "Carry on" : "Set up the game", ACCENT);
        go.setTextSize(18);
        go.setOnClickListener(v -> {
            boolean d = "on".equals(install().get("delete", "off"));
            if (d) confirm("The game files in " + src.getPath() + " will be deleted from this phone as they are converted. This can't be undone. "
                    + "Keep a copy somewhere else.", "Delete as it goes", () -> start(src, true));
            else start(src, false);
        });
        c.addView(go, fullWidth(56));
        content.addView(c);
    }

    /* Space the switch shows depends on it. */
    @Override protected void onToggle(Ini ini, String key, boolean on) { if (key.equals("delete")) content.post(() -> show(tab)); }

    void start(File src, boolean delete) {
        if (Build.VERSION.SDK_INT >= 33 && checkSelfPermission("android.permission.POST_NOTIFICATIONS") != PackageManager.PERMISSION_GRANTED
                && !"on".equals(install().get("asked_notifications", "off"))) {
            install().set("asked_notifications", "on");
            requestPermissions(new String[]{"android.permission.POST_NOTIFICATIONS"}, 2);      /* progress; works without */
        }
        startForegroundService(new Intent(this, InstallService.class).putExtra(InstallService.SOURCE, src.getPath()).putExtra(InstallService.DELETE, delete));
        content.postDelayed(() -> show(0), 300);
    }

    /* After setting up: the player's files are not needed any more. */
    void leftoversCard() {
        File src = source();
        if (src == null) return;
        LinearLayout c = card();
        c.addView(header("Original game files"));
        c.addView(text("The game no longer needs them. You can delete them to free space, or keep them:\n" + src.getPath(), 13, DIM, false));
        c.addView(space(8));
        Button b = button("Delete the original files", CARD2);
        b.setOnClickListener(v -> confirm("Delete everything in " + src.getPath() + " from this phone? This can't be undone.", "Delete",
                () -> background("Deleting…", () -> deleteTree(src), () -> show(0))));
        c.addView(b, fullWidth(48));
        content.addView(c);
    }

    /* The game's data folder: in the folder the player chose, or in "import" in the app's own folder (no permission needed). */
    File source() {
        String picked = install().get("source", "");
        File f = picked.isEmpty() ? null : findGame(new File(picked), 3);
        return f != null ? f : findGame(new File(root, "import"), 3);
    }
    static File findGame(File dir, int depth) {
        if (new File(dir, "globalgamemanagers").isFile() && new File(dir, "Managed/Assembly-CSharp.dll").isFile()) return dir;
        if (depth == 0) return null;
        File[] kids = dir.listFiles(File::isDirectory);
        if (kids != null) for (File k : kids) { File f = findGame(k, depth - 1); if (f != null) return f; }
        return null;
    }

    boolean allFiles() {
        if (Build.VERSION.SDK_INT >= 30) return Environment.isExternalStorageManager();
        return checkSelfPermission("android.permission.WRITE_EXTERNAL_STORAGE") == PackageManager.PERMISSION_GRANTED;
    }
    void askAllFiles() {
        if (Build.VERSION.SDK_INT < 30) { requestPermissions(new String[]{"android.permission.READ_EXTERNAL_STORAGE", "android.permission.WRITE_EXTERNAL_STORAGE"}, 1); return; }
        try { startActivity(new Intent(Settings.ACTION_MANAGE_APP_ALL_FILES_ACCESS_PERMISSION, Uri.parse("package:" + getPackageName()))); }
        catch (Exception e) { startActivity(new Intent(Settings.ACTION_MANAGE_ALL_FILES_ACCESS_PERMISSION)); }
    }
    /* A picked folder as a path: "primary:Download/Ori" -> /storage/emulated/0/Download/Ori, "1234-ABCD:Ori" (memory card) -> /storage/1234-ABCD/Ori. */
    static File pathOf(Uri tree) {
        if (!"com.android.externalstorage.documents".equals(tree.getAuthority())) return null;
        String id = DocumentsContract.getTreeDocumentId(tree);
        int c = id.indexOf(':');
        if (c < 0) return null;
        String vol = id.substring(0, c), rest = id.substring(c + 1);
        if (vol.equals("home")) { vol = "primary"; rest = "Documents/" + rest; }
        return new File(vol.equals("primary") ? Environment.getExternalStorageDirectory() : new File("/storage", vol), rest);
    }

    /* ------------------------------------------------------------ Graphics */
    void graphicsPage() {
        Ini g = graphics();
        LinearLayout d = card();
        d.addView(header("Display"));
        d.addView(toggle(g, "fps_counter", "FPS counter", "on", "off", "off", "The frame rate in a corner of the screen."));
        content.addView(d);
        d.addView(warning("Ori runs its world at a fixed 60 steps a second: when the phone can't keep 60 fps the game "
                + "slows down rather than skipping. Lower the resolution in the game's own options until it holds 60."));
        content.addView(note("Changes apply the next time the game starts."));
    }

    /* ------------------------------------------------------------ Controls */
    void controlsPage() {
        Ini c = controls();
        LinearLayout t = card();
        t.addView(header("Touch controls"));
        t.addView(choice(c, "touch", "Show touch controls", new String[]{"auto", "on", "off"}, new String[]{"Auto", "Always", "Off"}, "auto",
                "Auto hides them while a controller is in use and brings them back at the next touch."));
        t.addView(slider(c, "touch_opacity", "Opacity", 10, 100, 5, 80, "%", 0.01f, null));
        t.addView(slider(c, "touch_scale", "Size", 60, 160, 5, 100, "%", 0.01f, null));
        Button edit = button("Edit touch layout", ACCENT2);
        edit.setOnClickListener(v -> startActivity(new Intent(this, TouchLayoutEditorActivity.class)));
        t.addView(edit, fullWidth(48));
        content.addView(t);

        LinearLayout p = card();
        p.addView(header("Controller"));
        p.addView(text("Any Bluetooth or USB gamepad works; Xbox-style buttons: A jump, X Spirit Flame, B Soul Link, Y Bash, "
                + "RT glide and grab, LT Charge Jump.", 13, DIM, false));
        p.addView(toggle(c, "vibration", "Vibration", "on", "off", "on", "Rumble on controllers that have it."));
        content.addView(p);
        content.addView(note("Touch changes are picked up while the game runs."));
    }

    /* ------------------------------------------------------------ Advanced: logs, reset */
    void advancedPage() {
        LinearLayout lg = card();
        lg.addView(header("Logs"));
        File log = new File(root, "Player.log");
        lg.addView(statusLine("Last game log", log.exists() ? new java.text.SimpleDateFormat("d MMM yyyy, HH:mm", java.util.Locale.getDefault())
                .format(new java.util.Date(log.lastModified())) : "none yet", DIM));
        lg.addView(text("Export makes a .zip to share when reporting a problem: the game's log, this app's Android log, the settings "
                + "files, and the phone model, Android version and app version. No save or game files.", 12, DIM, false));
        lg.addView(space(8));
        Button el = button("Export logs…", CARD2);
        el.setOnClickListener(v -> {
            Intent i = new Intent(Intent.ACTION_CREATE_DOCUMENT);
            i.addCategory(Intent.CATEGORY_OPENABLE);
            i.setType("application/zip");
            i.putExtra(Intent.EXTRA_TITLE, "oriport-logs-" + new java.text.SimpleDateFormat("yyyyMMdd-HHmm", java.util.Locale.ROOT).format(new java.util.Date()) + ".zip");
            startActivityForResult(i, REQ_LOGS);
        });
        lg.addView(el, fullWidth(48));
        content.addView(lg);

        LinearLayout r = card();
        r.addView(header("Reset"));
        Button rg = button("Graphics settings to defaults", CARD2);
        rg.setOnClickListener(v -> confirm("Reset graphics settings?", "Reset", () -> { new File(config, "graphics.ini").delete(); show(tab); }));
        r.addView(rg, fullWidth(48));
        r.addView(space(6));
        Button rc = button("Control settings and touch layout to defaults", CARD2);
        rc.setOnClickListener(v -> confirm("Reset control settings and the touch layout?", "Reset", () -> { new File(config, "controls.ini").delete(); show(tab); }));
        r.addView(rc, fullWidth(48));
        r.addView(space(6));
        Button rd = button("Remove the game data", CARD2);
        rd.setEnabled(!InstallService.running);
        rd.setOnClickListener(v -> confirm("Remove the converted game? You would have to set it up again. Saves are kept.", "Remove", () ->
                background("Removing…", () -> deleteTree(data), () -> show(0))));
        r.addView(rd, fullWidth(48));
        content.addView(r);
        content.addView(note("App folder: " + root.getAbsolutePath()));
    }

    @Override protected void onActivityResult(int req, int res, Intent result) {
        super.onActivityResult(req, res, result);
        if (res != RESULT_OK || result == null || result.getData() == null) return;
        Uri u = result.getData();
        if (req == REQ_FOLDER) {
            File f = pathOf(u);
            if (f == null) { toast("Choose a folder on this phone or its memory card"); return; }
            if (findGame(f, 3) == null) { toast("The game isn't in that folder"); return; }
            install().set("source", f.getPath());
            show(0);
        }
        else if (req == REQ_LOGS) background("Exporting the logs…", () -> exportLogs(u), () -> toast("Logs exported"));
    }

    /* The game's log, this app's own logcat (Android shows an app only its own lines), the settings and what phone it is. */
    void exportLogs(Uri out) throws Exception {
        try (ZipOutputStream z = new ZipOutputStream(getContentResolver().openOutputStream(out))) {
            String info = "app " + appVersion() + "\nandroid " + Build.VERSION.RELEASE + " (api " + Build.VERSION.SDK_INT + ")\n"
                    + "phone " + Build.MANUFACTURER + " " + Build.MODEL + "\n"
                    + (Build.VERSION.SDK_INT >= 31 ? "chip " + Build.SOC_MANUFACTURER + " " + Build.SOC_MODEL + "\n" : "")
                    + "abi " + String.join(" ", Build.SUPPORTED_ABIS) + "\n"
                    + "game " + (InstallService.installed(this) ? "installed" : InstallService.unfinished(this) ? "unfinished" : "missing") + "\n";
            z.putNextEntry(new ZipEntry("info.txt"));
            z.write(info.getBytes(StandardCharsets.UTF_8));
            z.closeEntry();
            String[][] files = {{"Player.log", "Player.log"}, {"Player-prev.log", "Player-prev.log"},
                                {"config/graphics.ini", "graphics.ini"}, {"config/controls.ini", "controls.ini"},
                                {"game/install.log", "install.log"}};
            for (String[] f : files) {
                File src = new File(root, f[0]);
                if (!src.isFile()) continue;
                z.putNextEntry(new ZipEntry(f[1]));
                try (InputStream in = new FileInputStream(src)) { pipe(in, z); }
                z.closeEntry();
            }
            Process p = new ProcessBuilder("logcat", "-d", "-v", "threadtime", "-b", "main,system,crash").redirectErrorStream(true).start();
            z.putNextEntry(new ZipEntry("logcat.txt"));
            try (InputStream in = p.getInputStream()) { pipe(in, z); }
            z.closeEntry();
            p.waitFor();
        }
    }
}
