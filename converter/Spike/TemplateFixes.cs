// OriPort converter spike (D15): corrections to AssetsTools' MonoBehaviour layouts for Unity 5.3 data.
// GPL-3.0-or-later.
//
// MonoCecilTempGenerator (3.0.6) writes the pre-5.5 Gradient as key0..key7 only. Unity 5.3 serialises
// key0..7 (ColorRGBA, 4 bytes each), ctime0..7 and atime0..7 (UInt16), m_NumColorKeys, m_NumAlphaKeys (UInt8,
// aligned): 68 bytes. Found by the byte-exact round trip (FogGradientController in level3: 104 vs 68 bytes).
using AssetsTools.NET;
using AssetsTools.NET.Extra;

sealed class FixedTempGenerator : IMonoBehaviourTemplateGenerator
{
    readonly IMonoBehaviourTemplateGenerator inner;
    public FixedTempGenerator(IMonoBehaviourTemplateGenerator inner) => this.inner = inner;
    public void Dispose() => inner.Dispose();

    public AssetTypeTemplateField GetTemplateField(AssetTypeTemplateField baseField, string assemblyName, string nameSpace, string className, UnityVersion unityVersion)
    {
        var f = inner.GetTemplateField(baseField, assemblyName, nameSpace, className, unityVersion);
        if (f != null && unityVersion.major == 5 && unityVersion.minor < 5) Fix(f);
        return f;
    }

    static void Fix(AssetTypeTemplateField f)
    {
        if (f.Type == "Gradient" && f.Children.Count == 8 && f.Children[0].Name == "key0")
        {
            for (int i = 0; i < 8; i++) f.Children.Add(Leaf("ctime" + i, "UInt16", AssetValueType.UInt16, false));
            for (int i = 0; i < 8; i++) f.Children.Add(Leaf("atime" + i, "UInt16", AssetValueType.UInt16, false));
            f.Children.Add(Leaf("m_NumColorKeys", "UInt8", AssetValueType.UInt8, false));
            f.Children.Add(Leaf("m_NumAlphaKeys", "UInt8", AssetValueType.UInt8, true));
            return;
        }
        foreach (var c in f.Children) Fix(c);
    }

    static AssetTypeTemplateField Leaf(string name, string type, AssetValueType vt, bool aligned) => new AssetTypeTemplateField
    {
        Name = name, Type = type, ValueType = vt, IsArray = false, IsAligned = aligned, HasValue = true,
        Children = new List<AssetTypeTemplateField>(),
    };
}
