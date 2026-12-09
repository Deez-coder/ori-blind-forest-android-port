// OriPort platform layer. GPL-3.0-or-later.
// The game's IVideoPlayer, implemented with UnityEngine.Video.VideoPlayer instead of the Windows-only AVPro
// plugin. Plays <StreamingAssets>/<name>.mp4 (the builder converts the shipped .avi files to H.264 MP4, which
// every Android phone decodes in hardware) full screen over the camera, with its own audio.
//
// MultiplatformVideoPlayer is pointed here by a builder rule (patch-scripts), on every platform, so the
// Android path is the one exercised on PC as well.
//
// It does not implement the game's IVideoPlayer itself: on phones OriPort's runtime is its own assembly and can't
// reference game types. The game talks to it through OriPortVideoAdapter (an IVideoPlayer that forwards here):
// C# in GameGlue/ for the PC project, and the same class written into the game's DLL by the converter's `ilpatch`.
using System;
using System.IO;
using UnityEngine;
using UnityEngine.Video;

[AddComponentMenu("OriPort/Video Player")]
public class OriPortVideoPlayer : MonoBehaviour
{
    VideoPlayer m_Player;
    AudioSource m_Audio;
    string m_Path;
    bool m_Paused;
    bool m_PlayRequested;

    public Action OnPlaybackFinished { get; set; }

    public string Filename
    {
        set => m_Path = Path.Combine(OriPortPaths.StreamingAssets, value + ".mp4");
    }

    public bool IsPlaying => m_Player != null && (m_Player.isPlaying || m_PlayRequested);
    public bool IsPaused => m_Paused;

    /// <summary>
    /// Returns the OriPort player on the game's video GameObject, adding it if needed, and switches off the
    /// AVPro components there before they start (they would fail to load their Windows DLL).
    /// </summary>
    public static OriPortVideoPlayer For(GameObject host)
    {
        foreach (var mb in host.GetComponents<MonoBehaviour>())
        {
            if (mb == null) continue;
            string n = mb.GetType().Name;
            if (n.StartsWith("AVPro", StringComparison.Ordinal) || n == "WindowsVideoPlayer") mb.enabled = false;
        }
        var player = host.GetComponent<OriPortVideoPlayer>();
        if (player == null) player = host.AddComponent<OriPortVideoPlayer>();
        return player;
    }

    void EnsurePlayer()
    {
        if (m_Player != null) return;
        m_Audio = gameObject.AddComponent<AudioSource>();
        m_Audio.playOnAwake = false;
        m_Player = gameObject.AddComponent<VideoPlayer>();
        m_Player.playOnAwake = false;
        m_Player.source = VideoSource.Url;
        m_Player.renderMode = VideoRenderMode.CameraNearPlane;
        m_Player.aspectRatio = VideoAspectRatio.FitInside;
        m_Player.skipOnDrop = true;                       // keep audio in sync on slow phones
        m_Player.audioOutputMode = VideoAudioOutputMode.AudioSource;
        m_Player.controlledAudioTrackCount = 1;
        m_Player.EnableAudioTrack(0, true);
        m_Player.SetTargetAudioSource(0, m_Audio);
        m_Player.loopPointReached += _ => Finish();
        m_Player.errorReceived += (_, message) =>
        {
            Debug.LogError($"[OriPort] video error for {m_Path}: {message}");
            Finish();
        };
        m_Player.prepareCompleted += p =>
        {
            if (m_PlayRequested && !m_Paused) p.Play();
            m_PlayRequested = false;
        };
    }

    public void Play()
    {
        EnsurePlayer();
        if (string.IsNullOrEmpty(m_Path)) { Finish(); return; }
        if (!m_Path.Contains("://") && !File.Exists(m_Path))
        {
            Debug.LogWarning($"[OriPort] video not found, skipping: {m_Path}");
            Finish();
            return;
        }
        m_Player.targetCamera = Camera.main;
        if (m_Player.url != m_Path) m_Player.url = m_Path;
        m_Paused = false;
        if (m_Player.isPrepared) m_Player.Play();
        else
        {
            m_PlayRequested = true;
            m_Player.Prepare();
        }
    }

    // The game calls Pause() to toggle (ActionButtonA, and losing / regaining focus).
    public void Pause()
    {
        if (m_Player == null) return;
        m_Paused = !m_Paused;
        if (m_Paused) m_Player.Pause();
        else m_Player.Play();
    }

    public void Stop()
    {
        if (m_Player != null) m_Player.Stop();
        Finish();
    }

    void Finish()
    {
        m_Paused = false;
        m_PlayRequested = false;
        var callback = OnPlaybackFinished;
        callback?.Invoke();
    }
}
