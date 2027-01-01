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

import com.oriport.android.steam.SteamAccount;
import com.oriport.android.steam.SteamCloud;
import com.oriport.android.steam.SteamSignInActivity;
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
    static final int REQ_FOLDER = 1, REQ_LOGS = 2, REQ_EXPORT_SAVES = 3, REQ_IMPORT_SAVES = 4;

    File root, config, data;

    @Override protected void onCreate(android.os.Bundle b) {
        root = getExternalFilesDir(null);                  /* before super.onCreate: it draws the first page */
        config = new File(root, "config");
        data = InstallService.gameDir(this);
        config.mkdirs();
        super.onCreate(b);
    }

    @Override protected String title() { return "Ori BF Port"; }
    @Override protected String subtitle() { return "Android port · " + appVersion() + " · built from your own copy of the game"; }
    @Override protected String[] tabs() { return new String[]{"Game", "Graphics", "Controls", "Advanced", "Steam", "Credits"}; }
    @Override protected void buildPage(int t) {
        switch (t) {
            case 0: gamePage(); break;
            case 1: graphicsPage(); break;
            case 2: controlsPage(); break;
            case 3: advancedPage(); break;
            case 4: steamPage(); break;
            default: creditsPage(); break;
        }
    }

    /* ------------------------------------------------------------ Steam: the saves' way to the Steam Cloud */
    Ini steam() { return new Ini(new File(config, "steam.ini")); }

    void steamPage() {
        boolean lib = SteamAccount.available(), in = lib && SteamAccount.in(this);
        LinearLayout card = card();
        card.addView(header("Steam Cloud"));
        card.addView(statusLine("Account", !lib ? "this build has no sync library" : in ? "signed in as " + SteamAccount.name(this) : "not signed in",
                !lib ? DIM : in ? OK : WARN));
        if (!lib) {
            card.addView(note("The sync library (liboriportsteam.so) is not in this build. Build it with steam/build.sh "
                    + "and rebuild the app — see steam/README.md. Until then nothing here works, and nothing is lost."));
        } else if (!in) {
            card.addView(note("Sign in with the Steam app on this phone (a QR code it approves — no password comes here), "
                    + "then turn on the switch below. The saves in the Game tab's folder sync with the Steam Cloud, "
                    + "the same files the PC version puts there."));
            Button sign = button("Sign in with Steam", ACCENT);
            sign.setOnClickListener(v -> startActivity(new Intent(this, SteamSignInActivity.class)));
            card.addView(sign, fullWidth(48));
        } else {
            Button sync = button("Sync now", ACCENT);
            sync.setOnClickListener(v -> background("Syncing the saves…", () -> {
                SteamCloud.Result r = SteamCloud.syncNow(this);
                toast(r.line());
            }, () -> show(tab)));
            card.addView(sync, fullWidth(48));
            Button out = button("Sign out", CARD2);
            out.setOnClickListener(v -> confirm("Sign out? Steam is told to forget this device, and the key is thrown away.", "Sign out",
                    () -> background("Signing out…", () -> {
                        boolean told = SteamAccount.leave(this);
                        toast(told ? "Signed out, and Steam forgot this device." : "Signed out here, but Steam may still list this device.");
                    }, () -> show(tab))));
            card.addView(out, fullWidth(48));
        }
        if (lib && in) {
            card.addView(toggle(steam(), "steam_sync", "Sync saves with Steam Cloud", "on", "off", "off",
                    "When on, the saves sync when you come back to this screen. Best between play sessions: "
                    + "a sync while the game is writing skips those files for that round."));
            card.addView(choice(steam(), "steam_conflict", "If both sides changed a save",
                    new String[]{"local", "steam"}, new String[]{"Keep this phone's", "Keep Steam's"}, "local",
                    "The other version is kept on the phone as a backup save, never thrown away."));
            card.addView(space(8));
            card.addView(note("A save deleted on the phone is not deleted in the cloud — it comes back on the next sync."));
        }
        content.addView(card);
    }

    /* The quiet round when you come back to the launcher: no dialog, a toast only if Steam needs something. */
    @Override protected void onResume() {
        super.onResume();
        if (SteamCloud.on(this)) new Thread(() -> {
            SteamCloud.Result r = SteamCloud.syncNow(this);
            if (r.how != SteamCloud.OK || r.outcome == null || r.outcome.noRoom > 0) runOnUiThread(() -> toast(r.line()));
        }).start();
    }

    Ini graphics() { return new Ini(new File(config, "graphics.ini")); }
    Ini controls() { return new Ini(new File(config, "controls.ini")); }

    /* ------------------------------------------------------------ Game: set up once, then Play */
    Ini install() { return new Ini(new File(config, "install.ini")); }

    void gamePage() {
        boolean busy = InstallService.running, have = InstallService.installed(this) && !busy, old = InstallService.needsSetup(this);
        LinearLayout card = card();
        card.addView(text("Ori and the Blind Forest", 20, TEXT, true));
        card.addView(text("Definitive Edition", 13, DIM, false));
        card.addView(space(12));
        card.addView(statusLine("Game", have ? old ? "needs an update" : "ready" : busy ? "setting up" : "not set up yet", have && !old ? OK : WARN));
        if (have) {
            card.addView(space(16));
            Button play = button("▶  Play", ACCENT);
            play.setTextSize(18);
            play.setOnClickListener(v -> {
                if (InstallService.codeOutdated(this)) background("Updating the game…", () -> { closeGame(); InstallService.updateCode(this); }, this::play);
                else play();
            });
            card.addView(play, fullWidth(56));
        }
        content.addView(card);
        if (busy) progressCard(); else if (!have || old) setupCard(); else leftoversCard();
        savesCard();
        if (have && !old) setupCard();          /* last: hardly ever needed */
    }

    void play() { startActivity(new Intent(this, OriGameActivity.class).putExtra(OriGameActivity.EXTRA_DATA_ROOT, data.getAbsolutePath())); }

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
        boolean unfinished = InstallService.unfinished(this), wrong = InstallService.wrongTextures(this), old = wrong || InstallService.outdated(this), again = InstallService.installed(this) && !old;
        c.addView(header(unfinished ? "Carry on setting up" : old || again ? "Set up the game again" : "Set up the game"));
        c.addView(text(again ? "Converts the game once more, from your PC copy of it on this phone. Only needed if something is wrong with it. Your saves are kept."
                : "You need your own PC copy of Ori and the Blind Forest: Definitive Edition. Copy its folder to this phone, for example into "
                + "Download, and choose it here. Nothing is sent anywhere.", 13, DIM, false));
        if (wrong) { c.addView(space(6)); c.addView(warning("The game was set up with textures this phone's graphics chip can't read, so it runs out of memory and closes. "
                + "Set it up once more, from the same PC files, to fix that. Your saves are kept.")); }
        else if (old) { c.addView(space(6)); c.addView(warning("This version fixes how the game is converted, so it has to be set up once more, from the same PC files. "
                + "Your saves are kept. You can still play without it.")); }
        if (InstallService.error != null) { c.addView(space(6)); c.addView(warning("It stopped: " + InstallService.error)); }
        c.addView(space(10));

        GameFolder src = GameFolder.saved(this, install());
        if (again && src != null && !src.exists()) src = null;
        c.addView(statusLine("Game folder", src != null ? "found" : "not chosen", src != null ? OK : WARN));
        if (src != null) c.addView(text(src.label(), 11, DIM, false));
        c.addView(space(6));
        Button pick = button(src == null ? "Choose the game folder…" : "Choose another folder…", src == null && !again ? ACCENT2 : CARD2);
        pick.setOnClickListener(v -> confirm("Open the game's own folder (for example Download, then Ori), then tap \"Use this folder\". "
                + "Android doesn't allow choosing Download itself.", "Choose",
                () -> startActivityForResult(new Intent(Intent.ACTION_OPEN_DOCUMENT_TREE)
                        .addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION | Intent.FLAG_GRANT_WRITE_URI_PERMISSION | Intent.FLAG_GRANT_PERSISTABLE_URI_PERMISSION), REQ_FOLDER)));
        c.addView(pick, fullWidth(48));
        if (src == null) { content.addView(c); return; }

        c.addView(space(8));
        Ini ini = install();
        c.addView(toggle(ini, "delete", "Delete the game files as it goes", "on", "off", "off",
                "Saves about 5 GB of space while setting up. If it fails partway, you may have to copy the game to the phone again."));
        boolean del = "on".equals(ini.get("delete", "off"));
        long free = new android.os.StatFs(root.getPath()).getAvailableBytes(), need = (del ? 1L : 6L) << 30;
        c.addView(statusLine("Free space", String.format(java.util.Locale.getDefault(), "%.1f GB", free / 1073741824.0), free >= need ? DIM : WARN));
        if (free < need) c.addView(warning("It needs about " + (need >> 30) + " GB free" + (del ? "." : ", or 1 GB with the switch above on.")));
        c.addView(space(8));
        Button go = button(unfinished ? "Carry on" : again ? "Set up the game again" : "Set up the game", again ? CARD2 : ACCENT);
        String where = src.label();
        go.setTextSize(18);
        go.setOnClickListener(v -> {
            boolean d = "on".equals(install().get("delete", "off"));
            String files = !d ? "" : "The game files in " + where + " will be deleted from this phone as they are converted. This can't be undone. "
                    + "Keep a copy somewhere else.";
            if (again) confirm("Set up the game again from the start? You can't play until it is done. If the game is open, it is closed. Your saves are kept."
                    + (d ? "\n\n" + files : ""), d ? "Delete as it goes" : "Set up again", () -> background("Starting…", this::closeGame, () -> start(d, true)));
            else if (d) confirm(files, "Delete as it goes", () -> start(true));
            else start(false);
        });
        c.addView(go, fullWidth(56));
        content.addView(c);
    }

    /* Space the switch shows depends on it. */
    @Override protected void onToggle(Ini ini, String key, boolean on) { if (key.equals("delete") || key.equals("perf_overlay")) content.post(() -> show(tab)); }

    void start(boolean delete) { start(delete, false); }
    void start(boolean delete, boolean again) {
        if (Build.VERSION.SDK_INT >= 33 && checkSelfPermission("android.permission.POST_NOTIFICATIONS") != PackageManager.PERMISSION_GRANTED
                && !"on".equals(install().get("asked_notifications", "off"))) {
            install().set("asked_notifications", "on");
            requestPermissions(new String[]{"android.permission.POST_NOTIFICATIONS"}, 2);      /* progress; works without */
        }
        startForegroundService(new Intent(this, InstallService.class).putExtra(InstallService.DELETE, delete).putExtra(InstallService.AGAIN, again));
        content.postDelayed(() -> show(0), 300);
    }

    /* After setting up: the player's files are not needed any more. */
    void leftoversCard() {
        GameFolder src = GameFolder.saved(this, install());
        if (src == null || !src.exists()) return;
        LinearLayout c = card();
        c.addView(header("Original game files"));
        c.addView(text("The game no longer needs them. You can delete them to free space, or keep them:\n" + src.label(), 13, DIM, false));
        c.addView(space(8));
        Button b = button("Delete the original files", CARD2);
        b.setOnClickListener(v -> confirm("Delete everything in " + src.label() + " from this phone? This can't be undone.", "Delete",
                () -> background("Deleting…", () -> src.delete(src.id), () -> show(0))));
        c.addView(b, fullWidth(48));
        content.addView(c);
    }

    /* ------------------------------------------------------------ Saves (the game's saveFile<slot>.sav and saveFile<slot>_bkup<n>.sav) */
    static final java.util.regex.Pattern SAVE = java.util.regex.Pattern.compile("saveFile(\\d)(_bkup\\d{1,2})?( ?\\(\\d+\\))?\\.sav", java.util.regex.Pattern.CASE_INSENSITIVE);
    static final int MAX_SAVE = 8 << 20;

    File[] saves() {
        File[] f = new File(root, "saves").listFiles((d, n) -> SAVE.matcher(n).matches());
        if (f == null) return new File[0];
        java.util.Arrays.sort(f);
        return f;
    }
    File undoFile() { return new File(root, "saves-before-import.zip"); }

    void savesCard() {
        LinearLayout c = card();
        c.addView(header("Saves"));
        c.addView(text("Export puts all your saves in one .zip, to keep or to move to another phone. Import takes that .zip, or .sav files.", 13, DIM, false));
        c.addView(space(8));
        Button ex = button("Export saves…", CARD2);
        ex.setEnabled(saves().length > 0);
        ex.setOnClickListener(v -> startActivityForResult(new Intent(Intent.ACTION_CREATE_DOCUMENT).addCategory(Intent.CATEGORY_OPENABLE).setType("application/zip")
                .putExtra(Intent.EXTRA_TITLE, "oriport-saves-" + new java.text.SimpleDateFormat("yyyyMMdd-HHmm", java.util.Locale.ROOT).format(new java.util.Date()) + ".zip"), REQ_EXPORT_SAVES));
        c.addView(ex, fullWidth(48));
        c.addView(space(6));
        Button im = button("Import saves…", CARD2);
        im.setOnClickListener(v -> startActivityForResult(new Intent(Intent.ACTION_OPEN_DOCUMENT).addCategory(Intent.CATEGORY_OPENABLE).setType("*/*")
                .putExtra(Intent.EXTRA_ALLOW_MULTIPLE, true), REQ_IMPORT_SAVES));
        c.addView(im, fullWidth(48));
        if (undoFile().isFile()) {
            c.addView(space(6));
            Button un = button("Undo the last import", CARD2);
            un.setOnClickListener(v -> confirm("Put back all the saves from before the last import? Progress made since then is lost. If the game is open, it is closed.", "Undo", () -> {
                boolean[] ok = {false};
                background("Putting the saves back…", () -> {
                    java.util.TreeMap<String, byte[]> m = new java.util.TreeMap<>();
                    try (InputStream in = new FileInputStream(undoFile())) { saveZip(in, m); }
                    closeGame();
                    for (File f : saves()) f.delete();
                    writeSaves(m);
                    undoFile().delete();
                    ok[0] = true;
                }, () -> { if (ok[0]) toast("Saves put back"); show(tab); });
            }));
            c.addView(un, fullWidth(48));
        }
        content.addView(c);
    }

    void zipSaves(OutputStream to) throws Exception {
        try (ZipOutputStream z = new ZipOutputStream(to)) {
            for (File f : saves()) {
                z.putNextEntry(new ZipEntry(f.getName()));
                try (InputStream in = new FileInputStream(f)) { pipe(in, z); }
                z.closeEntry();
            }
        }
    }

    /* The picked files, read and checked before anything is changed. */
    void readSaves(Intent result) {
        java.util.ArrayList<Uri> uris = new java.util.ArrayList<>();
        if (result.getClipData() != null) for (int i = 0; i < result.getClipData().getItemCount(); i++) uris.add(result.getClipData().getItemAt(i).getUri());
        else if (result.getData() != null) uris.add(result.getData());
        java.util.TreeMap<String, byte[]> found = new java.util.TreeMap<>();
        boolean[] ok = {false};
        background("Reading the saves…", () -> {
            for (Uri u : uris) {
                byte[] head = new byte[2];
                try (InputStream in = getContentResolver().openInputStream(u)) { if (in.read(head) < 2) continue; }
                try (InputStream in = getContentResolver().openInputStream(u)) {
                    if (head[0] == 'P' && head[1] == 'K') saveZip(in, found);
                    else addSave(nameOf(u), in, found);
                }
            }
            ok[0] = true;
        }, () -> {
            if (!ok[0]) return;
            java.util.TreeSet<Integer> slots = slots(found);
            if (slots.isEmpty()) { toast("No Ori saves in there"); return; }
            StringBuilder s = new StringBuilder();
            for (int n : slots) s.append(s.length() == 0 ? "" : ", ").append(n + 1);
            confirm("Import save slot " + s + "? It replaces what is in " + (slots.size() == 1 ? "that slot" : "those slots") + " now. If the game is open, it is closed. "
                    + "You can undo this afterwards.", "Import", () -> {
                boolean[] done = {false};
                background("Importing the saves…", () -> { importSaves(found, slots); done[0] = true; }, () -> { if (done[0]) toast("Saves imported"); show(tab); });
            });
        });
    }
    String nameOf(Uri u) {
        try (android.database.Cursor q = getContentResolver().query(u, new String[]{android.provider.OpenableColumns.DISPLAY_NAME}, null, null, null)) {
            return q != null && q.moveToFirst() ? q.getString(0) : "";
        }
    }
    static void saveZip(InputStream in, java.util.Map<String, byte[]> into) throws Exception {
        java.util.zip.ZipInputStream z = new java.util.zip.ZipInputStream(in);
        for (ZipEntry e; (e = z.getNextEntry()) != null; ) if (!e.isDirectory()) addSave(e.getName().substring(e.getName().lastIndexOf('/') + 1), z, into);
    }
    /* Only real saves: the game's file name, and its mark at the start ("OriSave", after its length). */
    static void addSave(String name, InputStream in, java.util.Map<String, byte[]> into) throws Exception {
        java.util.regex.Matcher m = SAVE.matcher(name == null ? "" : name);
        if (!m.matches()) return;
        java.io.ByteArrayOutputStream o = new java.io.ByteArrayOutputStream();
        byte[] buf = new byte[1 << 16];
        for (int n; (n = in.read(buf)) > 0; ) { o.write(buf, 0, n); if (o.size() > MAX_SAVE) return; }
        byte[] b = o.toByteArray();
        if (b.length < 16 || !"\u0007OriSave".equals(new String(b, 0, 8, StandardCharsets.US_ASCII))) return;
        into.put("saveFile" + m.group(1) + (m.group(2) == null ? "" : m.group(2).toLowerCase(java.util.Locale.ROOT)) + ".sav", b);
    }
    /* Slots with a main save; backups alone don't count. */
    static java.util.TreeSet<Integer> slots(java.util.Map<String, byte[]> m) {
        java.util.TreeSet<Integer> s = new java.util.TreeSet<>();
        for (String n : m.keySet()) if (!n.contains("_")) s.add(n.charAt(8) - '0');
        return s;
    }
    void importSaves(java.util.Map<String, byte[]> found, java.util.Set<Integer> slots) throws Exception {
        closeGame();
        File tmp = new File(root, "saves-before-import.tmp");
        zipSaves(new FileOutputStream(tmp));
        if (!tmp.renameTo(undoFile())) throw new java.io.IOException("couldn't keep a copy of the saves");
        java.util.TreeMap<String, byte[]> use = new java.util.TreeMap<>();
        for (java.util.Map.Entry<String, byte[]> e : found.entrySet()) if (slots.contains(e.getKey().charAt(8) - '0')) use.put(e.getKey(), e.getValue());
        writeSaves(use);
        /* The slot's old backups belong to the game that was there. */
        for (File f : saves()) if (f.getName().contains("_") && slots.contains(f.getName().charAt(8) - '0') && !use.containsKey(f.getName())) f.delete();
    }
    void writeSaves(java.util.Map<String, byte[]> m) throws Exception {
        File dir = new File(root, "saves");
        dir.mkdirs();
        for (java.util.Map.Entry<String, byte[]> e : m.entrySet()) {
            File t = new File(dir, e.getKey() + ".tmp");
            try (OutputStream o = new FileOutputStream(t)) { o.write(e.getValue()); }
            if (!t.renameTo(new File(dir, e.getKey()))) throw new java.io.IOException("couldn't write " + e.getKey());
        }
    }
    /* A running game would write its own saves over the new ones. It is this app's other process. */
    void closeGame() throws Exception {
        android.app.ActivityManager am = (android.app.ActivityManager) getSystemService(ACTIVITY_SERVICE);
        java.util.List<android.app.ActivityManager.RunningAppProcessInfo> all = am.getRunningAppProcesses();
        if (all == null) return;
        for (android.app.ActivityManager.RunningAppProcessInfo p : all)
            if (p.processName.equals(getPackageName() + ":game")) { android.os.Process.killProcess(p.pid); Thread.sleep(500); }
    }

    /* ------------------------------------------------------------ Graphics */
    void graphicsPage() {
        Ini g = graphics();
        LinearLayout d = card();
        d.addView(header("Display"));
        PerfOverlay.upgrade(g);
        d.addView(toggle(g, "perf_overlay", "Performance overlay", "on", "off", "off", "Shows how well the game runs, over the game."));
        if (PerfOverlay.isOn(g)) {
            for (int i = 0; i < PerfOverlay.KEYS.length; i++)
                d.addView(toggle(g, "perf_" + PerfOverlay.KEYS[i], PerfOverlay.NAMES[i], "on", "off", PerfOverlay.isDefault(PerfOverlay.KEYS[i]) ? "on" : "off", null));
            Button edit = button("Move or resize the overlay", ACCENT2);
            edit.setOnClickListener(v -> startActivity(new Intent(this, TouchLayoutEditorActivity.class).putExtra(TouchLayoutEditorActivity.EXTRA_OVERLAY, true)));
            d.addView(space(6));
            d.addView(edit, fullWidth(48));
        }
        content.addView(d);

        LinearLayout p = card();
        p.addView(header("Performance"));
        p.addView(warning("Ori runs its world at a fixed 60 steps a second: when the phone can't keep 60 fps the game "
                + "slows down rather than skipping. Lower these until the overlay shows a steady 60."));
        p.addView(text("Presets", 15, TEXT, false));
        LinearLayout pr = new LinearLayout(this);
        pr.setPadding(0, dp(6), 0, dp(2));
        /* All aim at 60 fps; none touches the frame rate. */
        final String[] keys = {"resolution_scale", "particles", "water_reflections", "motion_blur"}, made = {"1.00", "full", "on", "on"};
        String[][] presets = { {"High", "1.00", "full", "on", "on"}, {"Balanced", "0.70", "full", "on", "off"},
                               {"Low", "0.50", "reduced", "off", "off"}, {"Lowest", "0.40", "low", "off", "off"} };
        for (int i = 0; i < presets.length; i++) {
            final String[] ps = presets[i];
            boolean on = true;
            for (int k = 0; k < keys.length; k++) on &= ps[k + 1].equalsIgnoreCase(g.get(keys[k], made[k]));
            Button b = button(ps[0], on ? ACCENT2 : CARD2);
            oneLine(b, 15);
            b.setOnClickListener(v -> { for (int k = 0; k < keys.length; k++) g.set(keys[k], ps[k + 1]); show(tab); });
            LinearLayout.LayoutParams lp = new LinearLayout.LayoutParams(0, dp(44), 1);
            lp.setMargins(i == 0 ? 0 : dp(4), 0, 0, 0);
            pr.addView(b, lp);
        }
        p.addView(pr);
        p.addView(text("High for fast phones; Low or Lowest for phones that drop below 60.", 12, DIM, false));
        p.addView(choice(g, "resolution_scale", "Resolution (% of the screen)",
                new String[]{"1.00", "0.90", "0.80", "0.70", "0.60", "0.50", "0.40"}, new String[]{"100", "90", "80", "70", "60", "50", "40"}, "1.00",
                "The biggest saving: the graphics chip draws fewer pixels. Also in the game's own options."));
        p.addView(choice(g, "particles", "Particles", new String[]{"full", "reduced", "low"}, new String[]{"Full", "Reduced", "Low"}, "full",
                "Fewer sparks, dust, rain and glow specks: less work for the processor and the graphics chip."));
        p.addView(toggle(g, "water_reflections", "Water reflections", "on", "off", "on", "The game draws part of the scene twice wherever there is water."));
        p.addView(toggle(g, "motion_blur", "Motion blur", "on", "off", "on", "Off here wins over the game's own option."));
        p.addView(toggle(g, "speed_hint", "Ask the phone for more speed", "on", "off", "on",
                "Tells Android when the game needs a faster processor (Android 12 and later, if the phone supports it). Turn it off if the phone gets too hot."));
        p.addView(choice(g, "below_60", "When the phone can't keep 60 fps", new String[]{"slow", "skip"}, new String[]{"Slow down", "Keep the speed"}, "slow",
                "Slow down is how the game was made. Keep the speed skips pictures instead, so Ori moves at normal speed but less smoothly. "
                + "It only works at 30 fps or more: below that the game still slows down."));
        p.addView(choice(g, "frame_rate", "Frame rate", new String[]{"60", "30"}, new String[]{"60 fps", "30 fps"}, "60",
                "30 is a last resort for phones that can't get near 60 with everything else lowered: full game speed, half as smooth."));
        content.addView(p);
        content.addView(note("Performance settings apply the next time the game starts; overlay changes are picked up while it runs."));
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
        t.addView(toggle(c, "show_all", "Show every button", "on", "off", "off",
                "Shows all the buttons from the start, also for abilities Ori doesn't have yet. Turn it on if a button you need is missing."));
        t.addView(toggle(c, "stick_fixed", "Fixed joystick", "on", "off", "off",
                "The joystick stays in one place, and you put your thumb on it. Off: it appears wherever your thumb lands on the left side. "
                + "Move it with Edit touch layout."));
        t.addView(toggle(c, "touch_motion", "Buttons react to touch", "on", "off", "on",
                "The stick follows the finger and pressed buttons light up. Off saves a little on slow phones; the controls work the same."));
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

    /* ------------------------------------------------------------ Credits */
    void creditsPage() {
        LinearLayout c = card();
        c.addView(header("Credits"));
        credit(c, "Port", "Deez-coder");
        credit(c, "Engineering", "Claude, an AI model by Anthropic, wrote much of the port's code with Deez-coder");
        c.addView(space(6));
        c.addView(text("A big thank you to everyone who tested the early builds, played through the bugs and sent their logs. "
                + "This port is better because of you.", 14, TEXT, false));
        content.addView(c);

        LinearLayout g = card();
        g.addView(header("The game"));
        g.addView(text("Ori and the Blind Forest: Definitive Edition is made by Moon Studios and published by Xbox Game Studios. "
                + "Ori BF Port is an unofficial fan project, not affiliated with or endorsed by them. It contains no game files: "
                + "it runs your own copy. Please buy the game.", 13, DIM, false));
        content.addView(g);

        LinearLayout o = card();
        o.addView(header("Open source"));
        o.addView(text("Ori BF Port is free software under the GNU GPL v3 or later. Source code: github.com/Deez-coder/ori-blind-forest-android-port", 13, DIM, false));
        o.addView(space(6));
        o.addView(text("Uses HybridCLR (MIT), AssetsTools.NET (MIT) and Mono.Cecil (MIT). The launcher and touch controls are based on the "
                + "UI kits of SMO Android Port (GPL-3.0-or-later). Built with Unity.", 13, DIM, false));
        content.addView(o);
    }

    void credit(LinearLayout card, String what, String who) {
        card.addView(text(what, 12, DIM, false));
        card.addView(text(who, 15, TEXT, true));
        card.addView(space(6));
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
        if (res != RESULT_OK || result == null) return;
        if (req == REQ_IMPORT_SAVES) { readSaves(result); return; }
        if (result.getData() == null) return;
        Uri u = result.getData();
        if (req == REQ_FOLDER) {
            GameFolder[] found = {null};
            background("Looking for the game…", () -> found[0] = GameFolder.pick(this, u, install()), () -> {
                if (found[0] == null) toast("The game isn't in that folder");
                show(0);
            });
        }
        else if (req == REQ_EXPORT_SAVES) {
            boolean[] ok = {false};
            background("Exporting the saves…", () -> { zipSaves(getContentResolver().openOutputStream(u)); ok[0] = true; }, () -> { if (ok[0]) toast("Saves exported"); });
        }
        else if (req == REQ_LOGS) background("Exporting the logs…", () -> exportLogs(u), () -> toast("Logs exported"));
    }

    /* The game's log, this app's own logcat (Android shows an app only its own lines), the settings and what phone it is. */
    void exportLogs(Uri out) throws Exception {
        try (ZipOutputStream z = new ZipOutputStream(getContentResolver().openOutputStream(out))) {
            String info = "app " + appVersion() + " (code " + appCode() + ")\nandroid " + Build.VERSION.RELEASE + " (api " + Build.VERSION.SDK_INT + ")\n"
                    + "phone " + Build.MANUFACTURER + " " + Build.MODEL + "\n"
                    + (Build.VERSION.SDK_INT >= 31 ? "chip " + Build.SOC_MANUFACTURER + " " + Build.SOC_MODEL + "\n" : "")
                    + "abi " + String.join(" ", Build.SUPPORTED_ABIS) + "\n"
                    + "game " + (InstallService.installed(this) ? "installed" + (InstallService.outdated(this) ? ", by an older version" : "") : InstallService.unfinished(this) ? "unfinished" : "missing") + "\n"
                    + GpuTextures.report(data);
            z.putNextEntry(new ZipEntry("info.txt"));
            z.write(info.getBytes(StandardCharsets.UTF_8));
            z.closeEntry();
            String[][] files = {{"Player.log", "Player.log"}, {"Player-prev.log", "Player-prev.log"},
                                {"Player-prev2.log", "Player-prev2.log"}, {"Player-prev3.log", "Player-prev3.log"}, {"Player-prev4.log", "Player-prev4.log"},
                                {"config/graphics.ini", "graphics.ini"}, {"config/controls.ini", "controls.ini"},
                                {"game/install.log", "install.log"}};
            for (String[] f : files) {
                File src = new File(root, f[0]);
                if (!src.isFile()) continue;
                z.putNextEntry(new ZipEntry(f[1]));
                try (InputStream in = new FileInputStream(src)) { pipe(in, z); }
                z.closeEntry();
            }
            /* Unity's crash reports, the newest three. */
            File[] crashes = root.listFiles((d, n) -> n.startsWith("tombstone"));
            if (crashes != null) {
                java.util.Arrays.sort(crashes, (a, b) -> Long.compare(b.lastModified(), a.lastModified()));
                for (int i = 0; i < Math.min(3, crashes.length); i++) {
                    ZipEntry e = new ZipEntry("crash-" + crashes[i].getName() + ".txt");
                    e.setTime(crashes[i].lastModified());
                    z.putNextEntry(e);
                    try (InputStream in = new FileInputStream(crashes[i])) { pipe(in, z); }
                    z.closeEntry();
                }
            }
            /* Why Android says this app's processes ended: crash, out of memory, closed... (Android 11 and newer). */
            if (Build.VERSION.SDK_INT >= 30) {
                StringBuilder s = new StringBuilder();
                for (android.app.ApplicationExitInfo x : ((android.app.ActivityManager) getSystemService(ACTIVITY_SERVICE)).getHistoricalProcessExitReasons(null, 0, 10))
                    s.append(new java.util.Date(x.getTimestamp())).append("  ").append(x.getProcessName()).append("  reason ").append(x.getReason())
                            .append(" status ").append(x.getStatus()).append("  memory ").append(x.getRss() >> 10).append(" MB  ").append(x.getDescription()).append("\n");
                z.putNextEntry(new ZipEntry("exits.txt"));
                z.write(s.toString().getBytes(StandardCharsets.UTF_8));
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
