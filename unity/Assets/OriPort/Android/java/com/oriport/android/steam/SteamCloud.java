/* The save files' way to Steam Cloud: one session, one list, get and put, then close.
 *
 * Based on TboiDroid Duo's SteamCloud.java (Copyright (C) 2026 espi0207,
 * <https://github.com/espi0207/tboidroid-duo>, GPL-3.0-only). Modified for Ori BF Port: the session is held by
 * a turn lock (one sync at a time), the Isaac-specific parts (SaveSync integration, the gamestate regex, the
 * batch recovery file) are not here — the sync itself is OriSaveSync.java.
 *
 * The native calls block: never from the screen's thread. Use syncNow() from a worker. */
package com.oriport.android.steam;

import android.content.Context;
import android.util.Log;

import com.oriport.android.Ini;

import java.io.File;
import java.util.HashMap;
import java.util.Map;

public final class SteamCloud {
    /** What open() said. */
    public static final int OK = 0, NO_NET = 1, SIGN_IN_AGAIN = 2, NOT_OWNED = 3;
    private static final String TAG = "OriPortSteam";

    static native int open(int app, String account, String token, String device);
    static native String[] files();
    static native byte[] download(String name);
    static native int upload(String name, byte[] bytes);
    static native int remove(String name);
    static native void close();

    private static final Object turn = new Object();

    private SteamCloud() { }

    /** What the launcher reads to decide on its own: signed in and the switch is on. */
    public static boolean on(Context c) {
        return SteamAccount.available() && SteamAccount.in(c)
                && "on".equals(new Ini(new File(c.getExternalFilesDir(null), "config/steam.ini")).get("steam_sync", "off"));
    }

    /** What a sync says it did, and whether the session could start at all. */
    public static final class Result {
        public final int how;
        public final OriSaveSync.Outcome outcome;
        Result(int how, OriSaveSync.Outcome o) { this.how = how; this.outcome = o; }
        /** One line for the launcher: "Steam: …" */
        public String line() {
            switch (how) {
                case NO_NET: return "Steam: no network.";
                case SIGN_IN_AGAIN: return "Steam: sign in again — the device's key was refused.";
                case NOT_OWNED: return "Steam: this account has no Ori, so the saves cannot be synced.";
                default:
                    if (outcome == null) return "Steam: nothing done.";
                    return "Steam: " + outcome.toString();
            }
        }
    }

    /** One whole sync: open the account's cloud, move the saves, close. Never on the screen's thread. */
    public static Result syncNow(Context c) {
        if (!SteamAccount.available()) return new Result(SIGN_IN_AGAIN, null);
        String[] s = SteamAccount.session(c);
        if (s == null) return new Result(SIGN_IN_AGAIN, null);
        synchronized (turn) {
            int how = open(SteamAccount.APP, s[0], s[1], SteamAccount.device());
            if (how == NOT_OWNED) {
                /* The account lost the game (or Steam only found out now). Ask once more; if it has none,
                 * say so and stop. */
                int w = SteamAccount.welcome(c, s[0], SteamAccount.name(c), s[1]);
                if (w != SteamAccount.KEPT) return new Result(NOT_OWNED, null);
                how = open(SteamAccount.APP, s[0], s[1], SteamAccount.device());
            }
            if (how != OK) { close(); return new Result(how, null); }
            try {
                File dir = new File(c.getExternalFilesDir(null), "saves");
                File notes = new File(c.getNoBackupFilesDir(), "steam-sync-notes");
                OriSaveSync.Outcome o = OriSaveSync.run(dir, new CloudImpl(), notes, s[0],
                        "steam".equals(new Ini(new File(c.getExternalFilesDir(null), "config/steam.ini")).get("steam_conflict", "local")));
                return new Result(OK, o);
            } catch (Exception e) {
                Log.w(TAG, "steam: sync stopped: " + e.getClass().getSimpleName());
                return new Result(OK, null);
            } finally { close(); }
        }
    }

    /** The cloud as OriSaveSync sees it: this session's files. */
    static final class CloudImpl implements OriSaveSync.Cloud {
        public Map<String, String> list() throws Exception {
            String[] f = files();
            Map<String, String> m = new HashMap<>();
            if (f != null) for (String one : f) {
                /* "name,sha,timestamp" */
                String[] p = one.split(",", 3);
                if (p.length >= 2) m.put(p[0], p[1]);
            }
            return m;
        }
        public byte[] get(String name) throws Exception { return download(name); }
        public void put(String name, byte[] b) throws Exception {
            if (upload(name, b) != 0) throw new java.io.IOException("Steam would not take " + name);
        }
    }
}