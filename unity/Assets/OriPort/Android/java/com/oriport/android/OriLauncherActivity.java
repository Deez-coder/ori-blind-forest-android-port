/* OriLauncherActivity - OriPort's launcher (the app's entry point), built on the user's launcher UI kit (KitActivity).
 *
 * The game only starts from here ("launcher requirement"): Play is enabled once a data pack made by the OriPort builder
 * from the player's own copy of the game is in place.
 *
 * Contract with the game (OriGameActivity + the Unity side):
 *   - settings: <external files>/config/graphics.ini and controls.ini (kit Ini format). The game reads graphics.ini at
 *     start; the touch controls re-read controls.ini while the game runs;
 *   - data pack: <external files>/data/, with oriport-datapack.json written by the builder;
 *   - logs: Unity's player log (Player.log in the external files folder) plus logcat, zipped by Export logs.
 *
 * GPL-3.0-or-later. */
package com.oriport.android;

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

public class OriLauncherActivity extends KitActivity {
    static final int REQ_DATA = 1, REQ_LOGS = 2;
    static final String MARKER = "oriport-datapack.json";

    File root, config, data;

    @Override protected void onCreate(android.os.Bundle b) {
        root = getExternalFilesDir(null);                  /* before super.onCreate: it draws the first page */
        config = new File(root, "config");
        data = new File(root, "data");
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

    /* ------------------------------------------------------------ Game: what is installed, then Play */
    void gamePage() {
        boolean have = dataInstalled();
        LinearLayout card = card();
        card.addView(text("Ori and the Blind Forest", 20, TEXT, true));
        card.addView(text("Definitive Edition · runs from the data pack you made with the OriPort builder", 13, DIM, false));
        card.addView(space(12));
        card.addView(statusLine("Data pack", have ? "installed" : "missing", have ? OK : WARN));
        card.addView(statusLine("Resolution", Math.round(parse(graphics().get("resolution_scale", "1.00"), 1f) * 100) + "%", DIM));
        card.addView(statusLine("Quality", graphics().get("quality", "auto"), DIM));
        card.addView(space(16));
        Button play = button(have ? "▶  Play" : "Import the data pack first", have ? ACCENT : CARD2);
        play.setTextSize(18);
        play.setEnabled(have);
        play.setOnClickListener(v -> startActivity(new Intent(this, OriGameActivity.class)
                .putExtra(OriGameActivity.EXTRA_DATA_ROOT, data.getAbsolutePath())));
        card.addView(play, fullWidth(56));
        content.addView(card);

        LinearLayout imp = card();
        imp.addView(header("Data pack"));
        imp.addView(text("Made on your PC by the OriPort builder from YOUR Steam copy of the game. It is copied into this "
                + "app's own folder; nothing is downloaded or sent anywhere.", 13, DIM, false));
        imp.addView(space(8));
        Button pick = button("Import from a folder…", have ? CARD2 : ACCENT2);
        pick.setOnClickListener(v -> startActivityForResult(new Intent(Intent.ACTION_OPEN_DOCUMENT_TREE), REQ_DATA));
        imp.addView(pick, fullWidth(48));
        imp.addView(space(6));
        imp.addView(text("Faster for a big pack: copy the pack's folder over USB to " + data.getAbsolutePath()
                + " and come back to this page.", 11, DIM, false));
        content.addView(imp);
    }

    /* ------------------------------------------------------------ Graphics */
    void graphicsPage() {
        Ini g = graphics();
        LinearLayout q = card();
        q.addView(header("Quality"));
        q.addView(choice(g, "quality", "Preset", new String[]{"auto", "low", "medium", "high"},
                new String[]{"Auto", "Low", "Medium", "High"}, "auto",
                "Auto picks by your phone's graphics chip. Low turns down blur, glow and particle collisions."));
        q.addView(warning("Ori runs its world at a fixed 60 steps a second: when the phone can't keep 60 fps the game "
                + "slows down rather than skipping. Lower the preset or the resolution until it holds 60."));
        content.addView(q);

        LinearLayout r = card();
        r.addView(header("Resolution"));
        r.addView(slider(g, "resolution_scale", "Resolution scale", 50, 100, 5, 100, "%", 0.01f,
                "Below 100% renders fewer pixels and scales up: smoother on slower phones, a little softer."));
        content.addView(r);

        LinearLayout d = card();
        d.addView(header("Display"));
        d.addView(toggle(g, "fps_counter", "FPS counter", "on", "off", "off", "The frame rate in a corner of the screen."));
        content.addView(d);
        content.addView(note("Changes apply the next time the game starts."));
    }

    /* ------------------------------------------------------------ Controls */
    void controlsPage() {
        Ini c = controls();
        LinearLayout t = card();
        t.addView(header("Touch controls"));
        t.addView(choice(c, "touch", "Show touch controls", new String[]{"auto", "on", "off"}, new String[]{"Auto", "Always", "Off"}, "auto",
                "Auto hides them while a controller is in use and brings them back at the next touch."));
        t.addView(slider(c, "touch_opacity", "Opacity", 10, 100, 5, 45, "%", 0.01f, null));
        t.addView(slider(c, "touch_scale", "Size", 60, 160, 5, 100, "%", 0.01f, null));
        Button edit = button("Edit touch layout", ACCENT2);
        edit.setOnClickListener(v -> startActivity(new Intent(this, TouchLayoutEditorActivity.class)));
        t.addView(edit, fullWidth(48));
        content.addView(t);

        LinearLayout p = card();
        p.addView(header("Controller"));
        p.addView(text("Any Bluetooth or USB gamepad works; Xbox-style buttons: A jump, X Spirit Flame, B Charge Flame, Y Bash, "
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
        Button rd = button("Remove the data pack", CARD2);
        rd.setOnClickListener(v -> confirm("Remove the imported data pack? Saves are kept.", "Remove", () ->
                background("Removing…", () -> deleteTree(data), () -> show(0))));
        r.addView(rd, fullWidth(48));
        content.addView(r);
        content.addView(note("App folder: " + root.getAbsolutePath()));
    }

    @Override protected void onActivityResult(int req, int res, Intent result) {
        super.onActivityResult(req, res, result);
        if (res != RESULT_OK || result == null || result.getData() == null) return;
        Uri u = result.getData();
        if (req == REQ_DATA) background("Copying the data pack… (several GB, this takes a while)", () -> {
                    data.mkdirs();
                    copyTree(u, DocumentsContract.getTreeDocumentId(u), data);
                }, () -> { toast(dataInstalled() ? "Data pack imported" : "No OriPort data pack in that folder"); show(0); });
        else if (req == REQ_LOGS) background("Exporting the logs…", () -> exportLogs(u), () -> toast("Logs exported"));
    }

    boolean dataInstalled() { return new File(data, MARKER).isFile() || embeddedData(); }

    /** Test builds made by OriPortBuild with the scenes inside the APK carry this marker (StreamingAssets root). */
    static final String EMBEDDED_MARKER = "oriport-embedded.txt";

    boolean embeddedData() {
        try (java.io.InputStream in = getAssets().open(EMBEDDED_MARKER)) { return true; }
        catch (java.io.IOException e) { return false; }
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

    /* The game's log, this app's own logcat (Android shows an app only its own lines), the settings and what phone it is. */
    void exportLogs(Uri out) throws Exception {
        try (ZipOutputStream z = new ZipOutputStream(getContentResolver().openOutputStream(out))) {
            String info = "app " + appVersion() + "\nandroid " + android.os.Build.VERSION.RELEASE + " (api " + android.os.Build.VERSION.SDK_INT + ")\n"
                    + "phone " + android.os.Build.MANUFACTURER + " " + android.os.Build.MODEL + "\n"
                    + (android.os.Build.VERSION.SDK_INT >= 31 ? "chip " + android.os.Build.SOC_MANUFACTURER + " " + android.os.Build.SOC_MODEL + "\n" : "")
                    + "abi " + String.join(" ", android.os.Build.SUPPORTED_ABIS) + "\n"
                    + "data pack " + (dataInstalled() ? "installed" : "missing") + "\n";
            z.putNextEntry(new ZipEntry("info.txt"));
            z.write(info.getBytes(StandardCharsets.UTF_8));
            z.closeEntry();
            String[][] files = {{"Player.log", "Player.log"}, {"Player-prev.log", "Player-prev.log"},
                                {"config/graphics.ini", "graphics.ini"}, {"config/controls.ini", "controls.ini"},
                                {"data/" + MARKER, MARKER}};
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
