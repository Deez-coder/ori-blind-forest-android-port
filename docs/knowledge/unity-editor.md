# Unity editor and builds

## Compiling the game code on Unity 2022.3.62f3 (confirmed 2026-12-07)

Code-only project (`<private workspace>\work\codeonly`): AssetRipper's `Scripts/Assembly-CSharp` (2,047 files) +
`Plugins/Assembly-CSharp-firstpass` + the managed plugins J2i.Net.XInputWrapper, LibTessDotNet,
LostPolygon.SpriteSharp.Clipper, SteamworksManaged + `OriPort/Compat` (junction to this repo). AssetRipper's own
`System.*`/`Mono.Posix` DLLs are left out (the editor supplies them).

**Result: `Assembly-CSharp.dll` and `Assembly-CSharp-firstpass.dll` compile with 0 errors** after:
- Compat stand-ins: legacy particles (5 types), GUIText (+ fontStyle/alignment/lineSpacing/richText), GUITexture,
  GUILayer (no-op), MovieTexture (compile-only).
- 10 builder `patch-scripts` rules: `[SerializePrivateVariables]` → `[SerializeField]` (InstantiateAnimator);
  `using UnityEngine.Profiling;` in 5 files; `Application.CaptureScreenshot` → `ScreenCapture.CaptureScreenshot`
  in 3 files; `Application.isWebPlayer` → `false`.
- Error counts by pass: 3 → 25 → 0 (C# stops at type-resolution errors, so the second pass showed more).
- 189 CS0618 (obsolete API) warnings remain: deprecated but still present in 2022 (e.g. `Application.LoadLevel*`).

Compiles ≠ runs: AVPro (`DllImport("AVProWindowsMedia")`), user32/Kernel32 imports, XInput and Steamworks still
compile but will fail at runtime outside Windows. Each needs a runtime replacement (next work).

Global-namespace stand-ins win over Unity 2022's own `[Obsolete(error)]` stubs (`UnityEngine.ParticleEmitter`,
`GUIText`, `MovieTexture` still exist as stubs) because the game code is in the global namespace, so C# finds
the global type before the `using UnityEngine;` one.

## Export defects found in play mode (2026-12-08)

- **All 3,816 exported shaders are placeholders** (3,761 `Hidden/UberShader/*`, 20 image effects, 34 particle/FX
  and Unity built-in names like `Particles/Additive`, plus `Hidden/Uber Sein Post Processing`). The placeholder
  body is a lit Lambert surface shader; Ori's scenes have no lights and every frame passes through the post shader,
  so the picture is black. Builder `replace-shaders` writes stand-ins (confirmed count by its dry run).
- Uber shader inputs (from `AtlasSpriteTextureBinder`, `UberShaderTextureBase`): `_MainTex_US_ATLAS` = sprite rect
  in the atlas (x, y, w, h, normalised); `_MainTex_US_ATLAS_ST` = trimmed area within the sprite quad (x0, y0, w, h);
  `_MainTex_US_ST` = (scroll x, scroll y, rotation rad, rotation speed rad/s); `_UberShaderBlendModeDst` /
  `_UberShaderColorMask` = blend destination factor and colour mask.
- Post-processing (`UberPostProcess.DoPost`): pass 1 = bloom bright pass at 1/4 size, pass 0 = composite into
  PostTarget (`_ColorBuffer` = blurred bloom), sub-cameras and the UI camera render onto PostTarget, pass 3 = to the
  screen. `_ContrastBright`/`_ContrastBrightUI` = (contrast, brightness) applied as `c * x + y`. The original shader
  declared `_Intensity` as a Vector and `_ContrastBrightUI` as a texture while the code sets a float and a vector:
  2022.3 logs "already exists in the property sheet with a different type".
- **Duplicate file IDs** in 4 UI prefabs (`optionsScreen`, `inventoryScreen`, `skillTreeUI`, `areaMapUI`; 29 IDs):
  two different objects share one local ID, Unity refuses to load the file, and `MenuScreenManager.OptionsPrefab`
  shows as a MissingReferenceException. Builder `fix-duplicate-ids` (dry run: 29 renumbered, 0 guessed).

## Pitfalls

### Unity batch import goes idle without exiting (2026-12-07)

After the full first import (about 2 h), Unity 2022.3.62f3 in `-batchmode -quit` stopped logging at "Loading style
catalogs" and sat at about 0.1 core for over 20 minutes without "Exiting batchmode". Killing it lost nothing:
the import results are cached in `Library/`, so the next open only re-checks them. If the log hasn't moved for
about 20 minutes and the CPU is idle, stop the process and reopen. Also, `du -sh Library` on a 10 GB Library
with hundreds of thousands of files takes minutes on Windows; don't use it in a watchdog loop (use free disk space).

### "No valid Unity Editor license found" after a night idle (2026-12-08)

The windowed editor (not batch mode) refused to start: "Token not found in cache" / "No ULF license found", even
though Unity Hub showed an active Personal licence. Having the user open Unity Hub refreshed the token and the next
start worked ("Successfully updated license"). The log line "Access token is unavailable; failed to update" right
before a successful update is harmless.

### "No valid Unity Editor license found" in a command-line build

Unity Hub was closed: it provides the licence. Start the Hub (signed in) and build again (2026-12-10).

### AssetRipper writes bool lists as hex strings (2026-12-08)

`List<bool> LoopsToPlay` came out as `LoopsToPlay: 0001` (the byte-array form); Unity 2022 loads it short and the
music player indexed past the end. `fix-bool-lists` rewrites such fields as YAML lists.

### Android texture format set after the platform switch: every texture imported twice (2026-12-08)

The first Android build switched with `-buildTarget Android` (Unity's default texture format), then the build
script selected ASTC, so all ~10,300 textures were converted again (about an hour lost). Pass
`-setDefaultPlatformTextureFormat astc` with `-buildTarget Android`; the script now only changes the format when it
differs, with a warning.
