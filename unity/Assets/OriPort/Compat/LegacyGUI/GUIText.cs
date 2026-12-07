// OriPort compatibility layer. GPL-3.0-or-later.
// Stand-in for UnityEngine.GUIText (class 132, removed in Unity 2019.3). In Ori it shows debug and
// counter text. Placement follows the legacy rules: transform.position x/y are viewport coordinates
// (0..1), plus m_PixelOffset; m_Anchor is a TextAnchor.
using UnityEngine;

[AddComponentMenu("OriPort/Legacy/GUI Text")]
public class GUIText : MonoBehaviour
{
    [SerializeField] string m_Text = "";
    [SerializeField] int m_Anchor;
    [SerializeField] int m_Alignment;
    [SerializeField] Vector2 m_PixelOffset;
    [SerializeField] float m_LineSpacing = 1f;
    [SerializeField] float m_TabSize = 4f;
    [SerializeField] Font m_Font;
    [SerializeField] Material m_Material;
    [SerializeField] int m_FontSize;
    [SerializeField] int m_FontStyle;
    [SerializeField] Color32 m_Color = new Color32(255, 255, 255, 255);
    [SerializeField] bool m_RichText = true;

    GUIStyle m_Style;

    public string text { get => m_Text; set => m_Text = value ?? ""; }
    public Color color { get => m_Color; set => m_Color = value; }
    public Font font { get => m_Font; set { m_Font = value; m_Style = null; } }
    public Material material { get => m_Material; set => m_Material = value; }
    public int fontSize { get => m_FontSize; set { m_FontSize = value; m_Style = null; } }
    public TextAnchor anchor { get => (TextAnchor)m_Anchor; set => m_Anchor = (int)value; }
    public Vector2 pixelOffset { get => m_PixelOffset; set => m_PixelOffset = value; }
    public FontStyle fontStyle { get => (FontStyle)m_FontStyle; set { m_FontStyle = (int)value; m_Style = null; } }
    public TextAlignment alignment { get => (TextAlignment)m_Alignment; set { m_Alignment = (int)value; m_Style = null; } }
    public float lineSpacing { get => m_LineSpacing; set => m_LineSpacing = value; }
    public bool richText { get => m_RichText; set { m_RichText = value; m_Style = null; } }

    void OnGUI()
    {
        if (string.IsNullOrEmpty(m_Text) || Event.current.type != EventType.Repaint) return;
        if (m_Style == null)
        {
            m_Style = new GUIStyle(GUI.skin.label)
            {
                font = m_Font,
                fontSize = m_FontSize,
                fontStyle = (FontStyle)m_FontStyle,
                richText = m_RichText,
                wordWrap = false,
                alignment = (TextAnchor)m_Alignment,
            };
        }
        m_Style.normal.textColor = m_Color;
        var content = new GUIContent(m_Text);
        Vector2 size = m_Style.CalcSize(content);
        Vector3 p = transform.position;
        // Viewport → GUI space (y down).
        float x = p.x * Screen.width + m_PixelOffset.x;
        float y = (1f - p.y) * Screen.height - m_PixelOffset.y;
        int a = m_Anchor;
        x -= size.x * (a % 3) * 0.5f;         // column: left / centre / right
        y -= size.y * (a / 3) * 0.5f;         // row: upper / middle / lower (GUI y points down)
        GUI.Label(new Rect(x, y, size.x, size.y), content, m_Style);
    }
}
