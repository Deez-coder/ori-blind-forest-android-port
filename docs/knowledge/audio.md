# Sound and music

## Audio checks (2026-12-08, converted project in the editor)

- Mixer `Resources/MasterMixer.mixer`: 21 group-volume parameters, exposed under AssetRipper-invented names
  (`TMUPJJH`, ...) that have the **same CRC32 as the real names** (`music`, `underwater`, ...), so the game's
  `mixer.SetFloat("music", ...)` still works (confirmed with GetFloat during play).
- Every group sends to `underwater` (Lowpass Simple) at 0 dB and to `reverb` (SFX Reverb) at about -40 dB; the game
  keeps the `underwater` group at -70 dB (`MixerGroupSettings.Underwater = 0`, range 70 dB) except when the
  `underwaterSnapshot` (Underwater 1.05) is active. Measured during the prologue: underwater -70 dB, reverb -70 dB.
- 2,161 clips exported as Ogg Vorbis (686 mono, 1,475 stereo); all decode, 23 with a harmless "Overread 8 bits"
  at the end. Doppler Factor 0, default speaker mode 5.1, 48 kHz. No reverb zones or audio filter components.
- **Solved: the "robotic, underwater" sound** layered over the title screen was `mainMenuAmbience`, a 4-channel
  (quad) clip. AssetRipper writes the right audio packets but puts **1 channel** in the Ogg Vorbis identification
  header, so Unity decodes 4-channel data as mono. 227 clips are affected (all the quad ones). Found with the smoke
  test's per-clip mute cycle (`-oriAudioSolo`) and confirmed with an A/B run (`-oriAudioAB mainMenuAmbience`); fixed
  by the builder step `fix-audio-channels`, which takes the channel count from the clip's `.audioclip` Yaml
  (`m_Channels`), patches the header byte (`"\x01vorbis"` + 11) and recomputes the first Ogg page's CRC. Checked:
  40 sampled clips decode cleanly as 4 channels; the user confirmed the sound is gone (2026-12-08).
- 52 clips have no `.audioclip` Yaml yet (their data files weren't in the Yaml export); a full-game Yaml export
  will cover them.

## Music compositions (SoundComposition)

- 6 compositions (ScriptableObjects in `MonoBehaviour/`): dayOneCave, dayOneOpening, dayTwoSeinAfterBerries,
  dayTwoSeinBeforeBerries, nightTime, theGift. Loops play continuously; layers play on the loops marked in
  `LoopsToPlay`. `theGift` (first playable scene) has one layer but `LoopCount: 0` and an empty list: the original
  threw ArgumentOutOfRange every loop and that layer never played. OriPort skips it quietly (same sound).

## Pitfalls

### Listening tests that mute mixer groups prove nothing (2026-12-08)

The game writes its mixer volumes every frame, so muting a group from the test was undone at once and the first
listening test was inconclusive. Mute the `AudioSource`s instead (`src.mute`), one clip at a time.

### AssetRipper quad Vorbis clips sound "underwater" (2026-12-08)

4-channel clips export with a 1-channel Vorbis header; Unity plays them as garbled mono. Fixed by
`fix-audio-channels`.
