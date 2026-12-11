# Shaders

What is drawn, and in which order: [rendering.md](rendering.md).

## What the game has

- The game uses a generated **uber shader** system. `Shader.Find` names include 15 `Hidden/UberShader/<32-hex>`
  shaders (several with an `_FB` fallback twin), plus `Hidden/SeinWaterBlur`, `Hidden/SeinWaterUpdate`,
  `Hidden/DOFBlur`, `Hidden/SeparableBlur` and built-in particle/GUI shaders. Supporting classes:
  `UberShaderPrewarmer`, `ShaderWarmMeUp`, `UberAtlas*`, `UberGaussianBlur`, `UberDofTextureGenerator`,
  `UberGhostTrail`.
- The build only has D3D shader bytecode (built for D3D11), so every one of these shaders has to be rewritten
  for GLES 3 / Vulkan.
- **AssetRipper 2.0.0 export (2026-12-07): 3,811 shaders.** 3,761 are `Hidden/UberShader/<32-hex>` (some with an
  `_FB` twin); about 50 have names (Sein water top/edge/cross/lava, Sein post-processing, bloom bright pass, blurs,
  upsample, lens flare, additive/alpha blend families, particles, AVPro colour conversion, an Xbox One video shader).
- AssetRipper writes each shader as a **placeholder** (a default surface shader); the original code is gone, but the
  `Properties` block is intact.
- **The uber variants are combinations of about 40 feature modules**, which can be read from their properties
  (3,761 variants, 1,549 distinct property sets, 198 distinct property names). Main texture + atlas + screen mask (in
  nearly all), up to three multiply layers and two additive layers (each with a mask, some with distortion or
  parallax), mask and dissolve mask, distortion (+ extra), turbulence (rotation, scale, translation, distortion,
  transparency), interaction (rotation, punch, light), animation curves (rotation, translate X/Y, scale,
  transparency), waterline (above and below), spirit light mask, character light, outline, cluster bone animation,
  environment tint, hurt colour, hue shift, fade, text.
- Consequence: the mobile port needs **one** hand-written uber shader with feature keywords, and a builder step
  that maps each variant's property set to its keywords. Not 3,761 shaders. The exact maths comes from the
  original DXBC (to be extracted) and from the C# that sets these properties.
- Raw data: `<private workspace>\notes\uber_propsets.txt` (one line per variant, sorted property names).

## Original shaders (2026-12-08, from the Yaml export of sharedassets32.assets, 967 shaders)

- Every D3D11 program is vs_4_0 / ps_4_0. Instruction set: mad/mul/add/mov dominate; also sincos, sample,
  sample_l, div, dp2/3/4, sqrt, max/min, exp/log, rsq, round_ni, movc, lt/ge/eq/ne, and, frc, deriv_rtx/rty,
  discard_nz, if/else/loop (rare). Integer `iadd`/`itof` only in the SeinWater shaders; `sample_c_lz` only in
  `Standard`.
- **936 of 963 lifted shaders write their own clip-space depth** (e.g. `z = depth * 0.000833`, D3D convention
  0 = near) instead of using the projection's depth row. Unity 2022 uses reversed Z on D3D11/Vulkan/Metal, so
  without a conversion every such object fails the depth test and the world doesn't draw (confirmed: title screen
  was empty haze before, correct after `o.z = o.w - o.z`; GL needs `2z - w`). Nine of them also use the projection's z row, for fog:
  SeinWater/Top, SeinWater/Lava, FX/Water and six FX shaders (2026-12-11).
- **Water:** `UberWaterReflection` draws layers 22 and 28 mirrored into `_ReflectionTex`; `SeinWater/Top` has no other colour source, so without it there is no water.
- **5.3 trails and lines:** `m_StartWidth`, `m_EndWidth`, `m_Colors` (five colours); lines `m_Parameters` (two). 2022: a width curve and a gradient.
- **Enemies shooting from walls:** `pinkPlantSpawnerProjectile/trail` (sharedassets34), pink to gold, 1.0 to 0.3 wide.
- Ori's colours are stored at half strength (the uber pixel shader does `rgb * tint * 2`, `alpha * 2`).
- Atlas sprites stored rotated: `_DepthFlipScreen.y = 1` swaps U and V; sprite UVs are clamped, not wrapped.
- Keyword variants: the post shader (`DESAT/NO_DESAT`, `MOTION_BLUR/NO_MOTION_BLUR`, `TWIRL/NO_TWIRL`) and a few
  FX/particle/video shaders; keywords are in each program entry's header, not in the ShaderLab text.

## Pitfalls

### Lifted shaders drew nothing: reversed Z (2026-12-08)

The first lifted build showed only the UI over a flat haze. Cause: the original vertex programs write their own
depth in D3D's old convention; Unity 2022 renders with reversed Z. The translator now converts depth when a
program's depth isn't made from the projection's depth row (2026-12-11: merely *using* that row, for fog, had fooled it, and the water was invisible).

### Screen textures are upside down when Direct3D shaders are translated to OpenGL (2026-12-10)

Unity decides the texture direction when it compiles a shader, so D3D11 bytecode holds D3D's rule as plain numbers. It
translates without an error and looks almost right. Look for a mirrored ghost of the scene. Effects that use
`_ProjectionParams.x` are safe: Unity sets it per platform.
