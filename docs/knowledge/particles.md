# Particles and other removed components

## Legacy components in scenes and prefabs (counted 2026-12-07, AssetRipper export)

Component documents across the 301 scenes and 2,001 prefabs, by type. These are the ones Unity 2022 no longer has:

| Class ID | Type | Count | Handled by |
| --- | --- | --- | --- |
| 15 | EllipsoidParticleEmitter | 2,573 | `Compat/LegacyParticles/EllipsoidParticleEmitter.cs` |
| 12 | ParticleAnimator | 2,573 | `Compat/LegacyParticles/ParticleAnimator.cs` |
| 26 | ParticleRenderer | 2,573 | `Compat/LegacyParticles/ParticleRenderer.cs` |
| 76 | WorldParticleCollider | 227 | `Compat/LegacyParticles/WorldParticleCollider.cs` |
| 132 | GUIText | 11 | `Compat/LegacyGUI/GUIText.cs` |
| 131 | GUITexture | 6 | `Compat/LegacyGUI/GUITexture.cs` (screen faders) |

No MeshParticleEmitter (87) and no MovieTexture assets. Everything else used (MeshRenderer 173k, ParticleSystem 5k,
joints, colliders, LineRenderer, TrailRenderer, Animation, TextMesh) still exists in 2022.

- The YAML uses the Unity 5 layout: `m_Component` entries are keyed by class ID (`- 15: {fileID: N}`). Scenes are
  flattened: no prefab instances or overrides, so renaming fields can't break an override.
- `builder convert-legacy-particles` rewrites all of them into MonoBehaviours, keeping their fileIDs (dry run over
  the full export: 365 files changed).
- Legacy sizes are world units unaffected by the emitter's scale (stand-in uses `Shape` scaling for world space);
  `sizeGrow` adds sizeGrow x start size per second (linear, community measurement, ? exact rule).
- Legacy behaviour that the stand-ins only approximate is marked `?` in the code (damping, size growth, one-shot
  repeat, tangent velocity, UV animation with cycles 0, collision energy loss, GUI colour doubling). To be compared
  with the PC build.

## API use of removed types in code (decompiled, grep)

- ParticleEmitter: `emit`, `minEmission`/`maxEmission` (most), `minEnergy`, `particleCount`, `Emit()`,
  `ClearParticles()`, `particles` (get/set, in `PrewarmParticles`, using `Particle` position/velocity/energy/
  startEnergy/size/rotation/angularVelocity/color).
- GUIText: `text` only. GUITexture: `color`, `texture`, `material`. MovieTexture: `Play`, `Stop`, `Pause`,
  `isPlaying`, `loop`, `audioClip` (AVPro-based classes; still to do).

## Pitfalls

### Stand-in components set up in Start are too late (2026-12-08)

Game scripts that cache renderers in Awake (TransparencyAnimator) see nothing if a stand-in builds its renderer in
Start. Build in Awake with an early `DefaultExecutionOrder`.

### Legacy particle sizes: modern Hierarchy scaling and compounding growth (2026-12-09)

The user saw a big box over Ori/Naru on every jump: `seinJumpDustEffectParticles` (dust under a 3.7x prefab
with a (1.25, 2) child scale). The stand-in set `scalingMode = Hierarchy`, so the ParticleSystem multiplied the
legacy world-unit sizes by the transform scale (up to 7.4x), and size growth was `exp(sizeGrow * life)` (17x for
this dust). Fixed: World-space emitters use `Shape` scaling (positions already go through the transform), and
growth is linear, `1 + sizeGrow * t` (community measurement: size 100, sizeGrow 0.5 -> 150 after 1 s).

### "Again when empty" races with "destroy when empty" (2026-12-11)

A stand-in that restarts an effect at zero particles must leave the scripts that end it a frame to see the zero first.

### Gibs that never stop: emissionRate in 2022 replaces the curve (2026-12-11)

`ParticleSystem.emissionRate = value` is `emission.rateOverTime = value` in 2022: the curve that makes a 0.2 s burst becomes a constant rate. `DetachOnKill.OnPoolSpawned`
writes the rate back each time the pool reuses an effect (`deadCreepExplode*`, `deadEnemyWaterExplode`, `energyPlantExplode`...), so they sprayed until removed, 3-5 s.
All 11 calls now go to `OriPortParticles.SetRate` (`CodeUpdate.cs`). Found by reading the code; the first theory (the entry above) was about other emitters.
Confirmed on the S24 Ultra by the user.
