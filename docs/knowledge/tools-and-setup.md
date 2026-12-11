# Tools and setup

Setting up from scratch: [../guides/setup.md](../guides/setup.md).

## Pitfalls

- **ilspycmd latest won't install on .NET SDK 8** ("Format version is higher than supported"). Fix:
  `dotnet tool install -g ilspycmd --version 9.1.0.7988`. (2026-12-07)
- **AssetRipper 2.0.0 has no `--launch-browser` flag.** Use `AssetRipper.GUI.Free.exe --headless --port 8889`,
  then `POST /LoadFolder` and `POST /Export/UnityProject` with form field `path`. (2026-12-07)
- **The UI kit zips use backslashes as path separators.** `unzip` (Git Bash) fails on them; extract with
  PowerShell `Expand-Archive`. (2026-12-07)
- **`winget install Unity.UnityHub --silent` can "succeed" without installing anything** (no folder, no uninstall
  entry), likely a UAC prompt that got no answer. Install the Hub interactively. (2026-12-07)
- **Unity Hub 4 from the Microsoft Store lives in `C:\Program Files\WindowsApps\UnityTechnologies.UnityHub_*`** and
  has no CLI (`editors` → "not supported by the native Unity Hub"). Use the standalone Unity CLI. (2026-12-07)
- **The Unity CLI installer installs "skills" into every AI agent client** unless `UNITY_CLI_SKIP_SETUP=1` is set.
  Set it. (2026-12-07)
- **`unity editors -r` lists only current streams (Unity 6+);** 2022.3 still installs by exact version
  (`2022.3.62f3`). (2026-12-07)
- **The Unity editor installer always asks for admin rights**, even with the CLI's `--no-elevate` and `-d <user
  folder>`. A UAC prompt with nobody to answer times out (`ELEVATION_CANCELLED`). Run the install while someone can
  approve it; the downloads are cached for `--resume`. (2026-12-07)
- **Unity CLI 1.3.0 went silent** (no output, exit 0, nothing installed) after an install that failed on UAC; even
  `--dry-run` printed nothing. What worked: run the cached installers in `%APPDATA%/UnityHub/downloads/portable-*`
  directly and elevated (`UnitySetup64-<ver>.exe /S /D=<editor root>`, then
  `UnitySetup-Android-Support-for-Editor-<ver>.exe /S /D=<editor root>`), then unpack the SDK/NDK/JDK zips into
  `Editor/Data/PlaybackEngines/AndroidPlayer/`: `OpenJDK/`, `NDK/`, and
  `SDK/{build-tools/34.0.0, platforms/android-3x, platform-tools, tools, cmdline-tools/6.0}`. (2026-12-07)
- **Never write a knowledge-base folder README with `cat >` without checking it exists first.** On 2026-12-07 the
  KB's existing `android/README.md` was overwritten this way (the KB is not under git, no backup). It was rebuilt
  from the guides' headings. Check with `ls` first, and append or edit instead of replacing.
