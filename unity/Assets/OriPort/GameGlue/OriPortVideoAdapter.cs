// OriPort game glue. GPL-3.0-or-later.
// The game's IVideoPlayer, forwarding to OriPortVideoPlayer (which can't implement the game's interface itself:
// on phones OriPort's runtime is a separate assembly from the game's DLL).
//
// GameGlue/ is the only OriPort code that references game types. It compiles in the PC project, where the game's
// decompiled scripts are in the same assembly. On phones there is no such source: the converter's `ilpatch`
// writes this same class into the player's game DLL (converter/Spike/IlPatch.cs, keep the two in step).
public class OriPortVideoAdapter : IVideoPlayer
{
    readonly OriPortVideoPlayer m_Player;
    OnDelegate m_Finished;

    public OriPortVideoAdapter(OriPortVideoPlayer player)
    {
        m_Player = player;
        player.OnPlaybackFinished = Fire;
    }

    void Fire() { if (m_Finished != null) m_Finished(); }

    public OnDelegate OnPlaybackFinished { get => m_Finished; set => m_Finished = value; }
    public string Filename { set => m_Player.Filename = value; }
    public bool IsPlaying => m_Player.IsPlaying;
    public bool IsPaused => m_Player.IsPaused;
    public void Play() => m_Player.Play();
    public void Pause() => m_Player.Pause();
    public void Stop() => m_Player.Stop();
}
