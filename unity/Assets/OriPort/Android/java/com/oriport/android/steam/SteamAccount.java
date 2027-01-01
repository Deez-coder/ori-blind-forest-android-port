/* The player's own Steam account, so the saves can reach its Steam Cloud (SteamCloud.java). The password is
 * never typed here nor seen: Steam shows a QR code (SteamSignInActivity), the player's Steam app approves it,
 * and what comes back is a key for this device alone, which the player can take away from Steam whenever they
 * like.
 *
 * That key is as good as being signed in. It is kept encrypted with another one that lives in the device's
 * Keystore and cannot be taken out of it, in a folder that goes in no backup; it is never written to the log,
 * and it is sent to nobody but Steam.
 *
 * Based on TboiDroid Duo's SteamAccount.java (Copyright (C) 2026 espi0207,
 * <https://github.com/espi0207/tboidroid-duo>, GPL-3.0-only). Modified for Ori BF Port: the app id is Ori's
 * (387290), the settings live in config/steam.ini, and the achievements half (start/hurry/state, the waiting
 * list, the game-process hooks) is not here — this syncs saves only.
 *
 * The native calls (liboriportsteam.so, built by steam/build.sh) block: never from the screen's thread. */
package com.oriport.android.steam;

import android.content.Context;
import android.os.Build;
import android.security.keystore.KeyGenParameterSpec;
import android.security.keystore.KeyProperties;
import android.util.Log;

import com.oriport.android.Ini;

import java.io.File;
import java.io.FileOutputStream;
import java.io.IOException;
import java.nio.charset.StandardCharsets;
import java.nio.file.Files;
import java.security.GeneralSecurityException;
import java.security.KeyStore;
import java.util.Arrays;

import javax.crypto.Cipher;
import javax.crypto.KeyGenerator;
import javax.crypto.SecretKey;
import javax.crypto.spec.GCMParameterSpec;

public final class SteamAccount {
    static final int APP = 387290;                 /* Ori and the Blind Forest: Definitive Edition */
    public static final int KEPT = 0, NOT_KEPT = 1, WITHOUT_GAME = 2, WITHOUT_GAME_UNTOLD = 3;
    private static final String TAG = "OriPortSteam", ALIAS = "oriport-steam-session", CIPHER = "AES/GCM/NoPadding";
    private static final boolean LIB;

    static {
        boolean ok;
        try { System.loadLibrary("oriportsteam"); ok = true; }
        catch (UnsatisfiedLinkError e) { ok = false; }
        LIB = ok;
    }

    /** Whether this build has the sync library in it. Without it, nothing here does anything. */
    public static boolean available() { return LIB; }

    static native String begin(String device);
    static native String[] poll();
    static native void forget();
    static native byte[] squares(String url);
    private static native int revoke(String account, String token);
    private static native int owns(int app, String account, String token);

    private SteamAccount() { }

    private static Ini prefs(Context c) { return new Ini(new File(c.getExternalFilesDir(null), "config/steam.ini")); }
    private static File file(Context c) { return new File(c.getNoBackupFilesDir(), "steam-session"); }
    /** As it will show in the account's list of devices. */
    public static String device() { return "Ori BF Port (" + Build.MODEL.replaceAll("[^ -~]", "").trim() + ")"; }

    private static SecretKey key(boolean make) throws GeneralSecurityException, IOException {
        KeyStore s = KeyStore.getInstance("AndroidKeyStore");
        s.load(null);
        SecretKey k = (SecretKey) s.getKey(ALIAS, null);
        if (k != null || !make) return k;
        KeyGenerator g = KeyGenerator.getInstance(KeyProperties.KEY_ALGORITHM_AES, "AndroidKeyStore");
        g.init(new KeyGenParameterSpec.Builder(ALIAS, KeyProperties.PURPOSE_ENCRYPT | KeyProperties.PURPOSE_DECRYPT)
                .setBlockModes(KeyProperties.BLOCK_MODE_GCM).setEncryptionPaddings(KeyProperties.ENCRYPTION_PADDING_NONE).setKeySize(256).build());
        return g.generateKey();
    }

    /** The account's number and its key, or null. One that cannot be read any more (another device, a wiped Keystore) is dropped. */
    public static String[] session(Context c) {
        if (!LIB) return null;
        File f = file(c);
        if (!f.exists()) return null;
        byte[] clear = null;
        try {
            byte[] b = Files.readAllBytes(f.toPath());
            SecretKey k = key(false);
            if (k == null || b.length < 13 || b.length > 8192) throw new GeneralSecurityException("no key");
            Cipher x = Cipher.getInstance(CIPHER);
            x.init(Cipher.DECRYPT_MODE, k, new GCMParameterSpec(128, b, 0, 12));
            x.updateAAD(c.getPackageName().getBytes(StandardCharsets.UTF_8));
            clear = x.doFinal(b, 12, b.length - 12);
            String[] s = new String(clear, StandardCharsets.UTF_8).split("\n");
            return s.length == 2 && s[0].matches("\\d{17}") ? s : null;
        } catch (GeneralSecurityException | IOException | RuntimeException e) {
            Log.w(TAG, "steam: the session cannot be read: " + e.getClass().getSimpleName());
            if (e instanceof GeneralSecurityException) f.delete();
            return null;
        } finally { if (clear != null) Arrays.fill(clear, (byte) 0); }
    }

    static boolean keep(Context c, String account, String name, String token) {
        byte[] clear = (account + "\n" + token).getBytes(StandardCharsets.UTF_8);
        File f = file(c), t = new File(f.getPath() + ".new");
        try {
            Cipher x = Cipher.getInstance(CIPHER);
            x.init(Cipher.ENCRYPT_MODE, key(true));
            x.updateAAD(c.getPackageName().getBytes(StandardCharsets.UTF_8));
            byte[] b = x.doFinal(clear), iv = x.getIV();
            if (iv.length != 12) throw new GeneralSecurityException("iv");
            try (FileOutputStream o = new FileOutputStream(t)) { o.write(iv); o.write(b); o.getFD().sync(); }
            if (!t.renameTo(f)) throw new IOException("rename");
            prefs(c).set("steam_account_name", name);
            return true;
        } catch (GeneralSecurityException | IOException | RuntimeException e) {
            Log.w(TAG, "steam: the session cannot be kept: " + e.getClass().getSimpleName());
            t.delete();
            return false;
        } finally { Arrays.fill(clear, (byte) 0); }
    }

    /** After signing in. An account without the game has no use here: Steam is told to forget this device, and nothing is kept.
     *  If Steam does not say, it is kept, and asked again before the first sync. */
    public static int welcome(Context c, String account, String name, String token) {
        if (owns(APP, account, token) != 0) return keep(c, account, name, token) ? KEPT : NOT_KEPT;
        return revoke(account, token) == 0 ? WITHOUT_GAME : WITHOUT_GAME_UNTOLD;
    }

    public static boolean in(Context c) { return LIB && file(c).exists(); }
    public static String name(Context c) { return prefs(c).get("steam_account_name", "Steam"); }

    /** Tells Steam, and forgets it here whatever Steam says. False: it is still in the account's list of devices. */
    public static boolean leave(Context c) {
        String[] s = session(c);
        boolean told = LIB && s != null && revoke(s[0], s[1]) == 0;
        file(c).delete();
        try { KeyStore k = KeyStore.getInstance("AndroidKeyStore"); k.load(null); k.deleteEntry(ALIAS); }
        catch (GeneralSecurityException | IOException e) { Log.w(TAG, "steam: " + e.getClass().getSimpleName()); }
        prefs(c).remove("steam_account_name");
        return told;
    }
}