// OriPort converter spike (D15), step 5b: legacy particles and GUIText/GUITexture -> OriPort.Compat MonoBehaviours.
// GPL-3.0-or-later.
//
// Unity 2022 has no EllipsoidParticleEmitter / ParticleAnimator / ParticleRenderer / WorldParticleCollider / GUIText /
// GUITexture. OriPort re-implements them as MonoBehaviours in OriPort.Compat (unity/Assets/OriPort/Compat). The same
// field mapping as the PC path (builder/OriPort.Builder/LegacyParticleConverter.cs, which works on YAML): native 5.3
// field names -> the stand-ins' serialized fields. The output layout comes from the OriPort.Compat DLL with 2022 rules,
// so Unity reads it directly (its type tree is the class's own).
using AssetsTools.NET;
using AssetsTools.NET.Extra;

static partial class Program
{
    static readonly Dictionary<int, (string cls, Dictionary<string, string> fields)> CompatParticleTypes = new()
    {
        [15] = ("EllipsoidParticleEmitter", new()
        {
            ["minSize"] = "m_MinSize", ["maxSize"] = "m_MaxSize", ["minEnergy"] = "m_MinEnergy", ["maxEnergy"] = "m_MaxEnergy",
            ["minEmission"] = "m_MinEmission", ["maxEmission"] = "m_MaxEmission", ["worldVelocity"] = "m_WorldVelocity",
            ["localVelocity"] = "m_LocalVelocity", ["rndVelocity"] = "m_RndVelocity", ["emitterVelocityScale"] = "m_EmitterVelocityScale",
            ["tangentVelocity"] = "m_TangentVelocity", ["angularVelocity"] = "m_AngularVelocity", ["rndAngularVelocity"] = "m_RndAngularVelocity",
            ["rndRotation"] = "m_RndRotation", ["Simulate in Worldspace?"] = "m_UseWorldSpace", ["m_OneShot"] = "m_OneShot",
            ["m_Ellipsoid"] = "m_Ellipsoid", ["m_MinEmitterRange"] = "m_MinEmitterRange", ["m_Emit"] = "m_Emit",
        }),
        [12] = ("ParticleAnimator", new()
        {
            ["Does Animate Color?"] = "m_DoesAnimateColor", ["worldRotationAxis"] = "m_WorldRotationAxis",
            ["localRotationAxis"] = "m_LocalRotationAxis", ["sizeGrow"] = "m_SizeGrow", ["rndForce"] = "m_RndForce",
            ["force"] = "m_Force", ["damping"] = "m_Damping", ["stopSimulation"] = "m_StopSimulation", ["autodestruct"] = "m_Autodestruct",
        }),
        [26] = ("ParticleRenderer", new()
        {
            ["m_Materials"] = "m_Materials", ["m_SortingLayerID"] = "m_SortingLayerID", ["m_SortingOrder"] = "m_SortingOrder",
            ["m_StretchParticles"] = "m_StretchParticles", ["m_LengthScale"] = "m_LengthScale", ["m_VelocityScale"] = "m_VelocityScale",
            ["m_CameraVelocityScale"] = "m_CameraVelocityScale", ["m_MaxParticleSize"] = "m_MaxParticleSize",
        }),
        [76] = ("WorldParticleCollider", Same("m_BounceFactor", "m_CollisionEnergyLoss", "m_CollidesWith", "m_SendCollisionMessage", "m_MinKillVelocity")),
        [132] = ("GUIText", Same("m_Text", "m_Anchor", "m_Alignment", "m_PixelOffset", "m_LineSpacing", "m_TabSize", "m_Font",
                                 "m_Material", "m_FontSize", "m_FontStyle", "m_Color", "m_RichText")),
        [131] = ("GUITexture", Same("m_Texture", "m_Color", "m_PixelInset", "m_LeftBorder", "m_RightBorder", "m_TopBorder", "m_BottomBorder")),
    };

    static Dictionary<string, string> Same(params string[] names) => names.ToDictionary(n => n, n => n);

    sealed partial class BundleWriter
    {
        public IMonoBehaviourTemplateGenerator? CompatLayouts;   // MonoCecilTempGenerator over a folder with OriPort.Compat.dll
        readonly Dictionary<string, AssetTypeTemplateField> compatTemplates = new();
        static readonly UnityVersion Target2022 = new("2022.3.62f3");

        AssetTypeTemplateField CompatTemplate(string cls)
        {
            if (compatTemplates.TryGetValue(cls, out var t)) return t;
            // The MonoBehaviour header (m_GameObject, m_Enabled, m_Script, m_Name) from the template's own MonoBehaviour.
            var header = Field(CidMonoBehaviour).TemplateField;
            var baseField = new AssetTypeTemplateField
            {
                Name = header.Name, Type = header.Type, ValueType = header.ValueType, IsArray = false, IsAligned = header.IsAligned,
                HasValue = header.HasValue, Children = header.Children.Take(4).ToList(),
            };
            t = CompatLayouts!.GetTemplateField(baseField, "OriPort.Compat.dll", "", cls, Target2022)
                ?? throw new Exception($"no layout for OriPort.Compat {cls}");
            return compatTemplates[cls] = t;
        }

        Ref ConvertLegacyParticle(Source s, AssetsFileInstance file, AssetFileInfo info, AssetTypeValueField src, Ref go, Out o)
        {
            var (cls, fields) = CompatParticleTypes[info.TypeId];
            if (CompatLayouts == null) { skipped.Add($"{cls}: no OriPort.Compat layouts (pass the compat dir)"); return Ref.Null; }
            var dst = ValueBuilder.DefaultValueFieldFromTemplate(CompatTemplate(cls));
            dst["m_Enabled"].AsBool = src["m_Enabled"].IsDummy || src["m_Enabled"].AsBool;
            dst["m_Name"].AsString = "";
            foreach (var (from, to) in fields)
            {
                var c = src[from]; var d = dst[to];
                if (c.IsDummy || d.IsDummy) continue;
                CopyValue(s, file, c, d, o, $"{cls}.{to}");
            }
            if (info.TypeId == 12) AnimatorColours(src, dst);
            if (info.TypeId == 26 && !src["UV Animation"].IsDummy)
            {
                var uv = src["UV Animation"];
                dst["m_UVAnimationXTile"].AsInt = uv["x Tile"].AsInt;
                dst["m_UVAnimationYTile"].AsInt = uv["y Tile"].AsInt;
                dst["m_UVAnimationCycles"].AsFloat = uv["cycles"].AsFloat;
            }
            var r = Reserve(o, file, info.PathId);
            var (script, index) = Script(o, "OriPort.Compat", "", cls, 0, dst.TemplateField);
            Ptr(dst["m_GameObject"], go, o);
            Ptr(dst["m_Script"], script, o);
            Write(r, CidMonoBehaviour, dst, index, "Compat " + cls);
            return r;
        }

        // colorAnimation[0..4] (ColorRGBA, packed rgba: r in the low byte) -> Color32[5].
        static void AnimatorColours(AssetTypeValueField src, AssetTypeValueField dst)
        {
            var arr = dst["m_ColorAnimation"]["Array"];
            var list = new List<AssetTypeValueField>();
            for (int i = 0; i < 5; i++)
            {
                var c = src[$"colorAnimation[{i}]"];
                if (c.IsDummy) break;
                uint rgba = c["rgba"].IsDummy ? 0xffffffff : c["rgba"].AsUInt;
                var e = ValueBuilder.DefaultValueFieldFromArrayTemplate(arr);
                if (!e["rgba"].IsDummy) e["rgba"].AsUInt = rgba;     // Color32 serializes packed, like 5.3's ColorRGBA
                else { e["r"].AsByte = (byte)rgba; e["g"].AsByte = (byte)(rgba >> 8); e["b"].AsByte = (byte)(rgba >> 16); e["a"].AsByte = (byte)(rgba >> 24); }
                list.Add(e);
            }
            arr.Children = list;
        }
    }
}
