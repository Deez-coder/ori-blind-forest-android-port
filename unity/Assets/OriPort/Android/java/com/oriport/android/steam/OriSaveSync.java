/* Which save goes which way.
 *
 * New code for Ori BF Port (GPL-3.0-or-later); the idea — compare each file's SHA-1 with what both sides had
 * at the last sync — is the same TboiDroid Duo's SaveSync.java uses for Isaac, but without its game-specific
 * parts: nothing here knows the save format, it only moves whole files.
 *
 * The notes file (in the app's no-backup folder) remembers, per file name, the SHA-1 each side had after the
 * last sync. Then every round is decided by what changed since:
 *
 *   only one side changed      the other side gets the change (the usual case, and the quiet one)
 *   both sides changed         the choice in the Steam tab wins; the loser's bytes are kept on the phone as a
 *                              saveFile<n>_bkup<k>.sav, never thrown away
 *   first round with a file    same as "both changed": the phone's save is the player's, the cloud's is kept
 *                              beside it
 *
 * A file the player deleted on the phone is not deleted in the cloud (it comes back on the next sync); Steam
 * Cloud has no "delete" here on purpose — a lost save cannot be gotten back. */
package com.oriport.android.steam;

import java.io.File;
import java.io.FileOutputStream;
import java.nio.charset.StandardCharsets;
import java.nio.file.Files;
import java.security.MessageDigest;
import java.util.HashMap;
import java.util.Locale;
import java.util.Map;
import java.util.TreeSet;
import java.util.regex.Pattern;

final class OriSaveSync {
    /** What the launcher's own save files are called. The " (N)" ones the launcher makes when importing a
     *  save of the same name are not synced: the PC's cloud does not know those names. */
    static final Pattern SAVE = Pattern.compile("saveFile(\\d)(_bkup\\d{1,2})?\\.sav", Pattern.CASE_INSENSITIVE);
    /** The CM code's limit for one file. */
    static final int MAX = 1 << 20;

    /** What this run did. */
    static final class Outcome {
        int pulled, pushed, conflicts, noRoom, skipped;
        public String toString() {
            StringBuilder s = new StringBuilder();
            if (pulled > 0) s.append(pulled).append(pulled == 1 ? " save came from Steam" : " saves came from Steam");
            if (pushed > 0) s.append(s.length() > 0 ? ", " : "").append(pushed).append(pushed == 1 ? " save went to Steam" : " saves went to Steam");
            if (conflicts > 0) s.append(s.length() > 0 ? ", " : "").append(conflicts).append(conflicts == 1 ? " save kept both ways" : " saves kept both ways");
            if (noRoom > 0) s.append(s.length() > 0 ? ", " : "").append(noRoom).append(noRoom == 1 ? " copy had no backup slot" : " copies had no backup slot");
            if (s.length() == 0) s.append("nothing to do");
            return s.toString();
        }
    }

    /** One session's cloud. */
    interface Cloud {
        Map<String, String> list() throws Exception;          /* name -> SHA-1 */
        byte[] get(String name) throws Exception;
        void put(String name, byte[] bytes) throws Exception;
    }

    static String sha1(byte[] b) throws Exception {
        MessageDigest d = MessageDigest.getInstance("SHA-1");
        d.update(b);
        StringBuilder s = new StringBuilder();
        for (byte x : d.digest()) s.append(String.format(Locale.ROOT, "%02x", x));
        return s.toString();
    }

    /** The whole sync. dir is the saves folder; notes remembers the last round; account says whose notes these
     *  are (another account's notes are thrown away, its history is not); preferSteam is the Steam tab's choice. */
    static Outcome run(File dir, Cloud cloud, File notes, String account, boolean preferSteam) throws Exception {
        if (!dir.isDirectory() && !dir.mkdirs()) throw new Exception("no saves folder");
        Outcome out = new Outcome();

        /* What each side has. Names are compared lowercased; on disk the case is as it was written. */
        Map<String, String> local = new HashMap<>();
        File[] here = dir.listFiles();
        if (here != null) for (File f : here) {
            if (!SAVE.matcher(f.getName()).matches()) continue;
            try { local.put(f.getName().toLowerCase(Locale.ROOT), sha1(Files.readAllBytes(f.toPath()))); }
            catch (Exception e) { out.skipped++; }
        }
        Map<String, String> there = new HashMap<>();
        try {
            for (Map.Entry<String, String> e : cloud.list().entrySet())
                if (SAVE.matcher(e.getKey()).matches()) there.put(e.getKey().toLowerCase(Locale.ROOT), e.getValue());
        } catch (Exception e) { throw new Exception("the cloud's list: " + e); }

        /* What both sides had after the last sync — only if it was this account. */
        Map<String, String[]> seen = new HashMap<>();
        boolean sameAccount = false;
        if (notes.exists()) {
            java.util.List<String> l = Files.readAllLines(notes.toPath(), StandardCharsets.UTF_8);
            sameAccount = !l.isEmpty() && l.get(0).equals("account " + account);
            if (sameAccount) for (String line : l.subList(Math.min(1, l.size()), l.size())) {
                String[] p = line.split("\t");
                if (p.length == 3) seen.put(p[0], p);
            }
        }

        /* Every name either side has. */
        TreeSet<String> all = new TreeSet<>();
        all.addAll(local.keySet());
        all.addAll(there.keySet());

        Map<String, String[]> after = new HashMap<>(seen);
        for (String name : all) {
            String l = local.get(name), t = there.get(name);
            if (l == null && t == null) continue;
            if (l != null && l.equals(t)) { after.put(name, new String[]{null, l, t}); continue; }   /* already the same */
            String[] last = sameAccount ? seen.get(name) : null;

            if (l == null) {
                /* The phone does not have it (a new phone, or the file was deleted here): Steam's copy comes down. */
                byte[] b = cloud.get(name);
                if (b != null && b.length <= MAX && writeHere(dir, name, b)) { out.pulled++; after.put(name, new String[]{null, sha1(b), t}); }
                else out.noRoom++;
            } else if (t == null) {
                /* Steam does not have it: the phone's file goes up. */
                byte[] b = readHere(dir, name);
                if (b != null && b.length <= MAX && put(cloud, name, b)) { out.pushed++; after.put(name, new String[]{null, l, l}); }
                else out.noRoom++;
            } else if (last != null && l.equals(last[1]) && !t.equals(last[2])) {
                /* Only Steam's copy changed since the last sync: it comes down. */
                byte[] b = cloud.get(name);
                if (b != null && b.length <= MAX && writeHere(dir, name, b)) { out.pulled++; after.put(name, new String[]{null, sha1(b), t}); }
                else out.noRoom++;
            } else if (last != null && t.equals(last[2]) && !l.equals(last[1])) {
                /* Only the phone's changed: it goes up. */
                byte[] b = readHere(dir, name);
                if (b != null && b.length <= MAX && put(cloud, name, b)) { out.pushed++; after.put(name, new String[]{null, l, l}); }
                else out.noRoom++;
            } else {
                /* Both sides changed since the last sync — or this is the first round with this name.
                 * The choice in the Steam tab wins, and the loser's bytes are kept on the phone beside it. */
                out.conflicts++;
                byte[] mine = readHere(dir, name);
                byte[] theirs = cloud.get(name);
                if (preferSteam) {
                    if (mine != null && backup(dir, name, mine) && theirs != null && writeHere(dir, name, theirs)) {
                        after.put(name, new String[]{null, t, t});
                    } else { out.noRoom++; after.put(name, new String[]{null, l, t}); }
                } else {
                    if (mine != null && theirs != null && backup(dir, name, theirs) && put(cloud, name, mine)) {
                        after.put(name, new String[]{null, l, l});
                    } else { out.noRoom++; after.put(name, new String[]{null, l, t}); }
                }
            }
        }

        /* The notes, for the next round: whose, and what each side had after this one. */
        StringBuilder s = new StringBuilder("account ").append(account).append('\n');
        for (String k : new TreeSet<>(after.keySet())) {
            String[] v = after.get(k);
            s.append(k).append('\t').append(v[1]).append('\t').append(v[2]).append('\n');
        }
        File tmp = new File(notes.getPath() + ".new");
        try (FileOutputStream o = new FileOutputStream(tmp)) { o.write(s.toString().getBytes(StandardCharsets.UTF_8)); o.getFD().sync(); }
        if (!tmp.renameTo(notes)) tmp.delete();
        return out;
    }

    /** The name as it is on disk (the cloud's names are lowercase; the phone's may not be). */
    private static String canonical(File dir, String lower) {
        File[] here = dir.listFiles();
        if (here != null) for (File f : here) if (f.getName().equalsIgnoreCase(lower)) return f.getName();
        return lower;
    }

    private static byte[] readHere(File dir, String name) {
        try { return Files.readAllBytes(new File(dir, canonical(dir, name)).toPath()); }
        catch (Exception e) { return null; }
    }

    /** Writes a file into the saves folder, whole: a half-written save is worse than none. */
    private static boolean writeHere(File dir, String name, byte[] b) {
        File f = new File(dir, canonical(dir, name));
        File t = new File(dir, name + ".new");
        try (FileOutputStream o = new FileOutputStream(t)) { o.write(b); o.getFD().sync(); }
        catch (Exception e) { t.delete(); return false; }
        boolean ok = t.renameTo(f);
        if (!ok) t.delete();
        return ok;
    }

    /** Keeps bytes the phone has no other room for under the same save's name: saveFile<n>_bkup<k>.sav,
     *  the first free k up to 9. Bytes that cannot be kept are not taken from Steam or sent to it. */
    private static boolean backup(File dir, String name, byte[] b) {
        if (b == null || b.length == 0) return false;
        java.util.regex.Matcher m = SAVE.matcher(name);
        if (!m.matches()) return false;
        String base = "saveFile" + m.group(1);
        for (int k = 1; k <= 9; k++) {
            String cand = base + "_bkup" + k + ".sav";
            if (!new File(dir, cand).exists()) return writeHere(dir, cand, b);
        }
        return false;
    }

    private static boolean put(Cloud cloud, String name, byte[] b) {
        try { cloud.put(name, b); return true; }
        catch (Exception e) { return false; }
    }
}