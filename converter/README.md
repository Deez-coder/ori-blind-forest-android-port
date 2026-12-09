# OriPort on-device converter (D15)

The converter turns the player's own Ori DE files into the Unity 2022 data the OriPort APK loads, **on the phone**,
in plain C# (no Unity Editor). See `docs/DECISIONS.md` D15 and `docs/research/no-pc-build.md`.

## Spike (2026-12-08): passed

`Spike/` (console app, .NET 8, AssetsTools.NET 3.0.6, class database `classdata.tpk` from the UABEA release):

| Test | Result |
|---|---|
| Texture2D from `sharedassets2.assets` (5.3.2f1, DXT1 2048x2048, pixels in `.resS`) decoded and written into a 2022.3.62f3 template bundle as RGBA32 | Unity 2022 loads it; PNG dump pixel-correct |
| Mesh `UberShaderCustomMeshCage` (168 vertices, pos + color + uv0): 5.3 vertex layout (8 channels) re-packed into the 2022 layout (14 channels, one stream) | Unity 2022 loads it: 168 vertices, 166 triangles, first vertex/uv/color match the source |

Method: OriPort builds **template bundles** with Unity 2022 (our own placeholder objects); the converter replaces
their contents with converted objects and writes the bundle back. Bundles keep type trees, so the 2022 layout is
known from the template itself.

```
dotnet Spike/bin/Release/net8.0/OriPort.Converter.Spike.dll texture <classdata.tpk> <file.assets> <texture> <template> <out>
dotnet Spike/bin/Release/net8.0/OriPort.Converter.Spike.dll mesh    <classdata.tpk> <file.assets> <mesh>    <template> <out>
dotnet Spike/bin/Release/net8.0/OriPort.Converter.Spike.dll prefab  <classdata.tpk> <5.3 file> <GameObject> <template> <out>
dotnet Spike/bin/Release/net8.0/OriPort.Converter.Spike.dll find    <classdata.tpk> <5.3 file>
dotnet Spike/bin/Release/net8.0/OriPort.Converter.Spike.dll dump    <classdata.tpk> <file.assets|bundle> <ClassName> [name]
```

`TemplateProject/Assets/Editor/` holds the Unity 2022 side: `BuildTemplate.Run` builds the template bundle (v2: a
prefab with GameObject, Transform, MeshFilter, MeshRenderer, Material on `Unlit/Transparent`, Texture2D, Mesh, one
child); `LoadTest.Run -bundle <file>` loads a converted bundle, prints the tree, saves renderer textures and renders
the prefab to a PNG. Copy them into an empty 2022.3.62f3 project to use them.

## Step 2 (2026-12-09): many objects with references: passed

`prefab` copies a GameObject tree from a 5.3 level into one 2022 bundle (`Prefab.cs`, class `BundleWriter`): every
object is a copy of the template's object of that class (so the layout is Unity 2022's), gets a new path ID, and
every PPtr is rewritten (GameObject -> components, Transform -> father/children, MeshFilter -> Mesh, MeshRenderer ->
Materials, Material -> Texture via `_MainTex`). Shared meshes/materials/textures are converted once. The template's
placeholders are removed (its shader is kept: the materials use it) and `m_PreloadTable` / `m_Container` are rebuilt
so the tree loads by name.

| Test | Result |
|---|---|
| `backgroundMid` from `level3` (sunkenGladesRunaway): 56 GameObjects, 49 renderers -> 56 GameObject, 56 Transform, 34 MeshFilter, 49 MeshRenderer, 49 Material, 24 Mesh, 23 Texture2D | Unity 2022 loads the prefab; the instance has all 56 objects in the right hierarchy and positions, every renderer has its mesh (vertex counts match), material and 2048x2048 texture (atlas pixel-correct); renders |

Known gaps seen in the test: 15 objects use compressed meshes (skipped, not supported yet); the render is not the
game's look because materials use the template's `Unlit/Transparent` (the game's UberShader comes with step 4);
textures are uncompressed RGBA32 (bundle 386 MB; ASTC is step 5).

## Step 3a (2026-12-09): HybridCLR runs bundle MonoBehaviours from a DLL loaded at runtime: passed

`HybridClrSpike/` (copy into an empty 2022.3.62f3 project; adds `com.code-philosophy.hybridclr` v9.1.0 from
`https://github.com/focus-creative-games/hybridclr_unity.git#v9.1.0`, MIT). `HclrBuild.Install` installs HybridCLR's
il2cpp runtime; `HclrBuild.Build` makes the scene, a prefab using `HotSpinner` from the hot-update assembly `Hot`
(Speed = 42, Label = "from-bundle"), its Android bundle, `Hot.dll` (CompileDllCommand), and an IL2CPP arm64 APK
(96 MB build, 9 MB APK). `Boot` (AOT) reads `Hot.dll.bytes`, `Assembly.Load`s it, then loads the bundle and
instantiates the prefab.

On the Galaxy S24 Ultra (Android 16): `Hot` loaded; `HotSpinner.Awake: Speed=42 Label=from-bundle`; `Update` ran
(30 frames) and a generic method of an interpreted type worked. So a MonoBehaviour that the app was never built with,
attached to an object in a bundle, gets its serialized fields and runs. Quirk: `GetComponent("HotSpinner")` (by name
string) returned null for the interpreted type; lookups by `Type` are the way.

v9 API notes: namespaces are `HybridCLR`, `HybridCLR.Commands`, `HybridCLR.Installer`, `HybridCLR.Settings` (older
docs say `HybridCLR.Editor.*`); the package's editor assembly is not auto-referenced, so build scripts need an
asmdef referencing `HybridCLR.Editor`.

## Step 3b (2026-12-09): what the game DLL needs from Unity 2022 (`ilcheck`)

`ilcheck <game Managed> <2022 UnityEngine dir> <unityaot-linux> <ugui Runtime>` resolves every type and member the
5.3 `Assembly-CSharp.dll` references against Unity 2022 (following type forwarders; game-side DLLs resolve from the
game folder). Ori DE: 2,050 types, 274,693 instructions; **4 missing types (116 uses), 55 missing members (142
uses)**, all known: legacy particles `ParticleEmitter`/`Particle`/`ParticleRenderer` (-> OriPort Compat stand-ins),
`GUIText`/`GUITexture`/`MovieTexture` members (-> Compat stand-ins), `Profiler` (-> `UnityEngine.Profiling.Profiler`),
`Texture2D.EncodeToPNG` (-> `ImageConversion.EncodeToPNG`), `Application.isWebPlayer` (-> false). `String::Get/Set`
(3-D array accessors) are a checker false positive. Behaviour fixes (the 32 patch-scripts rules) are separate IL edits.
Full list: private `notes/ilcheck-1.txt`.

## Step 3c (2026-12-09): IL patcher for the API gaps: the patched DLL resolves completely

`ilpatch <in dll> <out dll> [compat name]` (`IlPatch.cs`, Mono.Cecil 0.11.6): moves the removed types (legacy
particles, `GUIText`, `GUITexture`, `GUILayer`, `MovieTexture`) to the `OriPort.Compat` assembly, `Profiler` to
`UnityEngine.Profiling`, `Texture2D.EncodeToPNG()` to `ImageConversion.EncodeToPNG(tex)`, `Application.CaptureScreenshot`
to `ScreenCapture`, `Application.isWebPlayer` to `false`, and `[SerializePrivateVariables]` to `[SerializeField]`.
`CompatBuild/OriPort.Compat.csproj` compiles the Compat stand-ins (`unity/Assets/OriPort/Compat`) on their own
against the 2022 engine DLLs, so `ilcheck` can resolve against them.

`ilcheck` now also reports attribute types, members marked `[Obsolete(error: true)]` (exist only to throw) and
plain obsolete members. Result on the patched Ori DE DLL: **0 missing types, 0 missing members, 0 error-obsolete**;
12 obsolete members still work in 2022 and are left (LoadLevel* 15 uses, DestroyObject 73, FindChild 5,
SetRevertBackfacing 4, SetVertexCount 2, IssuePluginEvent 2, Profiler memory getters 12).

Found on the way: the Compat `Particle` used fields, while the game's compiled code calls properties
(`get_position`...); C# source can't tell them apart, IL can. It is now properties (as in 5.3).

### Behaviour fixes as IL edits (plan)

The builder's 32 source rules (`builder/OriPort.Builder/ScriptPatcher.cs`) sorted by what the phone needs:

| Rules | On the phone |
|---|---|
| Profiler using (5), CaptureScreenshot (3), IsWebBuildCondition, SerializePrivateVariables | done by `ilpatch` |
| FindChild (3), SetRevertBackfacing (2), Particle.lifetime (2), solverIterationCount | nothing: the old members still work in 2022 (only the editor's API updater asked) |
| EnvironmentLight ClearBind (2 SetColor on texture slots) | replace the two calls with `pop`s |
| SoundCompositionPlayer (`>=`, list length guard) | branch edit + guard around one `get_Item` |
| AchievementsLogic StoreStats null guard | guard around one call |
| MultiplatformVideoPlayer -> OriPortVideoPlayer | replace one call with an OriPort hook |
| OutputFolder (saves, AppData, build output), WindowManager.Update, XboxControllerInput.GetAxis/GetButton | prepend `if (Hook(..., out v)) return v;` |
| XboxControllerManager (Start/StopPolling, Vibrate) | wrap three calls in an OriPort hook |

The hooks (`OriPortPaths`, `OriPortVirtualPad`, `OriPortVideoPlayer`) live in the app's own code, so in the APK
OriPort's runtime must be its own assembly (e.g. `OriPort.Runtime`) that the patched game DLL references; the game
DLL keeps the name `Assembly-CSharp`, so the app's own scripts can't use that name.

## Next

1. ~~Many objects per bundle, references between objects~~ (done, step 2 above).
2. ~~A MonoBehaviour from a runtime-loaded DLL in a bundle~~ (step 3a) and ~~API gaps patched in IL~~ (3c). Next:
   the behaviour-fix IL edits (table above) with OriPort's runtime as its own assembly; then the patched game DLL
   loaded under HybridCLR in a test app, and converter-written MonoScript + MonoBehaviour objects.
3. Scenes (scene bundles) and the streaming the game does (ScenesManager).
4. Shaders: GLSL ES 3 backend for the lifter, written as Unity 2022 Shader objects.
5. Textures to ASTC on the device; compressed meshes (`m_MeshCompression`, 15 of 49 renderers in the step 2 test); AudioClips; AnimationClips.
