/* ExampleLauncherActivity - a working launcher built on KitActivity, laid out as SMO Android Port's: Game, Graphics,
 * Controls, Advanced, Mods. Every text and setting here is a placeholder: rename them for the new game, keep the shape.
 *
 * The contract with the native side (the same as in SMO Android Port):
 *   - settings live in <external files>/config/*.ini (graphics.ini, controls.ini, mods.ini); the launcher writes them,
 *     the native code reads them at start (and may read some again while running);
 *   - the user's game files are copied into <external files>/ (here: a folder the user picks; replace with your own import);
 *   - Play starts the game activity (a NativeActivity in its own ":game" process in SMO Android Port, so leaving the game
 *     ends that process and the launcher stays);
 *   - logs: the native code writes <external files>/log.txt; Export logs zips it with the settings and the phone's facts.
 */
package com.example.launcher;

import android.content.Intent;
import android.net.Uri;
import android.provider.DocumentsContract;
import android.widget.Button;
import android.widget.LinearLayout;

import java.io.File;
import java.io.FileInputStream;
import java.io.FileOutputStream;
import java.io.InputStream;
import java.io.OutputStream;
import java.nio.charset.StandardCharsets;
import java.util.zip.ZipEntry;
import java.util.zip.ZipOutputStream;

public class ExampleLauncherActivity extends KitActivity {
    static final int REQ_GAME = 1, REQ_DRIVER = 2, REQ_MOD = 3, REQ_LOGS = 4;
    /* The game's activity. Replace with YourGameActivity.class once it exists; a class name keeps this file compiling alone. */
    static final String GAME_ACTIVITY = "com.example.launcher.GameActivity";

    File root, config;

    @Override protected void onCreate(android.os.Bundle b) {
        root = getExternalFilesDir(null);                  /* before super.onCreate: it draws the first page */
        config = new File(root, "config");
        config.mkdirs();
        super.onCreate(b);
    }

    @Override protected String title() { return "My Game"; }
    @Override protected String subtitle() { return "Native Android port · beta " + appVersion() + " · your own game files"; }
    @Override protected String[] tabs() { return new String[]{"Game", "Graphics", "Controls", "Advanced", "Mods"}; }
    @Override protected void buildPage(int t) {
        switch (t) {
            case 0: gamePage(); break;
            case 1: graphicsPage(); break;
            case 2: controlsPage(); break;
            case 3: advancedPage(); break;
            default: modsPage(); break;
        }
    }

    Ini graphics() { return new Ini(new File(config, "graphics.ini")); }
    Ini controls() { return new Ini(new File(config, "controls.ini")); }

    /* ------------------------------------------------------------ Game: what is installed, then Play */
    void gamePage() {
        boolean have = gameInstalled();
        LinearLayout card = card();
        card.addView(text("My Game", 20, TEXT, true));
        card.addView(text("Version 1.0.0 · recompiled for this phone", 13, DIM, false));
        card.addView(space(12));
        card.addView(statusLine("Game files", have ? "installed" : "missing", have ? OK : WARN));
        card.addView(statusLine("Resolution", Math.round(parse(graphics().get("resolution_scale", "1.00"), 1f) * 100) + "% of the game's size", DIM));
        card.addView(space(16));
        Button play = button(have ? "▶  Play" : "Import game files first", have ? ACCENT : CARD2);
        play.setTextSize(18);
        play.setEnabled(have);
        play.setOnClickListener(v -> {
            try { startActivity(new Intent().setClassName(this, GAME_ACTIVITY)); }
            catch (Exception e) { toast("The game activity is not in this app yet"); }
        });
        card.addView(play, fullWidth(56));
        content.addView(card);

        LinearLayout imp = card();
        imp.addView(header("Game files"));
        imp.addView(text("From YOUR copy of the game. The files are copied into this app's own folder. Nothing is sent anywhere.", 13, DIM, false));
        imp.addView(space(8));
        Button pick = button("Import from a folder…", have ? CARD2 : ACCENT2);
        pick.setOnClickListener(v -> startActivityForResult(new Intent(Intent.ACTION_OPEN_DOCUMENT_TREE), REQ_GAME));
        imp.addView(pick, fullWidth(48));
        imp.addView(space(6));
        imp.addView(text("Folder: " + root.getAbsolutePath(), 11, DIM, false));
        content.addView(imp);
    }

    /* ------------------------------------------------------------ Graphics: one card per group, every widget kind */
    void graphicsPage() {
        Ini g = graphics();
        LinearLayout c = card();
        c.addView(header("Performance"));
        c.addView(slider(g, "fps_cap", "FPS limit", 20, 60, 5, 60, "", 1f, "60 = no limit."));
        c.addView(choice(g, "boost", "CPU boost", new String[]{"auto", "on", "off"}, new String[]{"Auto", "Always", "Off"}, "auto",
                "Keeps the CPU clocks up so heavy scenes hold the frame rate. Always: the most fps, the warmest."));
        if ("on".equalsIgnoreCase(g.get("boost", "auto")))       /* a warning that depends on a choice: the page is rebuilt at each choice */
            c.addView(warning("Always on makes the phone warmer and drains the battery faster."));
        content.addView(c);

        LinearLayout r = card();
        r.addView(header("Resolution"));
        r.addView(slider(g, "resolution_scale", "Resolution scale", 25, 200, 5, 100, "%", 0.01f, "100% = the game's own size."));
        r.addView(toggle(g, "widescreen", "Widescreen", "on", "off", "on", "Fills a wide phone screen instead of black bars."));
        content.addView(r);

        LinearLayout d = card();
        d.addView(header("Display"));
        d.addView(choice(g, "vsync", "Presentation", new String[]{"on", "mailbox", "off"}, new String[]{"VSync", "Mailbox", "Off"}, "mailbox", null));
        d.addView(toggle(g, "fps_counter", "FPS counter", "on", "off", "on", "The frame rate in the top left corner."));
        d.addView(slider(g, "fps_size", "Overlay size", 50, 200, 10, 100, "%", 1f, null));
        content.addView(d);
        content.addView(note("Changes apply the next time the game starts."));
    }

    /* ------------------------------------------------------------ Controls */
    void controlsPage() {
        Ini c = controls();
        LinearLayout t = card();
        t.addView(header("Touch controls"));
        t.addView(choice(c, "touch", "Show touch controls", new String[]{"auto", "on", "off"}, new String[]{"Auto", "Always", "Off"}, "auto",
                "Auto hides them while a controller is in use."));
        t.addView(slider(c, "touch_opacity", "Opacity", 10, 100, 5, 45, "%", 0.01f, null));
        t.addView(slider(c, "touch_scale", "Size", 60, 160, 5, 100, "%", 0.01f, null));
        content.addView(t);

        LinearLayout p = card();
        p.addView(header("Controller"));
        p.addView(slider(c, "deadzone", "Stick dead zone", 0, 50, 1, 15, "%", 0.01f, null));
        p.addView(toggle(c, "motion", "Motion controls", "on", "off", "on", "The phone's own sensors."));
        content.addView(p);
        content.addView(note("Controller and touch changes are picked up while the game runs."));
    }

    /* ------------------------------------------------------------ Advanced: driver, logs, reset */
    void advancedPage() {
        LinearLayout c = card();
        c.addView(header("Graphics driver"));
        File drv = new File(root, "driver");
        String[] k = drv.list();
        c.addView(statusLine("Installed custom driver", k != null && k.length > 0 ? "installed" : "none", DIM));
        c.addView(choice(graphics(), "driver", "Use", new String[]{"custom", "system"}, new String[]{"Custom if installed", "Phone's own"}, "custom", null));
        Button imp = button("Install a driver package (.zip)…", CARD2);
        imp.setOnClickListener(v -> startActivityForResult(openZip(), REQ_DRIVER));
        c.addView(imp, fullWidth(48));
        c.addView(space(6));
        Button rm = button("Remove the custom driver", CARD2);
        rm.setOnClickListener(v -> { deleteTree(drv); toast("Custom driver removed"); show(tab); });
        c.addView(rm, fullWidth(48));
        content.addView(c);

        LinearLayout lg = card();
        lg.addView(header("Logs"));
        File log = new File(root, "log.txt");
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
            i.putExtra(Intent.EXTRA_TITLE, "mygame-logs-" + new java.text.SimpleDateFormat("yyyyMMdd-HHmm", java.util.Locale.ROOT).format(new java.util.Date()) + ".zip");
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
        Button rc = button("Control settings to defaults", CARD2);
        rc.setOnClickListener(v -> confirm("Reset control settings?", "Reset", () -> { new File(config, "controls.ini").delete(); show(tab); }));
        r.addView(rc, fullWidth(48));
        content.addView(r);
    }

    /* ------------------------------------------------------------ Mods: one switch per folder in mods/ */
    void modsPage() {
        File mods = new File(root, "mods");
        mods.mkdirs();
        Ini m = new Ini(new File(config, "mods.ini"));
        LinearLayout c = card();
        c.addView(header("Mods"));
        c.addView(text("A mod is a folder of files that replace the game's own. Mods higher in the list win when two change the same file.", 13, DIM, false));
        c.addView(space(8));
        File[] list = mods.listFiles(File::isDirectory);
        if (list != null) java.util.Arrays.sort(list);
        if (list == null || list.length == 0) c.addView(text("No mods installed.", 14, DIM, false));
        else for (File f : list) c.addView(toggle(m, f.getName(), f.getName(), "on", "off", "on", null));
        c.addView(space(10));
        Button imp = button("Install a mod (.zip)…", CARD2);
        imp.setOnClickListener(v -> startActivityForResult(openZip(), REQ_MOD));
        c.addView(imp, fullWidth(48));
        content.addView(c);
        content.addView(note("Mods: " + mods.getAbsolutePath()));
    }

    /* ------------------------------------------------------------ file pickers */
    Intent openZip() {
        Intent i = new Intent(Intent.ACTION_OPEN_DOCUMENT);
        i.addCategory(Intent.CATEGORY_OPENABLE);
        i.setType("application/zip");
        return i;
    }

    @Override protected void onActivityResult(int req, int res, Intent data) {
        super.onActivityResult(req, res, data);
        if (res != RESULT_OK || data == null || data.getData() == null) return;
        Uri u = data.getData();
        if (req == REQ_GAME) background("Copying game files…", () -> copyTree(u, DocumentsContract.getTreeDocumentId(u), root),
                () -> { toast(gameInstalled() ? "Game files imported" : "No game files found in that folder"); show(0); });
        else if (req == REQ_DRIVER) background("Installing the driver…", () -> unzip(u, new File(root, "driver"), true), () -> show(3));
        else if (req == REQ_MOD) background("Installing the mod…", () -> unzip(u, new File(new File(root, "mods"), modName(u)), true), () -> show(4));
        else if (req == REQ_LOGS) background("Exporting the logs…", () -> exportLogs(u), () -> toast("Logs exported"));
    }

    /* What counts as installed: change to the files your game needs. */
    boolean gameInstalled() {
        String[] k = new File(root, "romfs").list();
        return k != null && k.length > 0;
    }

    void copyTree(Uri tree, String docId, File dest) throws Exception {
        Uri kids = DocumentsContract.buildChildDocumentsUriUsingTree(tree, docId);
        try (android.database.Cursor cur = getContentResolver().query(kids, new String[]{
                DocumentsContract.Document.COLUMN_DOCUMENT_ID, DocumentsContract.Document.COLUMN_DISPLAY_NAME,
                DocumentsContract.Document.COLUMN_MIME_TYPE}, null, null, null)) {
            while (cur != null && cur.moveToNext()) {
                String id = cur.getString(0), name = cur.getString(1), mime = cur.getString(2);
                File out = new File(dest, name);
                if (DocumentsContract.Document.MIME_TYPE_DIR.equals(mime)) { out.mkdirs(); copyTree(tree, id, out); }
                else try (InputStream in = getContentResolver().openInputStream(DocumentsContract.buildDocumentUriUsingTree(tree, id));
                          OutputStream os = new FileOutputStream(out)) { pipe(in, os); }
            }
        }
    }

    String modName(Uri u) {
        String n = u.getLastPathSegment();
        n = n == null ? "mod" : n.substring(n.lastIndexOf('/') + 1).replaceAll("(?i)\\.zip$", "").replaceAll("[^A-Za-z0-9 _.-]", "_");
        return n.isEmpty() ? "mod" : n;
    }

    /* The game's logs, this app's own logcat (Android shows an app only its own lines), the settings and what phone it is. */
    void exportLogs(Uri out) throws Exception {
        try (ZipOutputStream z = new ZipOutputStream(getContentResolver().openOutputStream(out))) {
            String info = "app " + appVersion() + "\nandroid " + android.os.Build.VERSION.RELEASE + " (api " + android.os.Build.VERSION.SDK_INT + ")\n"
                    + "phone " + android.os.Build.MANUFACTURER + " " + android.os.Build.MODEL + "\n"
                    + "chip " + android.os.Build.SOC_MANUFACTURER + " " + android.os.Build.SOC_MODEL + "\n"
                    + "abi " + String.join(" ", android.os.Build.SUPPORTED_ABIS) + "\n";
            z.putNextEntry(new ZipEntry("info.txt"));
            z.write(info.getBytes(StandardCharsets.UTF_8));
            z.closeEntry();
            String[][] files = {{"log.txt", "log.txt"}, {"log.prev.txt", "log.prev.txt"}, {"config/graphics.ini", "graphics.ini"},
                                {"config/controls.ini", "controls.ini"}, {"config/mods.ini", "mods.ini"}};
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
