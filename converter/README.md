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

## Next

1. ~~Many objects per bundle, references between objects~~ (done, step 2 above).
2. A GameObject hierarchy with a game MonoBehaviour, loaded through HybridCLR (the big remaining unknown).
3. Scenes (scene bundles) and the streaming the game does (ScenesManager).
4. Shaders: GLSL ES 3 backend for the lifter, written as Unity 2022 Shader objects.
5. Textures to ASTC on the device; compressed meshes (`m_MeshCompression`, 15 of 49 renderers in the step 2 test); AudioClips; AnimationClips.
