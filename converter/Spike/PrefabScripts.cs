// OriPort converter spike (D15), step 4: the game's own MonoBehaviours (and the MonoScripts they use) in the
// Unity 2022 bundle. GPL-3.0-or-later.
//
// 5.3 player files have no type trees: a MonoBehaviour's fields are read with the layout generated from the game DLL
// (AssetsTools MonoCecilTempGenerator, 5.3 serialization rules). The data is written as it is (5.3 layout) together
// with a type tree describing exactly that layout; Unity 2022 then reads it by field name ("safe binary read"):
// fields 5.3 didn't serialize keep their defaults, as the game always saw them. Every PPtr inside is rewritten:
// objects converted in this bundle get their new path IDs, MonoScripts become script objects in the bundle, other
// MonoBehaviour assets (ScriptableObject-style data, no GameObject) are converted too, meshes/materials/textures go
// through the step 2 converters; anything else becomes null and is listed in the report.
using AssetsTools.NET;
using AssetsTools.NET.Extra;

static partial class Program
{
    sealed partial class BundleWriter
    {
        readonly Dictionary<(string, long), long> map = new();                                 // tree objects
        readonly Queue<(AssetsFileInstance file, AssetFileInfo info, long id, long goId)> pending = new();
        readonly Dictionary<string, (long id, ushort index)> scripts = new();                  // "asm|ns|class"
        long sharedNextId;                       // scene mode: MonoScripts go into .sharedAssets, like Unity's builds
        public int RoundTripMismatches;

        void Map(AssetsFileInstance file, long srcId, long id) { if (srcId != 0) map[(file.path, srcId)] = id; }

        static long SourceId(Source s, AssetsFileInstance file, AssetTypeValueField srcGo, int cid)
        {
            foreach (var pair in srcGo["m_Component"]["Array"].Children)
            {
                var ce = s.Get(file, ComponentPPtr(pair));
                if (ce.info?.TypeId == cid) return ce.info.PathId;
            }
            return 0;
        }

        long QueueBehaviour(AssetsFileInstance file, AssetFileInfo info, long goId)
        {
            if (map.TryGetValue((file.path, info.PathId), out long known)) return known;
            long id = Reserve();
            map[(file.path, info.PathId)] = id;
            pending.Enqueue((file, info, id, goId));
            return id;
        }

        /// Writes every queued MonoBehaviour (components of the copied tree, then the assets they reference).
        public void WriteBehaviours(Source s)
        {
            while (pending.Count > 0)
            {
                var (file, info, id, goId) = pending.Dequeue();
                var bf = am.GetBaseField(file, info);
                if (bf == null) { skipped.Add($"MonoBehaviour {info.PathId}: unreadable"); continue; }
                CheckRoundTrip(file, info, bf);

                var scriptRef = s.Get(file, bf["m_Script"]).baseField;
                if (scriptRef == null) { skipped.Add($"MonoBehaviour {info.PathId}: no script"); continue; }
                var (scriptId, scriptIndex) = Script(scriptRef, bf.TemplateField);

                Remap(s, file, bf, "");
                Ptr(bf["m_GameObject"], goId);
                Ptr(bf["m_Script"], scriptId);
                if (sharedInst != null) bf["m_Script"]["m_FileID"].AsInt = shaderFileId;    // .sharedAssets

                var ni = AssetFileInfo.Create(inst.file, id, CidMonoBehaviour, scriptIndex, null);
                if (ni == null) throw new Exception($"no type entry for script index {scriptIndex}");
                ni.SetNewData(bf);
                inst.file.Metadata.AddAssetInfo(ni);
                written.Add(id);
                string key = "MonoBehaviour " + scriptRef["m_ClassName"].AsString;
                counts[key] = counts.GetValueOrDefault(key) + 1;
            }
        }

        // The 5.3 layout must reproduce the source bytes exactly, or the DLL-generated template is wrong.
        void CheckRoundTrip(AssetsFileInstance file, AssetFileInfo info, AssetTypeValueField bf)
        {
            byte[] again = bf.WriteToByteArray();
            var r = file.file.Reader;
            r.Position = info.GetAbsoluteByteOffset(file.file);
            byte[] orig = r.ReadBytes((int)info.ByteSize);
            if (!again.AsSpan().SequenceEqual(orig))
            {
                RoundTripMismatches++;
                skipped.Add($"round trip differs: MonoBehaviour {info.PathId} ({orig.Length} -> {again.Length} bytes)");
            }
        }

        // One MonoScript object + script-type entry + type tree per script class.
        (long id, ushort index) Script(AssetTypeValueField src, AssetTypeTemplateField layout)
        {
            string asm = src["m_AssemblyName"].AsString, ns = src["m_Namespace"].AsString, cls = src["m_ClassName"].AsString;
            if (asm.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)) asm = asm[..^4];      // 2022 writes "Assembly-CSharp"
            string key = $"{asm}|{ns}|{cls}";
            if (scripts.TryGetValue(key, out var known)) return known;

            var ms = Field(CidMonoScript);
            ms["m_Name"].AsString = cls;
            ms["m_ClassName"].AsString = cls;
            ms["m_Namespace"].AsString = ns;
            ms["m_AssemblyName"].AsString = asm;
            ms["m_ExecutionOrder"].AsInt = src["m_ExecutionOrder"].IsDummy ? 0 : src["m_ExecutionOrder"].AsInt;
            foreach (var b in ms["m_PropertiesHash"].Children) b.AsByte = 0;   // unknown; the type tree carries the layout
            long id; int scriptFile = 0;
            if (sharedInst != null)
            {
                // Scene bundles built by Unity keep MonoScripts in .sharedAssets; the scene file reaches them through
                // its external entry. (In the scene file itself the editor accepted them, the phone player did not.)
                if (sharedNextId == 0) sharedNextId = sharedInst.file.AssetInfos.Max(i => i.PathId) + 1;
                id = sharedNextId++;
                var si = AssetFileInfo.Create(sharedInst.file, id, CidMonoScript, 0xffff, null) ?? throw new Exception("no MonoScript type in .sharedAssets");
                si.SetNewData(ms);
                sharedInst.file.Metadata.AddAssetInfo(si);
                counts["MonoScript"] = counts.GetValueOrDefault("MonoScript") + 1;
                scriptFile = shaderFileId;
            }
            else id = Add(CidMonoScript, ms);

            var meta = inst.file.Metadata;
            ushort index = (ushort)meta.ScriptTypes.Count;
            meta.ScriptTypes.Add(new AssetPPtr(scriptFile, id));
            var tt = TemplateFieldToTypeTree.Convert(layout, CidMonoBehaviour, index);
            meta.TypeTreeTypes.Add(tt);
            return scripts[key] = (id, index);
        }

        // Rewrites every PPtr below `f` (except m_Script / m_GameObject, set by the caller).
        void Remap(Source s, AssetsFileInstance file, AssetTypeValueField f, string path)
        {
            foreach (var c in f.Children)
            {
                if (c.TypeName.StartsWith("PPtr<", StringComparison.Ordinal))
                {
                    if (path == "" && (c.FieldName == "m_Script" || c.FieldName == "m_GameObject")) continue;
                    long id = Target(s, file, c, $"{path}{c.FieldName}");
                    Ptr(c, id);
                }
                else if (c.Children.Count > 0) Remap(s, file, c, $"{path}{c.FieldName}.");
            }
        }

        long Target(Source s, AssetsFileInstance file, AssetTypeValueField pptr, string where)
        {
            if (pptr["m_PathID"].AsLong == 0) return 0;
            var e = s.Get(file, pptr);
            if (e.info == null) { skipped.Add($"{where}: unresolved reference"); return 0; }
            if (map.TryGetValue((e.file.path, e.info.PathId), out long id)) return id;
            int cid = e.info.TypeId;
            switch (cid)
            {
                case CidMesh: return ConvertMeshRef(s, file, pptr);
                case CidMaterial: return ConvertMaterial(s, file, pptr);
                case CidTexture2D: return ConvertTexture(s, file, pptr);
                case CidMonoBehaviour:
                case < 0:
                    var mb = am.GetBaseField(e.file, e.info, AssetReadFlags.SkipMonoBehaviourFields);
                    if (mb["m_GameObject"]["m_PathID"].AsLong == 0) return QueueBehaviour(e.file, e.info, 0);   // a data asset
                    skipped.Add($"{where}: component outside the tree");
                    return 0;
                default:
                    skipped.Add($"{where}: {((AssetClassID)cid)} not converted");
                    return 0;
            }
        }
    }
}
