# Rendering

The shaders themselves: [shaders.md](shaders.md).

## Title-screen storm and TransparencyAnimator

- The prologue storm (`*onNewGameCinematic/stormFX/introRainParticles`, legacy particle system) sits in the title
  scene from the start. Its `TransparencyAnimator` keeps it invisible until the cinematic: in Awake it collects the
  child renderers whose material has `_Color` and fades their alpha, turning a renderer off at alpha <= 0.01.
- Our legacy-particle stand-ins must therefore create their renderer and material **before** the game's Awake
  calls (`[DefaultExecutionOrder(-10000)]`, setup in Awake, not Start). Otherwise the animator caches nothing and the
  rain shows over the menu. Fixed and confirmed by the user and by screenshots (smoke-14).

## Environment lighting (EnvironmentLight / EnvironmentShadingModifier)

- Scene lights are bound per material: `_LightMain0/1` and `_LightBounce0/1` (textures), `..._US_ST` (rotation
  vector), `_LightMainColor0/1`, `_LightBounceColor0/1`, plus turbulence settings. None of these are declared in
  the shaders' Properties blocks; they exist only as shader globals/uniforms that the scripts set.
- `ClearBind` in the original writes the texture slots with `SetColor(..., Color.clear)`: in Unity 5.3 that did
  nothing visible; in 2022 it blocks later `SetTexture` on that material. OriPort's patch makes it a no-op (same
  on-screen result as the original).

## The screen copy: `_AlphaGrabTex` (2026-12-10, read from the code and the lifted shaders)

- `UberAlphaBuffer` copies the camera image's alpha to a half-size texture in `UberPostProcess.DoPost`; world shaders read it
  in the **next** frame, shifted by `_CameraVelocity`.
- 54 shaders read it (50 different programs after translation), all with the same Direct3D form of `ComputeGrabScreenPos` in the vertex
  program: `uv = (0.5x + 0.5w, 0.5w - 0.5y)`. On OpenGL that is upside down; it needs `+ 0.5y`.
- Seen on the phone as the ground's outline mirrored over the sky and trees. Fixed and confirmed on
  the phone (2026-12-10).
- The post shader's own flip (`_MainTex_TexelSize.y < 0`) needs no change: on OpenGL that value is never negative.

## Sorting layers (2026-12-10)

Nearly every sprite is on one of the game's ten sorting layers, in drawing order: water, earlyZ, fillsZ, farBackground, background, center, lighting,
distortion, foreground, farForeground (globalgamemanagers, TagManager). 5.3 stores a renderer's layer ID; 2022 also the layer's place in the list
(`m_SortingLayer`, Default = 0). Uber shaders are ZTest Less and nearly all ZWrite Off; only about a dozen write depth, so the order matters.

## Pitfalls

### The title logo vanished: the editor saved a faded material (2026-12-08)

The game fades scene objects by writing to their shared material (TransparencyAnimator). In the editor that
material is a project asset, and Unity saved it with alpha 0 after a run faded the logo out; every later run then
read 0 as the logo's original alpha. Fixed with `OriPortMaterialGuard` (discards play-mode material changes,
refuses to save .mat files while playing; smoke test 15 logged "Not saving 242 material(s)"). The damaged
colours were restored from AssetRipper Yaml exports of the played scenes (levels 0-3, 59, 60, 302 with their
sharedassets and resources.assets): 171 materials restored, 66 left unmatched (not from those scenes).
**Correction (2026-12-09):** test APKs are built from this same project, so they inherited every damaged
material: the user's phone run showed the spirit leaf invisible through the leaf-journey cutscene (its 5
materials were saved at alpha 0 on 2026-12-08 14:43-16:27). Second pass over all 476 materials written since the
import (`tools/restore_play_materials.py notes/changed-mats-2.txt --clean <played-yaml> --clean <prologue-yaml>`,
prologue-yaml = levels 4, 53, 55, 63): 57 more restored, 0 left at alpha 0. Matching fixes that made it work:
restore only colour properties all candidates agree on (lookalikes differ in atlas offsets); clean materials whose
texture lives outside the export are a wildcard group (exact texture matches win); counter-named generated
textures (`Texture2D_1425`) are compared by kind only. 4 set by hand (twins / remaining value; 2 glows at 0.50 of
an ambiguous 0.50-or-1). Players' builds (D15 converter) start from the game files, not this project.
TransparencyAnimator multiplies by `OriginalAlpha` read from the shared material once, so a saved 0 is permanent.
