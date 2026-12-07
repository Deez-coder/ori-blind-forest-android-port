// OriPort compatibility layer. GPL-3.0-or-later.
// Stand-in for UnityEngine.MovieTexture (removed in Unity 2018.2). Ori DE plays its videos through AVPro
// on PC; MovieTexture is only referenced by MovieTextureController and VideoDescriptor, and the export
// contains no MovieTexture assets. This class lets that code compile: casts to it yield null at runtime.
// Real playback goes through UnityEngine.Video.VideoPlayer (see docs/STATUS.md, video work).
using UnityEngine;

public class MovieTexture : Texture
{
    bool m_Playing;

    public bool isPlaying => m_Playing;
    public bool loop { get; set; }
    public AudioClip audioClip => null;
    public float duration => 0f;
    public bool isReadyToPlay => false;

    public void Play() => m_Playing = true;
    public void Pause() => m_Playing = false;
    public void Stop() => m_Playing = false;
}
