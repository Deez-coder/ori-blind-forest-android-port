# Steam Cloud save sync

Syncs the phone's Ori saves (`saveFile*.sav` in the app's own `saves` folder) with the account's Steam Cloud,
the way *TboiDroid Duo* does for Isaac: sign in with a QR code the Steam app approves (no password is ever
typed or stored), then pull and push the save files over Steam's own CM/S3 servers — no PC in the middle.

The game's SteamApp is **387290** (*Ori and the Blind Forest: Definitive Edition*), which has Steam Cloud on.
The cloud file names are the save file names themselves (`saveFile0.sav`, `saveFile1_bkup2.sav`, …), the same
the PC version's cloud holds.

Everything happens in the **launcher process**: the game (`:game`) never talks to Steam. Sign in from the
launcher's **Steam** tab, turn on "Sync saves with Steam Cloud", and it syncs when you come back to the
launcher and with **Sync now**. Best synced between play sessions: the game writes its saves while it runs,
and a sync while it is writing skips those files for that round.

## What is in here

| File | What it is |
| --- | --- |
| `native/cm/` | The Steam CM transport (websocket, logon, cloud calls), QR encoder, SHA-1, unzip — **unchanged** from `android/steam/cm` of TboiDroid Duo, which took it from erofey88's isaac-switch-native (GPL-3.0, its LICENSE is beside it). Compiled with `-D__ANDROID__`: TLS comes from Java's `SSLSocket`. |
| `native/android_steam_tls.h`, `android_steam_jni.c` | The four TLS calls the CM code needs, bridged to `SteamTls.java` (system trust store). |
| `native/steam_cloud.c/.h` | One cloud session at a time: list, get, put, remove. |
| `native/ori_steam_jni.c` | The JNI glue for `SteamAccount.java` (sign-in) and `SteamCloud.java` (sync), plus `JNI_OnLoad`. **New code** for this port. |
| `native/ori_shim.c` | `ori_log`, `sec_wipe`, `sec_random`. **New code.** |
| `build.sh` | Builds `liboriportsteam.so` (arm64) with the NDK into `unity/Assets/Plugins/Android/arm64-v8a/`, where Unity packages it into the APK. |

The Java side lives in `unity/Assets/OriPort/Android/java/com/oriport/android/steam/`:
`SteamAccount` (the device's key, kept encrypted in the Keystore), `SteamCloud` (the session and the turn),
`OriSaveSync` (which file goes which way), `SteamSignInActivity` (the QR screen), `SteamTls` (the TLS sockets).

## Building

    ./steam/build.sh /path/to/android-ndk        # or with ANDROID_NDK_HOME set

Then build the app as usual (the builder copies the manifest; Unity packages the `.so` from `Plugins/Android`).
Without the `.so` the app still works: the Steam tab says the sync library is not in this build, and nothing
else changes. The API level is 26 (Android 8.0), like the app itself.

## Licence and attribution

Parts of this code are GPL-3.0-**only**, from:

- **TboiDroid Duo** by espi0207, <https://github.com/espi0207/tboidroid-duo> (the cloud session, the JNI glue
  shape, the QR sign-in flow, the Keystore-encrypted session) — modified here: class names, log lines, no
  achievements, no Isaac save logic. Marked as modified in each file's header.
- **erofey88's isaac-switch-native** (`native_steamcm` & friends), via TboiDroid Duo's copy — unmodified here.

Ori BF Port is GPL-3.0-or-later, so combining is fine; the attribution above must stay (README and this file),
and this app is not called "TboiDroid Duo" anywhere.