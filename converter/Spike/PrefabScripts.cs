// OriPort converter spike (D15), step 4: the game's own MonoBehaviours (and the MonoScripts they use) in the
// Unity 2022 bundle. GPL-3.0-or-later.
//
// 5.3 player files have no type trees: a MonoBehaviour's fields are read with the layout generated from the game DLL
// (AssetsTools MonoCecilTempGenerator, 5.3 serialization rules, corrected by TemplateFixes.cs). The data is written as
// it is (5.3 layout) together with a type tree describing exactly that layout; Unity 2022 then reads it by field name
// ("safe binary read"): fields 5.3 didn't serialize keep their defaults, as the game always saw them. Every PPtr
// inside is rewritten (Target): objects converted in this bundle get their new IDs, MonoBehaviour assets without a
// GameObject (ScriptableObject-style data) and prefabs from other files are converted too, meshes/materials/textures
// go through the asset converters; anything else becomes null and is listed in the report.
using AssetsTools.NET;
using AssetsTools.NET.Extra;

static partial class Program
{
    sealed partial class BundleWriter
    {
        readonly Queue<(AssetsFileInstance file, AssetFileInfo info, Ref id, Ref go)> pending = new();

        readonly Queue<Action> late = new();        // built-in components

        Ref QueueBehaviour(AssetsFileInstance file, AssetFileInfo info, Ref go, Out o)
        {
            if (map.TryGetValue((file.path, info.PathId), out var known)) return known;
            var r = Reserve(o, file, info.PathId);
            map[(file.path, info.PathId)] = r;
            pending.Enqueue((file, info, r, go));
            return r;
        }

        bool HasScript(Source s, AssetsFileInstance file, AssetFileInfo info) =>
            s.Get(file, am.GetBaseField(file, info, AssetReadFlags.SkipMonoBehaviourFields)["m_Script"]).baseField != null;

        /// Writes every queued built-in component and MonoBehaviour (components of the copied trees, then the assets they reference).
        public void WriteBehaviours(Source s)
        {
            while (pending.Count > 0 || late.Count > 0)
            {
                if (late.TryDequeue(out var component)) { component(); continue; }
                var (file, info, r, go) = pending.Dequeue();
                var bf = am.GetBaseField(file, info);
                if (bf == null) { skipped.Add($"MonoBehaviour {info.PathId}: unreadable"); continue; }
                CheckRoundTrip(file, info, bf);
                var scriptSrc = s.Get(file, bf["m_Script"]).baseField;
                if (scriptSrc == null) { skipped.Add($"MonoBehaviour {info.PathId}: no script"); continue; }
                WriteBehaviour(s, file, bf, r, go, scriptSrc["m_AssemblyName"].AsString, scriptSrc["m_Namespace"].AsString,
                    scriptSrc["m_ClassName"].AsString, scriptSrc["m_ExecutionOrder"].IsDummy ? 0 : scriptSrc["m_ExecutionOrder"].AsInt);
            }
        }

        // Writes a MonoBehaviour whose fields are already in `bf` (layout = bf.TemplateField); PPtrs still point into
        // the source file `file` and are remapped here.
        void WriteBehaviour(Source s, AssetsFileInstance file, AssetTypeValueField bf, Ref r, Ref go, string asm, string ns, string cls, int order)
        {
            var (script, index) = Script(r.O!, asm, ns, cls, order, bf.TemplateField);
            Remap(s, file, bf, "", r.O!);
            Ptr(bf["m_GameObject"], go, r.O!);
            Ptr(bf["m_Script"], script, r.O!);
            Write(r, CidMonoBehaviour, bf, index, "MonoBehaviour " + cls);
        }

        // The 5.3 layout must reproduce the source bytes exactly, or the DLL-generated template is wrong.
        void CheckRoundTrip(AssetsFileInstance file, AssetFileInfo info, AssetTypeValueField bf)
        {
            byte[] again = bf.WriteToByteArray();
            var rd = file.file.Reader;
            rd.Position = info.GetAbsoluteByteOffset(file.file);
            byte[] orig = rd.ReadBytes((int)info.ByteSize);
            if (!again.AsSpan().SequenceEqual(orig))
            {
                RoundTripMismatches++;
                skipped.Add($"round trip differs: MonoBehaviour {info.PathId} ({orig.Length} -> {again.Length} bytes)");
            }
        }

        // One MonoScript (in `assets`, like Unity's scene builds) per class, plus a script-type entry and a type tree in
        // each file that has MonoBehaviours of it.
        readonly Dictionary<string, Ref> scriptObjects = new();
        readonly Dictionary<(Out, string), ushort> scriptIndex = new();

        (Ref script, ushort index) Script(Out o, string asm, string ns, string cls, int order, AssetTypeTemplateField layout)
        {
            if (asm.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)) asm = asm[..^4];      // 2022 writes "Assembly-CSharp"
            string key = $"{asm}|{ns}|{cls}";
            if (!scriptObjects.TryGetValue(key, out var script))
            {
                var ms = Field(CidMonoScript);
                ms["m_Name"].AsString = cls;
                ms["m_ClassName"].AsString = cls;
                ms["m_Namespace"].AsString = ns;
                ms["m_AssemblyName"].AsString = asm;
                ms["m_ExecutionOrder"].AsInt = order;
                foreach (var b in ms["m_PropertiesHash"].Children) b.AsByte = 0;   // unknown; the type tree carries the layout
                script = scriptObjects[key] = Add(assets, CidMonoScript, ms);
            }
            if (!scriptIndex.TryGetValue((o, key), out ushort index))
            {
                var meta = o.Inst.file.Metadata;
                index = (ushort)meta.ScriptTypes.Count;
                meta.ScriptTypes.Add(new AssetPPtr(o == assets ? 0 : assetsFileId, script.Id));
                meta.TypeTreeTypes.Add(TemplateFieldToTypeTree.Convert(layout, CidMonoBehaviour, index));
                scriptIndex[(o, key)] = index;
            }
            return (script, index);
        }

        // Rewrites every PPtr below `f` (except m_Script / m_GameObject, set by the caller) for an object in `from`.
        void Remap(Source s, AssetsFileInstance file, AssetTypeValueField f, string path, Out from)
        {
            foreach (var c in f.Children)
            {
                if (c.TypeName.StartsWith("PPtr<", StringComparison.Ordinal))
                {
                    if (path == "" && (c.FieldName == "m_Script" || c.FieldName == "m_GameObject")) continue;
                    Ptr(c, Target(s, file, c, $"{path}{c.FieldName}"), from);
                }
                else if (c.Children.Count > 0) Remap(s, file, c, $"{path}{c.FieldName}.", from);
            }
        }

        Ref Target(Source s, AssetsFileInstance file, AssetTypeValueField pptr, string where)
        {
            if (pptr["m_PathID"].AsLong == 0) return Ref.Null;
            var e = s.Get(file, pptr);
            if (e.info == null) { skipped.Add($"{where}: unresolved reference"); return Ref.Null; }
            if (map.TryGetValue((e.file.path, e.info.PathId), out var r)) return r;
            if (TryExternal(e, out var ext)) return ext;
            int cid = e.info.TypeId;
            switch (cid)
            {
                case CidMesh: return ConvertMeshRef(s, file, pptr);
                case CidMaterial: return ConvertMaterial(s, file, pptr);
                case CidTexture2D: return ConvertTexture(s, file, pptr);
                case CidMonoBehaviour:
                case < 0:
                    var mb = am.GetBaseField(e.file, e.info, AssetReadFlags.SkipMonoBehaviourFields);
                    if (mb["m_GameObject"]["m_PathID"].AsLong == 0) return QueueBehaviour(e.file, e.info, Ref.Null, DataInScene ? scene : assets);   // a data asset
                    return PrefabObject(s, e, where);
                case CidGameObject:
                case CidTransform:
                    return PrefabObject(s, e, where);
                case CidShader: return ShaderAsset(s, e);
                case CidAudioClip: return AudioAsset(s, e);
                case 134: case 241: case 243: case 245:     // PhysicMaterial, AudioMixer (controller, group, snapshot)
                    return ConvertBuiltinAsset(s, e);
                // AnimationClip (74): the 5.3 clip layout differs a lot from 2022's; not converted until one is checked.
                default:
                    // A component of a prefab in another file, or an asset type not converted yet.
                    if (e.baseField != null && !e.baseField["m_GameObject"].IsDummy) return PrefabObject(s, e, where);
                    skipped.Add($"{where}: {((AssetClassID)cid)} not converted");
                    return Ref.Null;
            }
        }
    }
}
