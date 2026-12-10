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

## Step 3d (2026-12-09): the 32 behaviour rules as IL edits

`IlBehaviour.cs`, run by `ilpatch` after the API fixes. Each edit checks the exact IL it expects (count and shape)
and stops with "FAILED ..." and writes nothing if it differs, like the builder's ExpectedMatches.

| Source rules (`builder/OriPort.Builder/ScriptPatcher.cs`) | On the phone |
|---|---|
| Profiler using (5), CaptureScreenshot (3), IsWebBuildCondition, SerializePrivateVariables (10) | API fixes in `IlPatch.cs` (step 3c) |
| FindChild (3), SetRevertBackfacing (2), Particle.lifetime (2), solverIterationCount (8) | nothing: the old members still work in 2022 (only the editor's API updater asked) |
| EnvironmentLight.ClearBind | the 2 `SetColor` calls become `pop`s |
| SoundCompositionPlayer (2) | `bne.un` -> `blt` (`>=`); `LoopsToPlay[m_loop]` -> `OriPortPatched.ListGet` (written into the DLL) |
| AchievementsLogic StoreStats | `dup; brtrue; pop; br` null guard after `get_SteamInterface` |
| MultiplatformVideoPlayer | `GetComponent<WindowsVideoPlayer>()` -> `new OriPortVideoAdapter(OriPortVideoPlayer.For(go))` |
| OutputFolder (3), WindowManager.Update, XboxControllerInput.GetAxis/GetButton | prepended `if (hook) return ...;` / one call swapped |
| XboxControllerManager (3) | Start/StopPolling guarded by `OriPortVirtualPad.Exclusive`; rumble to `OriPortVirtualPad.Vibrate` |

10 + 8 + 14 = 32. Checked by decompiling the patched DLL (ILSpy): every edited method reads like the C# the source
rule produces, and `ilcheck` with OriPort's runtime built as its own DLL: 0 missing, 0 foreign references.

**OriPort's runtime as its own assembly.** The hooks live in `unity/Assets/OriPort/Platform`, which the patched game
DLL references as `OriPort.Runtime` (the game DLL keeps the name `Assembly-CSharp`). That code compiles on its own
except where it used game types; the one case was `OriPortVideoPlayer : IVideoPlayer`. It now exposes plain members
(`Action OnPlaybackFinished`), and `OriPortVideoAdapter` (the game's `IVideoPlayer`) forwards to it:
`unity/Assets/OriPort/GameGlue/OriPortVideoAdapter.cs` for the PC project (the builder rule wraps the player in it),
and the same class emitted into the game DLL by `IlBehaviour.cs`. `GameGlue/` is the only OriPort code allowed to
use game types. New plain hooks: `OriPortPaths.WritableDataPath`/`IsWindows`, `OriPortVirtualPad.TryGetAxis`/`TryGetButton`.

Pitfall found: `module.ImportReference(typeof(byte[]))` in a .NET 8 tool references **System.Private.CoreLib 8.0**,
which doesn't exist on the phone; use `module.TypeSystem` types. `ilcheck` missed it because Cecil's resolver also
searches the tool's own runtime; it now lists any reference that resolves outside the given dirs.

Open for the next step: the 5.3 DLL references everything in the monolithic `UnityEngine` assembly; in 2022 that is a
facade of type forwarders to the modules. Whether the IL2CPP player ships that facade for HybridCLR to follow, or the
references must be retargeted to the modules (`UnityEngine.CoreModule` ...), is checked when the DLL is loaded.

## Step 3e (2026-12-09): Ori's patched DLLs run on the phone under HybridCLR

Test app (`HybridClrSpike`, `HclrBuild.BuildGameTest`, `Boot/GameDllTest.cs`; `sync-game-test.sh` sets up the
private project): IL2CPP arm64 app whose own code is OriPort's `Platform/` code as the `OriPort.Runtime` asmdef and
`Compat/` as `OriPort.Compat`; the six game-side DLLs (Assembly-CSharp, firstpass, SteamworksManaged,
J2i.Net.XInputWrapper, LibTessDotNet, LostPolygon.SpriteSharp.Clipper), patched by `ilpatch`, are HybridCLR
hot-update assemblies loaded with `Assembly.Load` from StreamingAssets. Result on the Galaxy S24 Ultra:

- all 6 DLLs load, all 2,540 game types load;
- OriPort hooks answer from the game code (saves path, AppData, build output, virtual pad, video adapter, list guard);
- **all 2,519 static constructors run; all 1,363 game MonoBehaviours attach** (incl. `[RequireComponent]` types);
- a live game MonoBehaviour (WindowManager) runs 30 frames with no errors.

The one logged error is `LogFile`'s field initializer opening `C:/SeinLog.txt` when the test attaches it; nothing in
the game calls `LogFile.Log`. Report: private `notes/game-dll-test-phone-2.txt`.

What it took (all in `ilpatch` / the app build):
- **No type forwarders at runtime.** `ilpatch --ref <2022 dirs>` points every reference at the defining assembly
  (`UnityEngine` -> `UnityEngine.CoreModule`/`PhysicsModule`/..., `System.Core`/`System` -> `mscorlib` where moved,
  mscorlib 2.0 -> 4.0) and drops the facade reference (`IlForward.cs`). Includes `System.Type` values in attributes.
- **Compat types in attributes too**: first run, 4 debug-counter behaviours failed (`[RequireComponent(typeof(GUIText))]`
  still named `UnityEngine.GUIText`). 2022's `UnityEngine.dll` facade defines an empty *internal* `GUIText`, so it
  looked resolved; `ilcheck` and the forwarder step now treat non-public types as missing.
- **Supplementary AOT metadata**: first run, `Dictionary<UberShaderCategory, Color>.Add` failed ("AOT generic method
  not instantiated") even with IL2CPP full generic sharing (`OptimizeSize`). Fixed with
  `RuntimeApi.LoadMetadataForAOTAssembly(SuperSet)` for mscorlib, System, System.Core, UnityEngine.CoreModule, using the
  stripped AOT DLLs `GenerateAll` produces (the app's own build output, shipped in the APK).
- HybridCLR settings: the six names as `hotUpdateAssemblies`, `externalHotUpdateAssembliyDirs` = the patched DLL folder
  (method bridges and link.xml are generated from them), and an asmdef over `Assets/HybridCLR/Generate` so the project
  has no `Assembly-CSharp` of its own.

D15 note: method bridges and link.xml are generated from the game DLL at **app build time** (PC, by us), not on the
phone. They hold only call signatures and the Unity/BCL members kept from stripping, no game code, so the published
APK can carry them; a different game version would need them regenerated (or a superset).

## Step 4 (2026-12-09): the game's own components in converted bundles, running on the phone

`prefab <tpk> <5.3 file> <GameObject> <template> <out> <game Managed dir>` now also converts game MonoBehaviours
(`PrefabScripts.cs`), with template v3 (`TemplateProject`: + `OriPortTemplateBehaviour` on the prefab, giving a
MonoScript and a MonoBehaviour object).

- 5.3 player files have **no type trees**; MonoBehaviours are stored with negative type IDs (-1-scriptIndex). Their
  fields are read with the layout AssetsTools' `MonoCecilTempGenerator` builds from the game DLL (5.3 rules). Check:
  every component re-serialises to the exact source bytes (`CheckRoundTrip`).
- The data is written **as it is (5.3 layout)** with a type tree for exactly that layout
  (`TemplateFieldToTypeTree`, script-type entry + MonoScript object per class: `m_AssemblyName` "Assembly-CSharp",
  no ".dll"; `m_PropertiesHash` zero). Unity 2022 reads it by field name; fields 5.3 didn't serialise (e.g. Keyframe
  weights) get defaults.
- Every PPtr inside is remapped: tree objects (GameObjects, Transforms, renderers, other components) to their new IDs,
  data assets without a GameObject (`TextureAnimation`, `Atlas`) converted recursively, meshes/materials/textures via
  step 2, anything else null and reported.

Test object `timelineSequence` (level3, a squirrel): 2 GameObjects, 6 components (TimelineSequence,
GameObjectActivator, BaseAnimatorSerializer, SpriteAnimator, TransformAnimator, RotationAnimator) + 2 data assets,
8 MonoScripts; all round trips exact.
- **PC** (`unity/Assets/OriPort/Editor/OriPortBundleCheck.cs` in Ori's PC project, real classes): every component binds
  to its class; data matches (timeline entries point at the right animators, curves, nested settings, MoonGuids).
- **Phone** (test app, HybridCLR): all 6 components bind, 0 missing scripts; started the game's way
  (`TimelineSequence.AnimatorDriver.Restart()`), the squirrel **moved 6.07 units in 1.5 s** through the game's own
  TransformAnimator.
- Both log 2 errors from `SpriteAnimator` asking the stand-in material (template `Unlit/Transparent`) for the game
  shader's colour properties: goes with the shader step. The squirrel's mesh is compressed (not converted yet).

Not yet: the safe-read path costs load time on big scenes (writing the 2022 layout directly is the fallback);
MonoScript `m_PropertiesHash`; references to objects in other files/scenes.

## Step 5a (2026-12-09): a whole level as a Unity 2022 scene bundle, loaded by the game's own call on the phone

Ori streams levels with `Application.LoadLevelAdditiveAsync(name)` and unloads them itself (destroys the level's
`SceneRoot`), so levels become real **scene bundles**: once a bundle is loaded, the game's own call loads the scene,
no streaming code changes. `scene <tpk> <5.3 level> <scene name> <template> <template scene> <out> <Managed>`
(scene mode of `BundleWriter`): copies template v4's scene bundle (`TemplateProject`, built **on its own** so it has
no bundle dependency), renames it (`BuildPlayer-<scene>`, `.sharedAssets`, externals, container path
`Assets/Scenes/<scene>.unity`), drops the placeholder objects, keeps Unity 2022's scene settings objects, and writes
every root tree of the level (prototypes from the prefab template; type trees copied from there, never from the 5.3
class database). `classes` lists object classes across all 303 levels (private `notes/level-classes.txt`).

`sunkenGladesRunaway` (level3): 790 GameObjects, 577 renderers, 594 materials, 217 meshes, 89 textures, ~380 game
components (70 scripts) + data assets; **158 MB** (textures kept in their DXT1/DXT5 formats; RGBA was 1.2 GB).
- **PC** (`OriPortBundleCheck.RunScene`, play mode): `Application.LoadLevelAdditiveAsync` loads it in 0.3 s;
  790 GameObjects, 0 missing scripts; 5 s running: 2 NullReferenceExceptions (no game systems around).
- **Phone** (test app, HybridCLR): loads in **0.2 s**, 790 GameObjects, 328 game components, 0 missing scripts, same
  2 NullReferenceExceptions.

What it took on the phone (each a crash or failure first; the editor accepted all of them):
1. **No bundle dependencies**: built together with the prefab template, the scene template listed it in
   `PreloadData.m_Dependencies` with two preload entries into it.
2. **MonoScripts in `.sharedAssets`** (where Unity puts them), not in the scene file: else 339 "referenced script is
   missing".
3. **Sequential object IDs (1, 2, 3...) in the scene file**: with 64-bit hash-like IDs (fine in prefab bundles) every
   GameObject logged "contains a component type that is not recognized" and the player crashed (SIGSEGV).
Also fixed: AssetsTools writes the pre-5.5 `Gradient` without times and key counts (`TemplateFixes.cs`, found by the
round trip); MeshFilters without a mesh are kept (filled at runtime). The test app now builds with
`stripEngineCode = false` (needed for arbitrary game data anyway; not the cause of the crash).

Still skipped in this level (step 5b): legacy particles (-> Compat), ParticleSystem, colliders, Animation; 25
references to prefabs in other files (InstantiateAction targets) need `.sharedAssets`/shared bundles; one compressed mesh.

## Step 5b (2026-12-09): built-in components and legacy particles in converted levels

The writer is now `Writer.cs`: two outputs like Unity's scene bundles (scene objects in the scene file, meshes/
materials/textures/MonoScripts in `.sharedAssets`); every reference is written with the file ID it has from the
referencing object's file.
- **Built-ins by field name** (`Builtins.cs`): Rigidbody, Box/Sphere/Capsule/MeshCollider, Configurable/Spring/Hinge
  joints, Line/TrailRenderer, ParticleSystem (+Renderer), TextMesh, Animation, AudioSource, Camera, PhysicMaterial.
  Each is written over a template v5 prototype (Unity 2022 objects with Unity's defaults); same-named fields are copied
  recursively (arrays resized, PPtrs remapped), new fields keep 2022 defaults (the report lists them). Layout changes
  handled: 5.3 packed `ColorRGBA` -> four floats; plain floats that became `MinMaxCurve` or multi-mode values
  (`{value, mode...}`); MinMaxCurve "two constants" -> `minScalar`/`scalar`; ParticleSystem `speed` ->
  `simulationSpeed`, `moveWithTransform` bool (true = local) -> simulation space, emission `rate` + `m_Type` ->
  `rateOverTime`/`rateOverDistance`, the four burst slots -> `m_Bursts`, removed shell shape types -> base type with
  `radiusThickness` 0, `boxX/Y/Z` -> shape `m_Scale`, `randomDirection` -> `randomDirectionAmount`.
- **Legacy particles, GUIText, GUITexture -> OriPort.Compat MonoBehaviours** (`CompatParticles.cs`): same field map as
  the PC path (`LegacyParticleConverter`); the stand-ins' layout comes from `OriPort.Compat.dll` with 2022 rules
  (`scene ... [compat dir]`: a folder with OriPort.Compat.dll and the 2022 engine DLLs). `unity/Assets/OriPort/Compat`
  now has its own asmdef (`OriPort.Compat`), so the PC project binds them by the same assembly name as the phone.
- `verify <tpk> <bundle>` reads every object back through its own type tree (Unity only says "file 'MemoryStream' is
  corrupted"); `dump` reads raw 5.3 player files too; `ORIPORT_TRACE=<GameObject>` writes that object's 5.3 built-ins
  to compare with `OriPortBundleCheck.RunScene`, which now prints one sample of each built-in (ParticleSystem through
  its module API).

`sunkenGladesRunaway`: 9 MeshColliders, 6 BoxColliders, 6 ParticleSystems, 11 legacy emitter/animator/renderer sets,
4 PhysicMaterials, 1 Animation; checked values (ParticleSystem duration, lifetimes, speeds, sizes, colours, emission
rate, box shape scale; collider sizes) match the 5.3 source. PC and **phone**: loads in 0.2-0.3 s, 790 GameObjects,
361 game components (328 before + the Compat stand-ins), 0 missing scripts, the same 2 NullReferenceExceptions.

Tried and dropped:
- Copying prefabs from other files into the level: one level's 25 references pulled in 600 hierarchies (Sein, the game
  controller, menus) and 2,568 of their MonoBehaviours lost their scripts in `.sharedAssets`. Off by default
  (`ORIPORT_COPY_PREFABS=1`); the shared files become their own bundles next (step 5c). The 25 references point into
  sharedassets3 (20), resources (3), sharedassets0 and sharedassets1.
- Data assets (MonoBehaviours without a GameObject) in `.sharedAssets`: 11 lost their scripts (cause unknown); they
  stay in the scene file (`ORIPORT_DATA_IN_SHARED=1` to retry).
- AnimationClips are not converted yet (5.3 layout differs a lot; this level's only Animation has no clip).
Also fixed: the template scene's v5 placeholder components (Camera, Rigidbody, joints) stayed in the scene file as
dangling components; the scene file now keeps only the scene settings objects (classes 29, 104, 157, 196).

## Step 5c (2026-12-09/10): the game's shared files as their own bundles

Ori's data is a normal Unity build: `levelN` + `sharedassetsN.assets` (the assets level N brought in first: meshes,
textures, materials, prefabs, data) and `resources.assets`; later levels reference earlier sharedassets files.
`shared <tpk> <sharedassetsN.assets|resources.assets> <template> <out> <Managed> [compat]` (`Shared.cs`) converts a
whole file into one bundle whose objects **keep their source path IDs** (except 1, the AssetBundle object's ID:
`StableId`); its internal file is `CAB-<md5("oriport/<name>")>`. Levels and other shared bundles reference it through
an external entry `archive:/CAB-.../CAB-...` with the same path ID (`TryExternal`), so nothing is copied twice and
prefabs are no longer pulled into levels. `pack <in> <out>` LZ4-compresses (chunked); `verify` also checks duplicate
path IDs. `ORIPORT_PARTS` / `ORIPORT_NO_EXTERNAL` help find which part of a file a problem comes from.

Level 3 (`sunkenGladesRunaway`) needs sharedassets0-3 and resources (followed transitively). Packed: resources 74 MB,
sharedassets0 9, 1 5, 2 25, 3 45 MB, the level itself **1 MB** (was 158 MB). All 27k objects match their type trees.

`preload <tpk> <scene bundle> <shared dir> <out>` fills the scene's `PreloadData` with everything the scene reaches
outside its scene file (level 3: 24,431 objects), MonoScripts first; `loadorder <dir>` writes `load-order.txt`.

**Phone (2026-12-10)**: level 3 with its five shared bundles loads in 0.7 s, 0 missing scripts anywhere, 0 unrecognized
components, no crash. `GamePlaceholder` now spawns the game's real `gameController` prefab; its systems log
NullReferenceExceptions every physics step (ControllerShakeLogic, AspectRatioManager, AchievementsLogic, ...) because
the game's normal startup has not run. That is the game startup step.

What it took:
- **The preload list.** Objects of other files that load only because a reference is followed lose their scripts
  ("The referenced script ... is missing", ~300 on the phone and in the editor; also the cause of the earlier losses
  with copied prefabs and with data assets in `.sharedAssets`). With the list filled: none.
- **Path ID 1** belongs to the AssetBundle object; resources.assets has a Material there and Unity refused the bundle
  ("not compatible with this newer version of the Unity runtime"). `StableId` moves it.
- **Compressed meshes** (`CompressedMesh.cs`): sharedassets0's only one, `UberShaderCustomMeshStatic`, is Ori's
  standard sprite mesh, referenced 1,039 times from this level alone. Unpacked bounds match the stored ones to 0.0005.
- Components whose script is missing in the game itself are dropped with their reference.

Correction: on 2026-12-09 this section blamed the refused bundle on load order and the missing scripts on the editor.
Both were wrong (a stale report file was read after the editor crashed; all five bundles load in any order on the
phone).

## Step 5d (2026-12-10): audio clips; no animation clips needed

- **AnimationClips: the game has none** (class census over all 303 levels and 305 .assets files:
  `classes <tpk> <dir> "*.assets"`). Its few Animation components are empty; Ori animates through its own scripts.
- **Audio** (`Audio.cs`): 2,161 AudioClips in 163 shared files, 972 MB. They are FSB5 Vorbis banks in `*.resource`
  files; Unity 2022 plays the same format, so the bytes are copied unchanged into `<CAB>.resource` inside the bundle
  (`m_Resource.m_Source` = `archive:/<CAB>/<CAB>.resource`). Prototype: template v6.
- **Phone**: 568 clips reachable from level 3: 567 load (4 of them streaming), 16 of 16 played clips produced sound
  (measured with `GetOutputData`). Known issue: `oriSpeechMedB` (resources.assets) is refused by FMOD every time
  ("Unsupported file or audio format") although its bytes are an exact copy with a valid FSB5 header.
- **Memory**: 862 MB PSS with level 3, its five bundles and all clips loaded. Too much for low-end phones; to
  investigate: DXT textures are unpacked to RGBA on the phone (-> ASTC), the preload list loads everything up front.

Not converted yet (as of 5d; the AudioMixer followed in step 6): 2 Fonts, RenderTextures in levels, game shaders.

## Step 6 (2026-12-10): the game boots itself on the phone

The test app's boot mode (a file named `boot` in its data folder) loads the shared and scene bundles and then only
calls `Application.LoadLevel("loadBootstrap")`, the game's first scene. The game's own code does the rest:
loadBootstrap -> shaderPrewarm + introLogos -> titleScreenSwallowsNest, game state Logos -> **StartScreen** after about
12 s. 60 fps on the S24 Ultra, 0 missing scripts, no crash in 60 s. **The picture is blank white** (no game shaders).

- **Resources.Load**: `ilpatch` points the game's 21 calls at `OriPortResources` (`unity/Assets/OriPort/Platform`),
  which loads from the resources bundle by the original path (`res/<path>`, from globalgamemanagers' ResourceManager).
  `preloadres` writes each path's preload list. 97 of 102 paths; the other 5 are shaders.
- **Global settings** (`HybridClrSpike/sync-game-settings.sh`): layer and tag names, collision matrix, gravity -45,
  1/60 s step, default physics material, voice counts. The shareable app must get these from the player's files or
  carry its own list of names (layer/tag names cannot be set at runtime).
- **AudioMixer** (classes 241, 243, 245): same layout in 2022, copied by name over a template v7 prototype. Without
  it every sound threw and leaked an object (about 120 per second).
- `shaderPrewarm` (level 302) must exist: the bootstrap waits for it.

Errors left (16 kinds): 15 come from missing shaders. The other, once per boot: `SceneRootRecruiter.Awake`, with
`introLogos` loaded twice; not understood yet (port bug or original behaviour).

## Step 7 (2026-12-10): the game's shaders; the title screen on the phone

The converter translates Ori's compiled Direct3D 11 programs to GLSL ES 3.00 in plain C#: no Unity, no Windows
library, so the same code can run on the phone. **The title screen draws on the S24 Ultra at 60 fps** (OpenGL ES 3).

- `Dxbc.cs` decodes the programs, `Glsl.cs` writes GLSL, `ShaderLab.cs` reads the render states, `ShaderAsset.cs`
  writes the Unity 2022 Shader object. **3,839 of 3,846 shaders** translate; all 6,256 generated programs pass the
  NDK's `glslc`. Left: 4x `sample_c_lz` (Standard and co.), an immediate constant buffer (`Water Shader`), and two
  engine built-ins (`VertexLit`, `UI Default Font`).
- Materials now keep every property, keyword and render queue; textures keep their wrap and filter modes.
- `Shader.Find` does not see shaders in bundles: `ilpatch` points it at `OriPortResources.FindShader`, and the
  resources bundle carries the ones found by name (`Hidden/SeparableBlur` is only in the prewarm scene's file;
  without it the last image step threw every frame and the screen was black).
- Shader prewarming is skipped (`UberShaderPrewarmer.Load`), so level 302 and its 3,800 shaders are not loaded.
- Development commands: `shadersurvey`, `glsltest` (translate everything), `shaderblob` (read 2022 program blobs).

Unity 2022.3 GLES program blob: u32 count, count x (offset, length, segment). Program entry: u32 202012090, u32 type
(4 = GLES3), 4 x 0, keywords (count, strings padded to 4), source (length, text with `#ifdef VERTEX` / `FRAGMENT`),
u32 vertex channel mask (position 1, normal 2, tangent 4, colour 8, texcoord0 16...), u32 0. An empty parameter entry
is enough: the engine asks the driver for uniforms. Matrices are `vec4 hlslcc_mtx4x4<name>[4]` (columns).

Open: 7 errors per boot (6 audio clips FMOD refuses, `SceneRootRecruiter` once); faint silhouettes in the title
screen's top corners, not yet compared with the PC; not played past the title screen; programs are all highp.

## Step 8 (2026-12-10): the whole game converted; gameplay on the phone

- **All 302 levels and 303 shared files convert in 7 minutes on the PC** (3.6 GB, level 302 = shader prewarm left
  out), 0 dangling references. `preloadall` writes every scene's preload list in one run (shared bundles opened once).
- Played on the S24 Ultra: title, menus, pause, the prologue (Naru finds Ori, first playable parts), skip prologue,
  Ori in the Sunken Glades: moving, jumping, taking damage. About 60 fps. No new error kinds.
- The touch controls (`unity/Assets/OriPort/Android`) are in the test app: `sync-game-test.sh` copies them and
  `Assets/Plugins/Android/AndroidManifest.xml` starts `OriGameActivity`.

### Memory, first cut (2026-12-10, S24 Ultra, Sunken Glades, total PSS): 1.69 -> 1.38 GB

- Opening all 605 bundles at startup cost about 300 MB before any content loaded (Unity keeps every open bundle's
  type and object tables). Now `OriPortScenes` opens a scene's bundles when the game first asks for that scene
  (`ilpatch` redirects the game's scene-load calls): 28 open in the Sunken Glades, 1-23 ms per scene.
  `scenedeps` writes `shared/scene-deps.txt`; `slim ... tree` drops type entries no object uses.
- Order matters: what `resources.bundle` refers to must be open before it, or Unity drops those entries and
  `Resources.Load` returns null for them (`loopingAudio` etc.).
- Dead end: bundles without type trees (`slim ... notree`) are refused ("references scripts that are not
  compatible"): Unity then needs correct script hashes.
- **Correction:** DXT is *not* unpacked on this phone: its driver has `GL_EXT_texture_compression_s3tc`. Phones
  without it still need ASTC.
- What is left (`MemoryReport` in the test app; measured before the change): 560 MB textures, 45 MB render textures,
  750 audio clips held compressed, 8,500 materials, 470 shaders.

### Memory, second cut (2026-12-10): tested on the S24 Ultra, 1.38 -> 1.20 GB

Rule from the user: nothing that lowers quality. `slim ... tree --stream <tpk> <StreamingAssets>`:
- 4,593 textures move to each bundle's `.resS`. Pixels inside the objects passed through Unity's heap: reserved
  went from 505 to 368 MB (used: 331 to 273 MB), total 1.38 -> 1.24 GB.
- The ten extras-video soundtracks (about 80 MB, loaded at the title screen) are no longer preloaded. No game code
  plays `AudioTrack`.
- `slimcheck` compared all 303 bundles: every texture and sound byte identical.
- The title screen's scene now unloads in gameplay (`ilpatch`; the original keeps it for a fast return): 1.20 GB,
  measured after a forced `UnloadUnusedAssets` (the game itself only does that at fades and on the map). After exiting
  to the title and loading again: 1.28 GB.

### Two bugs found on the way (fixed)

- **Revisited scenes came back pink.** On unload the game destroys the scene's own materials and meshes
  (`SceneRoot.SceneResources`). Reading them again fails while the scene's bundle stays open; `OriPortScenes` now
  reopens the bundle at each load. Checked with title -> save -> title -> save; not yet with two gameplay areas.
- **A few sounds failed ("Unsupported file or audio format").** A block that LZ4 packs to exactly its own size but is
  still marked LZ4 is misread by Unity. `fixblocks` stores such blocks plain (1 in the whole game now; which one
  depends on the file layout).

### Play fixes (2026-12-10)

- New touch controls, prompt icons, resolution option, and the freeze after leaving the app: see `docs/CHANGELOG.md`. New
  here: `icons` command (button pictures from the player's files), `build-glue.sh` (the glue DLL, D17), IL edits for the mouse,
  prompts, resolution and `runInBackground`.
- **Screen copy upside down:** `Glsl.FlipGrabPosition` corrects the vertex programs of shaders that read `_AlphaGrabTex`.
  Confirmed on the phone. Only 35 of 605 files changed, so `push.sh` is not needed for such a fix: compare checksums.

Known: 1.20 GB of memory in the Sunken Glades, still a lot for cheaper phones; some soft sprites and foreground edges
are hard or blocky (not the screen copy); no gamepad in the test app (it lacks the Input System package); most levels converted but not played.

## Next

Done: objects and references (2), game DLLs under HybridCLR (3), game components (4), scenes, shared files, audio (5),
boot (6), shaders (7), the whole game (8). AnimationClips: the game has none.

1. Done: the app starts the converter (InstallService.java).
2. Textures to ASTC on the device, for phones whose driver can't read DXT.
3. The videos on the device.
4. The last 7 shaders, highp to mediump where a slower phone needs it, more memory.

## The whole game at once: `install` (2026-12-10)

`install <game data dir> <kit dir> <out dir> [--delete] [--jobs n] [--icons dir] [--files list]` (`--files`: the app hands over the big files one at a time, D23). Kit: `classdata.tpk`, `template`, `templatescene` (the one from
`android-scene`), `compat-layouts/`, `levels.txt`, `shared.txt`. Result: `out/shared`, `out/scenes`, `out/dlls`, and `installed.txt` at the end. Prints `progress <n> <total> <file>`, then `done` (or
`error ...`); details in `out/install.log`. Run it again to resume. `--delete`: D21. Also patches the game DLLs (`out/dlls`) and writes the touch icons (`--icons dir`). Not included: videos.

| S24 Ultra, `--jobs 4 --delete` | `install` | Separate steps |
|---|---|---|
| Time | 517 s | 775 s |
| Peak memory | 733 MB | 4.4 GB |
| Most storage beyond the game files | 61 MB | about 12 GB |

Without `--delete` it also needs room for the result, 3.5 GB (calculated, not measured on the phone).

## On the phone (2026-12-10)

`Phone/build.sh` builds `oriport-converter` for Android arm64 from the `Spike/` sources (D20). Needs the NDK (Unity's) and the
internet once, for Microsoft's NuGet packages. Push it with the game's data folder, the template bundles, `compat-layouts` (plus
`netstandard.dll`) and `classdata.tpk`, `chmod 755`, and run the same commands. Output is byte-identical to the PC's.

Whole game, S24 Ultra, 2026-12-10 (levels 4 at a time, shared files 2 at a time):

| Step | Seconds |
|---|---|
| 302 levels | 118 |
| 303 shared files | 133 |
| preloadres, preloadall | 104 |
| slim (4 at a time) | 417 |
| fixblocks, scenedeps | 3 |
| **Total** | **775** |

Memory: 4.4 GB peak (all converter processes together), least free on the phone 956 MB. Storage: 10 GB of game files + 8.1 GB
in between + 3.6 GB result. Battery about 38 degrees C. All 605 bundles identical to the PC's (`scene-deps.txt` differs
only in line order and endings). `slim` is the slowest and the biggest saving: do it per file, right after converting, so
the 8 GB in between never exist.

Still PC-only inputs to replace before a release: `compat-layouts` and the `--ref` folders are Unity's own DLLs (only their type
layouts and names are used: precompute them into a small file of ours).
