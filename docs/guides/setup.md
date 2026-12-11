# Developer setup (Windows)

1. .NET 8 SDK, Git, a JDK (already present on the dev PC).
2. `dotnet tool install -g ilspycmd --version 9.1.0.7988`
3. AssetRipper 2.0.0 (`AssetRipper_win_x64.zip` from GitHub releases) into `C:\Users\<you>\re\oriDE\tools\AssetRipper`.
4. Unity Hub (sign in, free Personal licence) and the Unity CLI (`https://unity.com/install.ps1`, run as a file with
   `UNITY_CLI_SKIP_SETUP=1`).
5. Unity 2022.3.62f3 + Android, from a terminal where you can **approve the UAC prompt** (the editor installer
   always asks for admin rights):

   ```powershell
   & "$env:LOCALAPPDATA\Unity\bin\unity.exe" install 2022.3.62f3 -m android --cm --accept-eula --resume
   ```

   Expected: a UAC prompt appears; approve it; the install finishes with all 11 items installed.
   If the CLI fails or prints nothing, use the fallback in `../knowledge/tools-and-setup.md` (cached installers + zips).
6. Build the builder: `dotnet build -c Release builder/OriPort.Builder`.
7. FFmpeg for the video step: `winget install Gyan.FFmpeg` (the builder finds it in the WinGet packages folder,
   or pass `--ffmpeg <path>`).

## The converter and the test app (the main line)

8. Build the converter: `dotnet build -c Release converter/Spike`. It needs UABEA's `classdata.tpk`.
9. HybridCLR v9.1.0 goes into the test app's Unity project (`converter/HybridClrSpike/`, see `converter/README.md` step 3a);
   `git` must be on PATH. Keep Unity Hub open during batch builds.
10. The build and phone scripts are private; `docs/STATUS.md` lists what each does.
