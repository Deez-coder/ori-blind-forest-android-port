// OriPort converter spike (D15), step 5b: built-in components and assets converted by field name. GPL-3.0-or-later.
//
// Each object is written over a prototype from the template bundle (template v5: Unity 2022 objects with Unity's own
// default values, e.g. Rigidbody's automatic centre of mass, joints' mass scale 1, MeshCollider cooking options).
// Fields with the same name are copied from the 5.3 object (recursively, arrays resized, PPtrs remapped); fields 5.3
// didn't have keep the prototype's default. Known layout changes are handled in Adjust.
//
// Legacy particle components (removed from Unity) become OriPort.Compat MonoBehaviours (CompatParticles.cs).
using AssetsTools.NET;
using AssetsTools.NET.Extra;

static partial class Program
{
    // Built-in classes copied by field name over a template prototype.
    static readonly HashSet<int> ByName = new()
    {
        54,  // Rigidbody
        64, 65, 135, 136,   // MeshCollider, BoxCollider, SphereCollider, CapsuleCollider
        153, 145, 59,       // ConfigurableJoint, SpringJoint, HingeJoint
        120, 96,            // LineRenderer, TrailRenderer
        198, 199,           // ParticleSystem, ParticleSystemRenderer
        102, 111, 82, 20,   // TextMesh, Animation, AudioSource, Camera
        134,                // PhysicMaterial (asset)
    };

    sealed partial class BundleWriter
    {
        TypeTreeType? TypeFromClassDb(int cid) => null;     // every output type comes from the template prototypes
        readonly Dictionary<string, int> defaulted = new(); // "Class.field" left at the prototype's default

        Ref ConvertBuiltin(Source s, AssetsFileInstance file, AssetFileInfo info, AssetTypeValueField src, Ref go, Out o, string goName)
        {
            int cid = info.TypeId;
            if (CompatParticleTypes.ContainsKey(cid)) return ConvertLegacyParticle(s, file, info, src, go, o);
            if (!ByName.Contains(cid) || !proto.ContainsKey(cid)) { skipped.Add($"{goName}: {TypeName(cid)}"); return Ref.Null; }
            if (Environment.GetEnvironmentVariable("ORIPORT_TRACE") == goName)
            {
                // The 5.3 source of one object's built-ins, to compare with what Unity 2022 reads back.
                using var w = new StreamWriter($"trace-{goName}-{TypeName(cid)}.txt");
                var old = Console.Out; Console.SetOut(w); PrintField(src, 0); Console.SetOut(old);
            }
            var r = Reserve(o, file, info.PathId);
            // Filled in once every object has its place (WriteBehaviours): one can point at an object further down the tree, e.g. a
            // joint at the body it hangs on. Done at once, that reference would be empty, and the joint would pull to the world's origin.
            late.Enqueue(() =>
            {
                var dst = Field(cid);
                CopyByName(s, file, src, dst, o, TypeName(cid));
                Adjust(cid, src, dst);
                if (!dst["m_GameObject"].IsDummy) Ptr(dst["m_GameObject"], go, o);
                Write(r, cid, dst);
            });
            return r;
        }

        /// A built-in asset referenced from converted data (PhysicMaterial, AnimationClip).
        Ref ConvertBuiltinAsset(Source s, AssetExternal e)
        {
            var key = (e.file.path, e.info.PathId);
            if (map.TryGetValue(key, out var known)) return known;
            if (TryExternal(e, out var ext)) return ext;
            var r = map[key] = Reserve(assets, e.file, e.info.PathId);
            var dst = Field(e.info.TypeId);
            CopyByName(s, e.file, e.baseField, dst, assets, TypeName(e.info.TypeId));
            Adjust(e.info.TypeId, e.baseField, dst);
            Write(r, e.info.TypeId, dst);
            return r;
        }

        void CopyByName(Source s, AssetsFileInstance file, AssetTypeValueField src, AssetTypeValueField dst, Out o, string path)
        {
            var bySrc = new Dictionary<string, AssetTypeValueField>();
            foreach (var c in src.Children) bySrc.TryAdd(c.FieldName, c);
            foreach (var d in dst.Children)
            {
                if (d.FieldName == "m_GameObject") continue;
                if (!bySrc.TryGetValue(d.FieldName, out var c))
                {
                    if (!path.Contains('[') && path.Count(ch => ch == '.') < 2) { string k = $"{path}.{d.FieldName}"; defaulted[k] = defaulted.GetValueOrDefault(k) + 1; }
                    continue;
                }
                CopyValue(s, file, c, d, o, $"{path}.{d.FieldName}");
            }
        }

        void CopyValue(Source s, AssetsFileInstance file, AssetTypeValueField c, AssetTypeValueField d, Out o, string path)
        {
            if (d.TypeName.StartsWith("PPtr<", StringComparison.Ordinal))
            {
                if (c.TypeName.StartsWith("PPtr<", StringComparison.Ordinal)) Ptr(d, Target(s, file, c, path), o);
                return;
            }
            if (d.Value?.ValueType == AssetValueType.ByteArray || c.Value?.ValueType == AssetValueType.ByteArray)
            {
                if (c.Value?.ValueType == AssetValueType.ByteArray && d.Value != null) d.AsByteArray = c.AsByteArray;
                return;
            }
            if (d.TypeName == "Array" || d.TemplateField.IsArray)
            {
                if (!(c.TypeName == "Array" || c.TemplateField.IsArray)) return;
                var list = new List<AssetTypeValueField>(c.Children.Count);
                for (int i = 0; i < c.Children.Count; i++)
                {
                    var e = ValueBuilder.DefaultValueFieldFromArrayTemplate(d);
                    CopyValue(s, file, c.Children[i], e, o, path + "[]");
                    list.Add(e);
                }
                d.Children = list;
                if (d.Value?.AsArray is AssetTypeArrayInfo) d.Value.AsArray = new AssetTypeArrayInfo(list.Count);
                return;
            }
            if (d.Children.Count == 0 && d.Value != null)
            {
                if (c.Value == null) return;
                SetLeaf(c, d);
                return;
            }
            if (c.Children.Count == 0 && c.Value != null && !d["value"].IsDummy && d["value"].Children.Count == 0)
            {
                // A plain value in 5.3 that became a multi-mode parameter (ShapeModule radius/arc): {value, mode...}.
                SetLeaf(c, d["value"]);
                return;
            }
            if (d.TypeName == "MinMaxCurve" && c.Children.Count == 0 && c.Value != null)
            {
                // A plain float in 5.3 that became a curve (e.g. some particle settings): constant mode.
                d["scalar"].AsFloat = c.AsFloat; d["minMaxState"].AsShort = 0;
                return;
            }
            if (!c["rgba"].IsDummy && c.Children.Count == 1 && !d["r"].IsDummy && d["rgba"].IsDummy)
            {
                // 5.3 ColorRGBA (packed bytes, r lowest) -> 2022 ColorRGBA (four floats).
                uint v = c["rgba"].AsUInt;
                d["r"].AsFloat = (v & 0xff) / 255f; d["g"].AsFloat = ((v >> 8) & 0xff) / 255f;
                d["b"].AsFloat = ((v >> 16) & 0xff) / 255f; d["a"].AsFloat = (v >> 24) / 255f;
                return;
            }
            var before = d.TypeName == "MinMaxCurve" ? c : null;
            CopyByName(s, file, c, d, o, path);
            if (before != null) FixMinMaxCurve(before, d);
        }

        static void SetLeaf(AssetTypeValueField c, AssetTypeValueField d)
        {
            var v = c.Value;
            switch (d.Value.ValueType)
            {
                case AssetValueType.Bool: d.AsBool = v.ValueType == AssetValueType.Bool ? v.AsBool : v.AsLong != 0; break;
                case AssetValueType.Int8: d.Value.AsSByte = (sbyte)v.AsLong; break;
                case AssetValueType.UInt8: d.Value.AsByte = (byte)v.AsLong; break;
                case AssetValueType.Int16: d.Value.AsShort = (short)v.AsLong; break;
                case AssetValueType.UInt16: d.Value.AsUShort = (ushort)v.AsLong; break;
                case AssetValueType.Int32: d.AsInt = (int)v.AsLong; break;
                case AssetValueType.UInt32: d.AsUInt = (uint)v.AsULong; break;
                case AssetValueType.Int64: d.AsLong = v.AsLong; break;
                case AssetValueType.UInt64: d.AsULong = v.AsULong; break;
                case AssetValueType.Float: d.AsFloat = v.ValueType is AssetValueType.Float or AssetValueType.Double ? v.AsFloat : v.AsLong; break;
                case AssetValueType.Double: d.AsDouble = v.AsDouble; break;
                case AssetValueType.String: d.AsString = v.AsString; break;
            }
        }

        // 5.3 MinMaxCurve: {maxCurve, minCurve, scalar, minMaxState}; "two constants" (state 3) stored as
        // scalar * curve key values. 2022 keeps both constants in scalar (max) and minScalar (min).
        static void FixMinMaxCurve(AssetTypeValueField src, AssetTypeValueField dst)
        {
            if (src["minMaxState"].IsDummy || dst["minScalar"].IsDummy) return;
            if (src["minMaxState"].AsInt != 3) return;
            float scalar = src["scalar"].AsFloat;
            float Key0(string curve) { var k = src[curve]["m_Curve"]["Array"].Children; return k.Count > 0 ? k[0]["value"].AsFloat : 1f; }
            dst["scalar"].AsFloat = scalar * Key0("maxCurve");
            dst["minScalar"].AsFloat = scalar * Key0("minCurve");
        }

        // Known differences after the copy.
        void Adjust(int cid, AssetTypeValueField src, AssetTypeValueField dst)
        {
            switch (cid)
            {
                case 198: AdjustParticleSystem(src, dst); break;
                case 199:   // ParticleSystemRenderer: shadows were off in Ori's data anyway; keep the renderer cheap
                case 120: case 96:
                    if (!dst["m_CastShadows"].IsDummy) dst["m_CastShadows"].AsByte = 0;
                    if (!dst["m_ReceiveShadows"].IsDummy) dst["m_ReceiveShadows"].AsByte = 0;
                    if (cid != 199) AdjustLine(src, dst["m_Parameters"]);
                    break;
            }
        }

        // Line and trail: 5.3 has two widths and 2 or 5 evenly spaced colours; 2022 a width curve and a gradient.
        static void AdjustLine(AssetTypeValueField src, AssetTypeValueField dst)
        {
            bool trail = src["m_Parameters"].IsDummy;
            float from = (trail ? src["m_StartWidth"] : src["m_Parameters"]["startWidth"]).AsFloat, to = (trail ? src["m_EndWidth"] : src["m_Parameters"]["endWidth"]).AsFloat;
            var keys = dst["widthCurve"]["m_Curve"]["Array"]; var list = new List<AssetTypeValueField>();
            for (int i = 0; i < 2; i++)
            {
                var k = ValueBuilder.DefaultValueFieldFromArrayTemplate(keys);
                k["time"].AsFloat = i; k["value"].AsFloat = i == 0 ? from : to;
                k["inSlope"].AsFloat = k["outSlope"].AsFloat = to - from;
                k["inWeight"].AsFloat = k["outWeight"].AsFloat = 1 / 3f;
                list.Add(k);
            }
            keys.Children = list;
            dst["widthMultiplier"].AsFloat = 1;
            var colours = trail ? Enumerable.Range(0, 5).Select(i => src["m_Colors"][$"m_Color[{i}]"]).ToArray()
                                : new[] { src["m_Parameters"]["m_StartColor"], src["m_Parameters"]["m_EndColor"] };
            if (colours.Any(c => c["rgba"].IsDummy)) throw new InvalidDataException("line or trail colours in an unknown layout");
            var g = dst["colorGradient"];
            for (int i = 0; i < colours.Length; i++)
            {
                uint v = colours[i]["rgba"].AsUInt; var k = g[$"key{i}"];
                k["r"].AsFloat = (v & 0xff) / 255f; k["g"].AsFloat = ((v >> 8) & 0xff) / 255f; k["b"].AsFloat = ((v >> 16) & 0xff) / 255f; k["a"].AsFloat = (v >> 24) / 255f;
                g[$"ctime{i}"].AsUShort = g[$"atime{i}"].AsUShort = (ushort)(i * 65535 / (colours.Length - 1));
            }
            g["m_NumColorKeys"].AsByte = g["m_NumAlphaKeys"].AsByte = (byte)colours.Length;
        }

        // ParticleSystem fields renamed or restructured between 5.3 and 2022 (what Unity's own upgrade code does when it
        // loads an old ParticleSystem).
        static void AdjustParticleSystem(AssetTypeValueField src, AssetTypeValueField dst)
        {
            dst["simulationSpeed"].AsFloat = src["speed"].AsFloat;
            // 5.3 bool "move with transform" (true = local space) -> 2022 simulation space (Local 0, World 1).
            if (src["moveWithTransform"].Value?.ValueType == AssetValueType.Bool)
                dst["moveWithTransform"].AsInt = src["moveWithTransform"].AsBool ? 0 : 1;

            var se = src["EmissionModule"]; var de = dst["EmissionModule"];
            bool byDistance = !se["m_Type"].IsDummy && se["m_Type"].AsInt == 1;
            CopyCurve(se["rate"], de[byDistance ? "rateOverDistance" : "rateOverTime"]);
            if (byDistance) { de["rateOverTime"]["scalar"].AsFloat = 0; de["rateOverTime"]["minMaxState"].AsShort = 0; }
            int bursts = se["m_BurstCount"].IsDummy ? 0 : se["m_BurstCount"].AsInt;
            var barr = de["m_Bursts"]["Array"]; var bl = new List<AssetTypeValueField>();
            for (int i = 0; i < Math.Min(bursts, 4); i++)
            {
                var b = ValueBuilder.DefaultValueFieldFromArrayTemplate(barr);
                b["time"].AsFloat = se[$"time{i}"].AsFloat;
                int lo = se[$"cnt{i}"].AsInt, hi = se[$"cntmax{i}"].IsDummy ? lo : se[$"cntmax{i}"].AsInt;
                var cc = b["countCurve"];
                cc["minMaxState"].AsShort = (short)(lo == hi ? 0 : 3);
                cc["scalar"].AsFloat = hi; if (!cc["minScalar"].IsDummy) cc["minScalar"].AsFloat = lo;
                b["cycleCount"].AsInt = 1; b["repeatInterval"].AsFloat = 0.01f;
                if (!b["probability"].IsDummy) b["probability"].AsFloat = 1;
                bl.Add(b);
            }
            barr.Children = bl;

            var ss = src["ShapeModule"]; var ds = dst["ShapeModule"];
            int type = ss["type"].AsInt;
            // Shell variants were removed: same shape with zero thickness (emit from the surface).
            int baseType = type switch { 1 => 0, 3 => 2, 7 => 4, 9 => 8, 11 => 10, _ => type };
            ds["type"].AsInt = baseType;
            if (baseType != type) ds["radiusThickness"].AsFloat = 0;
            if (type == 5)
            {
                ds["m_Scale"]["x"].AsFloat = ss["boxX"].AsFloat; ds["m_Scale"]["y"].AsFloat = ss["boxY"].AsFloat; ds["m_Scale"]["z"].AsFloat = ss["boxZ"].AsFloat;
            }
            if (!ss["randomDirection"].IsDummy) ds["randomDirectionAmount"].AsFloat = ss["randomDirection"].AsBool ? 1 : 0;
        }

        static void CopyCurve(AssetTypeValueField c, AssetTypeValueField d)
        {
            // MinMaxCurve to MinMaxCurve with the same sub-fields (no references inside).
            d["scalar"].AsFloat = c["scalar"].AsFloat; d["minMaxState"].AsShort = (short)c["minMaxState"].AsInt;
            foreach (var curve in new[] { "maxCurve", "minCurve" }) CopyPlain(c[curve], d[curve]);
            FixMinMaxCurve(c, d);
        }

        static void CopyPlain(AssetTypeValueField c, AssetTypeValueField d)
        {
            if (d.TemplateField.IsArray || d.TypeName == "Array")
            {
                var l = new List<AssetTypeValueField>();
                foreach (var e in c.Children) { var n = ValueBuilder.DefaultValueFieldFromArrayTemplate(d); CopyPlain(e, n); l.Add(n); }
                d.Children = l; return;
            }
            if (d.Children.Count == 0) { if (d.Value != null && c.Value != null) SetLeaf(c, d); return; }
            foreach (var dc in d.Children) { var cc = c[dc.FieldName]; if (!cc.IsDummy) CopyPlain(cc, dc); }
        }

        public string DefaultedReport(int n = 70) =>
            string.Join("; ", defaulted.OrderByDescending(kv => kv.Value).Take(n).Select(kv => $"{kv.Key} x{kv.Value}"));
    }
}
