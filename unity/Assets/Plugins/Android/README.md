# unity/Assets/Plugins/Android

Where Unity picks up the Android bits the app needs.

- `AndroidManifest.xml` — copied here by the builder's setup-project from `unity/Assets/OriPort/Android/AndroidManifest.xml`
  (the one to edit is the OriPort one).
- `arm64-v8a/liboriportsteam.so` — the Steam Cloud sync library, built by `steam/build.sh`. It is **not** in the
  repository (see `.gitignore`): without it the app works and the Steam tab says the sync library is not in this
  build. Build it before packaging an APK that should have Steam sync.