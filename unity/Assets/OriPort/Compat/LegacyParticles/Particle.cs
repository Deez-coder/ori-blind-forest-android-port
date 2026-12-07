// OriPort compatibility layer. GPL-3.0-or-later.
// Stand-in for UnityEngine.Particle (legacy particles, removed in Unity 2018.3).
// Only the members the game uses are provided.
using UnityEngine;

public struct Particle
{
    public Vector3 position;
    public Vector3 velocity;
    public float energy;
    public float startEnergy;
    public float size;
    public float rotation;
    public float angularVelocity;
    public Color color;
}
