# Pitfalls

- **ilspycmd latest won't install on .NET SDK 8** ("Format version is higher than supported"). Fix:
  `dotnet tool install -g ilspycmd --version 9.1.0.7988`. (2026-12-07)
- **AssetRipper 2.0.0 has no `--launch-browser` flag.** Use `AssetRipper.GUI.Free.exe --headless --port 8889`,
  then `POST /LoadFolder` and `POST /Export/UnityProject` with form field `path`. (2026-12-07)
- **The UI kit zips use backslashes as path separators.** `unzip` (Git Bash) fails on them; extract with
  PowerShell `Expand-Archive`. (2026-12-07)
- **`winget install Unity.UnityHub --silent` can "succeed" without installing anything** (no folder, no uninstall
  entry), likely a UAC prompt that got no answer. Install the Hub interactively. (2026-12-07)
