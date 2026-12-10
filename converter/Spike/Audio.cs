// OriPort converter spike (D15), step 5d: audio clips. GPL-3.0-or-later.
//
// Ori's clips are FSB5 banks (Vorbis) in `*.resource` files next to the assets files; Unity 2022 plays the same format,
// so the bytes are copied as they are into a `<CAB>.resource` file inside the bundle.
using AssetsTools.NET;
using AssetsTools.NET.Extra;

static partial class Program
{
    const int CidAudioClip = 83;

    sealed partial class BundleWriter
    {
        Stream? audioData;              // the bundle's .resource file

        Ref AudioAsset(Source s, AssetExternal e)
        {
            var key = (e.file.path, e.info.PathId);
            if (map.TryGetValue(key, out var r)) return r;
            if (cabName == null) { skipped.Add("x: AudioClip outside a shared file"); return Ref.Null; }
            var src = e.baseField; var res = src["m_Resource"];
            string file = Path.Combine(Path.GetDirectoryName(e.file.path)!, Path.GetFileName(res["m_Source"].AsString));
            long size = (long)res["m_Size"].AsULong, offset = (long)res["m_Offset"].AsULong;
            var bytes = new byte[size];
            if (Spool != null) { Spool.Source(file, LocalShared!); Spool.Breathe(size); }
            if (!File.Exists(file)) { skipped.Add($"x: AudioClip data file {Path.GetFileName(file)} missing"); return map[key] = Ref.Null; }
            using (var fs = File.OpenRead(file)) { fs.Position = offset; fs.ReadExactly(bytes); }
            if (size < 4 || bytes[0] != 'F' || bytes[1] != 'S' || bytes[2] != 'B' || bytes[3] != '5') { skipped.Add("x: AudioClip is not FSB5"); return map[key] = Ref.Null; }
            audioData ??= (Stream?)Spool?.Sound ?? new MemoryStream();
            while (audioData.Position % 32 != 0) audioData.WriteByte(0);
            var dst = Field(CidAudioClip);
            CopyByName(s, e.file, src, dst, assets, "AudioClip");
            dst["m_Resource"]["m_Source"].AsString = $"archive:/{cabName}/{cabName}.resource";
            dst["m_Resource"]["m_Offset"].AsULong = (ulong)audioData.Position;
            dst["m_Resource"]["m_Size"].AsULong = (ulong)size;
            if (Spool != null && Spool.Videos.Contains(dst["m_Name"].AsString)) dst["m_PreloadAudioData"].AsBool = false;   // see Slim.cs
            audioData.Write(bytes);
            r = Reserve(assets, e.file, e.info.PathId);
            Write(r, CidAudioClip, dst, countAs: $"AudioClip (compression {src["m_CompressionFormat"].AsInt}, load type {src["m_LoadType"].AsInt})");
            return map[key] = r;
        }
    }
}
