// OriPort compatibility layer. GPL-3.0-or-later.
// Stand-in for UnityEngine.GUITexture (class 131, removed in Unity 2019.3). In Ori it is used for
// screen faders. Legacy placement: transform.position x/y = viewport centre, localScale x/y = size as a
// fraction of the screen, plus m_PixelInset in pixels. Legacy GUI colours are doubled (0.5 = unchanged).
using UnityEngine;

[AddComponentMenu("OriPort/Legacy/GUI Texture")]
public class GUITexture : MonoBehaviour
{
    [SerializeField] Texture m_Texture;
    [SerializeField] Color m_Color = new Color(0.5f, 0.5f, 0.5f, 0.5f);
    [SerializeField] Rect m_PixelInset;
    [SerializeField] int m_LeftBorder, m_RightBorder, m_TopBorder, m_BottomBorder;

    Material m_Material;

    public Texture texture { get => m_Texture; set => m_Texture = value; }
    public Color color { get => m_Color; set => m_Color = value; }
    public Material material { get => m_Material; set => m_Material = value; }
    public Rect pixelInset { get => m_PixelInset; set => m_PixelInset = value; }

    void OnGUI()
    {
        if (m_Texture == null || Event.current.type != EventType.Repaint) return;
        // ? Doubling applies to alpha as well as colour.
        Color c = new Color(
            Mathf.Clamp01(m_Color.r * 2f), Mathf.Clamp01(m_Color.g * 2f),
            Mathf.Clamp01(m_Color.b * 2f), Mathf.Clamp01(m_Color.a * 2f));
        if (c.a <= 0f) return;

        Vector3 p = transform.position;
        Vector3 s = transform.localScale;
        float w = s.x * Screen.width + m_PixelInset.width;
        float h = s.y * Screen.height + m_PixelInset.height;
        float x = p.x * Screen.width - s.x * Screen.width * 0.5f + m_PixelInset.x;
        float y = p.y * Screen.height - s.y * Screen.height * 0.5f + m_PixelInset.y;
        var rect = new Rect(x, Screen.height - y - h, w, h);   // GUI space has y down

        Color old = GUI.color;
        GUI.color = c;
        if (m_Material != null) Graphics.DrawTexture(rect, m_Texture, m_Material);
        else GUI.DrawTexture(rect, m_Texture, ScaleMode.StretchToFill, true);
        GUI.color = old;
    }
}
