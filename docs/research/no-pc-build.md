# Research: building / playing without a PC (2026-12-08)

Question (user): can players make the Android version with only a phone, assuming they own the game files?
Today the builder needs a PC: AssetRipper and the D3D shader compiler are Windows tools, and the Unity Editor
(which turns the converted project into an APK + data) doesn't run on Android.

## How others do it

| Project | What runs on the phone | How the game files get there | Fit for Ori |
|---|---|---|---|
| **Winlator** (Box64 + Wine + DXVK) | The unchanged Windows game, x86 emulated, D3D11 -> Vulkan | Player copies the PC folder | Works without any porting; heavy on low-end phones, generic touch mapping, no OriPort features. A fallback, not this port. |
| **Cinderbox** (Stardew Valley, 2026) | A launcher that runs the official PC version's own .NET code (with a SMAPI fork) on Android | Player zips the PC folder, **or** logs in to Steam inside the app and downloads their own files (a companion tool does the same) | The model to copy: an APK with no game files, the player's own copy fetched or imported on the device. Easier for Stardew because it is XNA/.NET (code + plain assets), not Unity's serialized data. |
| **PortMaster** (Linux handhelds) | Ports patch the player's files **on the device on first launch** (xdelta patches, renaming, conversions, with a progress screen) | Player copies the files | Shows first-launch on-device patching is a proven UX. Their GameMaker conversions are much simpler than Unity's. |
| Same-Unity-version player swap (drop the PC `Data` folder into an Android build of the same Unity version) | — | — | **Dead end for Ori:** Unity 5.3 builds Android only as 32-bit ARMv7 (64-bit came in 2017.4 / 2018.2), and current phones increasingly can't run 32-bit apps at all (e.g. Pixel 7 and later, recent Arm cores). Shaders are D3D-only and textures DXT, so a swap fails anyway. |

## What an on-phone OriPort converter would need

1. **Files:** import a copied PC folder, or a Steam login + download of the player's own depot inside the launcher
   (Cinderbox-style). Never shared copies.
2. **Game code:** our APK ships the Unity 2022 engine and OriPort code only. The player's `Assembly-CSharp.dll`
   is patched on the device (our patch rules applied with Mono.Cecil instead of to decompiled source) and loaded
   with **HybridCLR** (IL2CPP + interpreter; loads assemblies at runtime with `Assembly.Load(bytes)`, works on
   Android). Constraint: the AOT side can't reference the loaded code, so OriPort's hooks must go through
   interfaces/reflection.
3. **Assets: the hard part.** Unity 5.3 serialized files must become Unity 2022 runtime files (asset bundles).
   - **AssetRipper's core is .NET and GPL-3.0** (compatible with OriPort). It already reads the 5.3 files and
     upgrades objects between versions, but it writes *editor projects*, which need the Unity Editor to import.
   - **AssetsTools.NET** (pure C#, reads and writes assets/bundles from Unity 5.x on, using the type trees from
     AssetRipper's Tpk class database) can write serialized files and bundles.
   - Missing piece: a writer that emits each converted object (Mesh, Material, Texture2D, AudioClip, GameObject
     hierarchy, MonoBehaviour data, scenes) in Unity 2022's *runtime* layout. Unity also says bundles aren't
     forward-compatible, so they must be written for exactly the engine version in the APK.
   - .NET code can run on the phone inside the Unity app (IL2CPP) or as a separate NativeAOT `linux-bionic-arm64`
     helper (experimental in .NET).
4. **Textures:** DXT -> ASTC on the device (Arm's open-source astc-encoder, NEON). Probably 30-90 min for the whole
   game on a mid-range phone (estimate, to measure).
5. **Shaders:** compiling shaders needs the Unity Editor, so this route only works once the game uses **OriPort's
   own mobile shaders** (original code, compiled by us, shipped in the APK). Planned anyway for performance.
6. **Videos / audio:** audio is Ogg already (channel fix = byte patch); videos .avi -> needs an on-device
   remux/transcode (Android MediaCodec, or ffmpeg-kit).

## Cloud route (player's own account)

A ready-made GitHub Actions workflow (GameCI images) run from the phone's browser: the job downloads the player's
own files from Steam (needs their login / Steam Guard in CI secrets: a security risk to explain), runs the normal
builder, and publishes the APK + data pack as a private artifact. Legal (their account and copy). Weak points:
Unity licence activation in CI, Steam Guard, ~11 GB per run, artifact size limits.

## Recommendation

1. **Now:** keep the PC builder as the supported route; make it one click.
2. **README note:** players with no PC can already run the PC version through Winlator (not OriPort, just a
   pointer), with honest notes on performance.
3. **After milestone 1 and the mobile shader rewrite:** a feasibility spike for the on-phone converter, the one
   test that decides it: take **one texture and one mesh** from the 5.3 files, write them with AssetsTools.NET into
   a Unity 2022.3 bundle in pure C#, and load that bundle in our Android build. If that works, plan the full
   converter (with Steam download in the launcher); if not, fall back to the cloud route.

## Sources

- PortMaster wiki, GameMaker porting and packaging: https://jantrueno.github.io/PortMaster-Wiki/contribute/porting/engines/gamemaker-studio ,
  https://jantrueno.github.io/PortMaster-Wiki/contribute/porting/packaging
- Cinderbox (Nexus Mods): https://www.nexusmods.com/stardewvalley/mods/43278
- Winlator: https://www.androidauthority.com/winlator-v11-stable-release-android-pc-emulator-3657643/ ,
  https://tech-insider.org/winlator-android-setup-windows-games-2026/
- HybridCLR: https://gitee.com/focus-creative-games/hybridclr , https://habr.com/en/articles/845384
- AssetsTools.NET: https://www.nuget.org/packages/AssetsTools.NET , Unity bundle compatibility:
  https://docs.unity3d.com/Manual/AssetBundlesIntro.html
- Unity Android 64-bit history: https://blog.unity.com/de/technology/android-support-update-64-bit-and-app-bundles-backported-to-2017-4-lts
- Data-folder swap attempts: https://forums.crackberry.com/playbook-apps-games-f243/project-port-unity-games-android-ios-using-data-dir-750950-print/
