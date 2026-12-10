/* GameFolder - the player's copy of the game, in the folder they chose with Android's folder picker.
 *
 * The picker gives this app access to that folder only, without any permission, but not by file path: files are opened
 * through Android's document provider. Keeps the access after a restart.
 *
 * GPL-3.0-or-later. */
package com.oriport.android;

import android.content.Context;
import android.content.Intent;
import android.content.UriPermission;
import android.database.Cursor;
import android.net.Uri;
import android.provider.DocumentsContract;
import android.provider.DocumentsContract.Document;

import java.io.File;
import java.io.FileInputStream;
import java.io.FileOutputStream;
import java.io.IOException;
import java.nio.channels.FileChannel;
import java.util.HashMap;
import java.util.Map;

final class GameFolder {
    static final class Entry { String id; long size; boolean dir; }

    final Context c;
    final Uri tree;
    final String id;             /* the game's data folder in it */

    private GameFolder(Context c, Uri tree, String id) { this.c = c; this.tree = tree; this.id = id; }

    /* The folder chosen before, if this app may still read it; null if none. Only looks at what was remembered: quick. */
    static GameFolder saved(Context c, Ini ini) {
        String t = ini.get("tree", ""), id = ini.get("folder", "");
        if (t.isEmpty() || id.isEmpty()) return null;
        for (UriPermission p : c.getContentResolver().getPersistedUriPermissions())
            if (p.isReadPermission() && p.getUri().toString().equals(t)) return new GameFolder(c, p.getUri(), id);
        return null;
    }

    /* A folder just picked: finds the game in it (it, or up to three folders down) and remembers it; null if it isn't there. */
    static GameFolder pick(Context c, Uri tree, Ini ini) {
        c.getContentResolver().takePersistableUriPermission(tree, Intent.FLAG_GRANT_READ_URI_PERMISSION | Intent.FLAG_GRANT_WRITE_URI_PERMISSION);
        GameFolder f = new GameFolder(c, tree, DocumentsContract.getTreeDocumentId(tree)).find(3);
        if (f == null) return null;
        ini.set("tree", tree.toString());
        ini.set("folder", f.id);
        return f;
    }

    private GameFolder find(int depth) {
        Map<String, Entry> all = list(id);
        if (all.containsKey("globalgamemanagers") && all.containsKey("Managed")) return this;
        if (depth > 0) for (Entry e : all.values()) if (e.dir) { GameFolder f = new GameFolder(c, tree, e.id).find(depth - 1); if (f != null) return f; }
        return null;
    }

    /* "primary:Download/Ori/oriDE_Data" as people know it. */
    String label() { int i = id.indexOf(':'); return i < 0 ? id : (id.startsWith("primary:") ? "" : id.substring(0, i) + "/") + id.substring(i + 1); }

    boolean exists() { try (Cursor q = c.getContentResolver().query(uri(id), new String[]{Document.COLUMN_DOCUMENT_ID}, null, null, null)) { return q != null && q.moveToFirst(); } catch (RuntimeException e) { return false; } }

    Map<String, Entry> list(String folder) {
        Map<String, Entry> out = new HashMap<>();
        try (Cursor q = c.getContentResolver().query(DocumentsContract.buildChildDocumentsUriUsingTree(tree, folder),
                new String[]{Document.COLUMN_DOCUMENT_ID, Document.COLUMN_DISPLAY_NAME, Document.COLUMN_SIZE, Document.COLUMN_MIME_TYPE}, null, null, null)) {
            while (q != null && q.moveToNext()) {
                Entry e = new Entry();
                e.id = q.getString(0); e.size = q.getLong(2); e.dir = Document.MIME_TYPE_DIR.equals(q.getString(3));
                out.put(q.getString(1), e);
            }
        }
        return out;
    }

    /* Copies a file; `to` only exists once it is complete. */
    void copy(Entry e, File to) throws IOException {
        if (to.isFile() && to.length() == e.size) return;
        File part = new File(to.getPath() + ".part");
        to.getParentFile().mkdirs();
        try (android.os.ParcelFileDescriptor fd = c.getContentResolver().openFileDescriptor(uri(e.id), "r");
             FileChannel in = new FileInputStream(fd.getFileDescriptor()).getChannel(); FileChannel out = new FileOutputStream(part).getChannel()) {
            long at = 0;
            for (long n; at < e.size && (n = in.transferTo(at, e.size - at, out)) > 0; ) at += n;
            if (at != e.size) throw new IOException("only " + at + " of " + e.size + " bytes");
        }
        if (!part.renameTo(to)) throw new IOException("could not rename " + part.getName());
    }

    void delete(String docId) throws IOException { DocumentsContract.deleteDocument(c.getContentResolver(), uri(docId)); }

    private Uri uri(String docId) { return DocumentsContract.buildDocumentUriUsingTree(tree, docId); }
}
