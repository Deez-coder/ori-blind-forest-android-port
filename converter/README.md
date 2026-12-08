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
dotnet Spike/bin/Release/net8.0/OriPort.Converter.Spike.dll dump    <classdata.tpk> <file.assets|bundle> <ClassName> [name]
```

## Next

1. Many objects per bundle (template with N slots or generated preload tables), references between objects
   (PPtr remapping: material -> texture, renderer -> mesh/material).
2. A GameObject hierarchy with a game MonoBehaviour, loaded through HybridCLR (the big remaining unknown).
3. Scenes (scene bundles) and the streaming the game does (ScenesManager).
4. Shaders: GLSL ES 3 backend for the lifter, written as Unity 2022 Shader objects.
5. Textures to ASTC on the device; compressed meshes (`m_MeshCompression`); AudioClips; AnimationClips.
