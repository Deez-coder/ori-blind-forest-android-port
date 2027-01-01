/* The sign-in screen: a QR code the player's Steam app approves, nothing typed, nothing kept but the device's
 * own key (SteamAccount.welcome). Based on TboiDroid Duo's SteamSignInActivity (Copyright (C) 2026 espi0207,
 * <https://github.com/espi0207/tboidroid-duo>, GPL-3.0-only): same flow — begin, show the code, poll, keep on
 * "in" — without the achievements half and with this port's own colours and library guard.
 *
 * The native calls block: the screen's thread never calls them; one worker does, and the screen only hears
 * what happened through runOnUiThread. */
package com.oriport.android.steam;

import android.app.Activity;
import android.graphics.Canvas;
import android.graphics.Color;
import android.graphics.Paint;
import android.os.Bundle;
import android.view.View;
import android.widget.Button;
import android.widget.LinearLayout;
import android.widget.TextView;

public class SteamSignInActivity extends Activity {
    private static final int BG = 0xFF101318, TEXT = 0xFFE8E6E1, DIM = 0xFF9AA0A6, OK = 0xFF7FB77E, WARN = 0xFFD9A05B;

    private TextView status;
    private QrView qr;
    private volatile boolean running = true;

    @Override protected void onCreate(Bundle b) {
        super.onCreate(b);
        setContentView(layout());
        if (!SteamAccount.available()) {
            status.setText("This build has no Steam sync library in it.");
            status.setTextColor(WARN);
            return;
        }
        new Thread(this::signIn).start();
    }

    private LinearLayout layout() {
        LinearLayout v = new LinearLayout(this);
        v.setOrientation(LinearLayout.VERTICAL);
        v.setBackgroundColor(BG);
        int pad = (int) (24 * getResources().getDisplayMetrics().density);
        LinearLayout inner = new LinearLayout(this);
        inner.setOrientation(LinearLayout.VERTICAL);
        inner.setPadding(pad, pad, pad, pad);

        TextView title = new TextView(this);
        title.setText("Sign in to Steam");
        title.setTextColor(TEXT);
        title.setTextSize(20);
        title.setPadding(0, 0, 0, pad / 2);
        inner.addView(title);

        TextView note = new TextView(this);
        note.setText("Open Steam on your phone, tap the code with the camera, and approve it. Your password "
                + "never comes here: Steam gives this device its own key.");
        note.setTextColor(DIM);
        note.setTextSize(13);
        note.setPadding(0, 0, 0, pad);
        inner.addView(note);

        qr = new QrView(this);
        inner.addView(qr, new LinearLayout.LayoutParams(-1, (int) (240 * getResources().getDisplayMetrics().density)));

        status = new TextView(this);
        status.setText("Waiting for the Steam app…");
        status.setTextColor(DIM);
        status.setTextSize(13);
        status.setPadding(0, pad / 2, 0, pad);
        inner.addView(status);

        Button close = new Button(this);
        close.setText("Close");
        close.setOnClickListener(x -> { forgetAndClose(); });
        inner.addView(close, new LinearLayout.LayoutParams(-1, -2));

        v.addView(inner);
        return v;
    }

    private void forgetAndClose() {
        running = false;
        try { SteamAccount.forget(); } catch (Throwable ignored) { }   /* the library may not be there */
        finish();
    }

    /** begin → show the code → poll until approved, expired or given up. */
    private void signIn() {
        String url = SteamAccount.begin(SteamAccount.device());
        if (url == null) { ui("Steam could not be reached — is there a network?", WARN); return; }
        showCode(url);
        for (int i = 0; i < 100 && running; i++) {
            sleep(1200);
            String[] p = SteamAccount.poll();
            if (p == null || p.length == 0) { ui("The sign-in stopped.", WARN); return; }
            switch (p[0]) {
                case "wait": break;
                case "code": showCode(p[1]); break;
                case "over":
                    url = SteamAccount.begin(SteamAccount.device());
                    if (url != null) showCode(url); else { ui("Steam could not be reached — is there a network?", WARN); return; }
                    break;
                case "none": ui("The sign-in stopped.", WARN); return;
                case "in": {
                    if (p.length < 4) { ui("Steam said something unexpected.", WARN); return; }
                    int how = SteamAccount.welcome(this, p[1], p[2], p[3]);
                    switch (how) {
                        case SteamAccount.KEPT:
                            ui("Signed in as " + p[2] + ". Turn on \"Sync saves with Steam Cloud\" in the Steam tab.", OK);
                            break;
                        case SteamAccount.NOT_KEPT:
                            ui("Steam's answer could not be kept on this device.", WARN);
                            break;
                        case SteamAccount.WITHOUT_GAME:
                            ui("This account has no Ori and the Blind Forest, so there is nothing to sync.", WARN);
                            break;
                        default:
                            ui("Steam did not say whether the account has the game; it was kept anyway and "
                                + "will be asked again before the first sync.", WARN);
                    }
                    return;
                }
                default: ui("Steam said something unexpected.", WARN); return;
            }
        }
        ui("The code took too long. Close and try again.", WARN);
    }

    private void showCode(String url) {
        byte[] m = SteamAccount.squares(url);
        if (m == null) { ui("The code could not be drawn.", WARN); return; }
        runOnUiThread(() -> {
            qr.update(m);
            status.setText("Waiting for the Steam app…");
            status.setTextColor(DIM);
        });
    }

    private void ui(String s, int col) {
        runOnUiThread(() -> { status.setText(s); status.setTextColor(col); });
    }

    private static void sleep(long ms) {
        try { Thread.sleep(ms); } catch (InterruptedException e) { Thread.currentThread().interrupt(); }
    }

    /** The code's squares, row by row, 1 dark; drawn as big as the view is wide. */
    private static final class QrView extends View {
        private byte[] m;
        private int n;
        private final Paint paint = new Paint();

        QrView(Activity a) { super(a); }

        void update(byte[] m) {
            this.m = m;
            this.n = (int) Math.sqrt(m.length);
            invalidate();
        }

        @Override protected void onDraw(Canvas c) {
            super.onDraw(c);
            c.setBackgroundColor(Color.WHITE);
            if (m == null || n <= 0) return;
            float size = Math.min(getWidth(), getHeight()) - getPaddingLeft() - getPaddingRight();
            float cell = size / n;
            paint.setColor(Color.BLACK);
            for (int y = 0; y < n; y++) for (int x = 0; x < n; x++)
                if (m[y * n + x] != 0) c.drawRect(x * cell, y * cell, (x + 1) * cell, (y + 1) * cell, paint);
        }
    }

    @Override protected void onDestroy() {
        super.onDestroy();
        /* If the player left before approving, the half-open sign-in is forgotten. */
        if (running && !isFinishing()) { try { SteamAccount.forget(); } catch (Throwable ignored) { } }
    }
}