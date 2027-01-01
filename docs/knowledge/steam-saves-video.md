# Steam, saves, platform and video

## Saves

- `SaveGameController.GetSaveFilePath(slot, backup)` → `OutputFolder.PlayerDataFolderPath` +
  `saveFile{slot}.sav` or `saveFile{slot}_bkup{backup}.sav`.
- `OutputFolder.PlayerDataFolderPath` = `%LOCALAPPDATA%\Ori and the Blind Forest DE` (built by hand from an
  AppData folder plus `AppData\Local`; the trial uses `Ori and the Blind Forest DE Trial`).
- Android: redirect to `Application.persistentDataPath`. The format is unchanged, so PC saves should load `?`
  (to test).

## Saves
- Builder rule: `OutputFolder.PlayerDataFolderPath` returns `OriPortPaths.Saves`
  (`Application.persistentDataPath/saves`).

## Platform checks

- Only two `RuntimePlatform` uses: `WindowsPlayer` and `XBOX360`. The code has almost no platform branching to
  untangle.

## Platform services (confirmed by reading the decompiled code, 2026-12-07)

## Steam
- All Steam use goes through `Steamworks.SteamInterface` (SteamworksManaged.dll wrapper). Init (`Steamworks`
  component) catches `DllNotFoundException` / `SteamInitializeFailedException` / ... and goes offline:
  `SteamInterface = null`, `EnableAchievements = EnableLeaderboards = false`, component destroyed so
  `Steamworks.Ready` (= `Instance != null`) is false.
- Achievements, leaderboards, telemetry and the debug menu check `EnableAchievements` / `EnableLeaderboards` /
  `Ready`. One call does not: the end-of-game `StoreStats()` in `AchievementsLogic` → builder rule adds a null guard.
- `Apps.IsSubscribedApp` result is never used (empty branch). `Steam.RestartAppIfNecessary` is only reached when
  Steam initialised. **The port needs no Steam stand-in**: with no native Steam library the game's own offline
  path runs. Nothing is faked or bypassed.
- **Save sync (2027-01, `steam/`):** the *launcher* (not the game) talks to Steam's own CM servers over TLS from
  Java sockets, with the CM code ported from TboiDroid Duo (app 387290, the game's own Steam id). Sign-in is the
  Steam app's QR code; the device's key is kept encrypted in the Keystore. The cloud holds the same file names the
  PC's cloud holds (`saveFile<slot>.sav`, `saveFile<slot>_bkup<n>.sav`); the sync compares SHA-1s against a notes
  file and moves whole files, keeping both versions when both sides changed. Sync runs between play sessions;
  the game process never touches Steam. Achievements and leaderboards stay off, as before.

## Video
- `IVideoPlayer` (OnPlaybackFinished, Filename setter, IsPlaying, IsPaused, Play, Pause (toggle), Stop) with
  implementations WindowsVideoPlayer (AVPro), XboxOneVideoPlayer, UWPVideoPlayer.
- `MultiplatformVideoPlayer.Perform()` takes `WindowsVideoPlayer` from its `windowsVideoPlayer` GameObject;
  builder rule swaps in `OriPortVideoPlayer.For(...)` (UnityEngine.Video, plays `<StreamingAssets>/<name>.mp4`).
- The 10 `StreamingAssets/*.avi` (about 1.5 GB) are extras-menu videos (trailers, concept art, making-of, music),
  not gameplay cutscenes. Filenames are passed without extension (Windows appends `.avi`).

## Video files (ffprobe, 2026-12-07)
All 10 `StreamingAssets/*.avi`: H.264 **High** 1280x720 30 fps + PCM s16le stereo (1411 kbps). `builder
convert-videos` copies the video stream into MP4 and encodes AAC-LC 160k with `+faststart`: 1.46 GB → 0.99 GB in
about 55 s; durations identical (e.g. Story 692.0 s), `moov` atom at the front. Output staged in
`<private workspace>\extracted\datapack\StreamingAssets` (private: game content).
