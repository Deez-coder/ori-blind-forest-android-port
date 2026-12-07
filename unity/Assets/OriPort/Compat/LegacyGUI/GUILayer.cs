// OriPort compatibility layer. GPL-3.0-or-later.
// Stand-in for UnityEngine.GUILayer (removed in Unity 2019.3). In old Unity a camera needed a GUILayer to
// draw GUIText / GUITexture. The stand-ins draw through OnGUI instead, so this component does nothing.
using UnityEngine;

[AddComponentMenu("OriPort/Legacy/GUI Layer")]
public class GUILayer : MonoBehaviour
{
}
