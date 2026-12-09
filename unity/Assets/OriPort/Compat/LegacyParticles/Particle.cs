// OriPort compatibility layer. GPL-3.0-or-later.
// Stand-in for UnityEngine.Particle (legacy particles, removed in Unity 2018.3).
// Only the members the game uses are provided. They are properties, as in Unity 5.3: the game's compiled DLL calls
// get_position/set_position etc. (on the phone the original DLL is used as it is, see converter `ilpatch`).
using UnityEngine;

public struct Particle
{
    public Vector3 position { get; set; }
    public Vector3 velocity { get; set; }
    public float energy { get; set; }
    public float startEnergy { get; set; }
    public float size { get; set; }
    public float rotation { get; set; }
    public float angularVelocity { get; set; }
    public Color color { get; set; }
}
