// OriPort HybridCLR spike. GPL-3.0-or-later. What the running game holds in memory, by kind and format (an estimate
// from sizes and formats: the release player does not report exact GPU sizes).
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Profiling;

public static class MemoryReport
{
    static float Mb(double b) => (float)(b / 1048576.0);

    static double TexBytes(Texture t)
    {
        double bytes = GraphicsFormatUtility.ComputeMipmapSize(t.width, t.height, t.graphicsFormat);
        if (t.mipmapCount > 1) bytes *= 4.0 / 3.0;
        return bytes;
    }

    public static List<string> Lines()
    {
        var o = new List<string>();
        var tex = Resources.FindObjectsOfTypeAll<Texture2D>();
        o.Add($"memory: Unity allocated {Mb(Profiler.GetTotalAllocatedMemoryLong()):0} MB, reserved {Mb(Profiler.GetTotalReservedMemoryLong()):0} MB; C# heap {Mb(Profiler.GetMonoUsedSizeLong()):0} of {Mb(Profiler.GetMonoHeapSizeLong()):0} MB");
        foreach (var g in tex.GroupBy(t => (t.format, t.graphicsFormat, t.isReadable, SystemInfo.SupportsTextureFormat(t.format))).OrderByDescending(g => g.Sum(TexBytes)).Take(10))
            o.Add($"  textures {g.Key.Item1} ({g.Key.Item2}){(g.Key.Item3 ? " +CPU copy" : "")}{(g.Key.Item4 ? "" : " NOT SUPPORTED BY GPU")}: {g.Count()}, {Mb(g.Sum(TexBytes)):0} MB");
        o.Add("  biggest textures: " + string.Join(", ", tex.OrderByDescending(TexBytes).Take(12).Select(t => $"{t.name} {t.width}x{t.height} {t.format}")));
        var dup = tex.Where(t => t.name.Length > 0 && t.width >= 256).GroupBy(t => (t.name, t.width, t.height)).Where(g => g.Count() > 1).ToList();
        o.Add($"  same name and size loaded twice: {dup.Sum(g => g.Count() - 1)} textures, {Mb(dup.Sum(g => g.Skip(1).Sum(TexBytes))):0} MB");
        double R(RenderTexture r) => (double)r.width * r.height * Mathf.Max(1, r.antiAliasing) * ((r.format == RenderTextureFormat.ARGBHalf || r.format == RenderTextureFormat.DefaultHDR ? 8 : 4) + r.depth / 8);
        var rts = Resources.FindObjectsOfTypeAll<RenderTexture>().Where(r => r.IsCreated()).ToList();
        o.Add($"  render textures: {rts.Count}, {Mb(rts.Sum(R)):0} MB: " + string.Join(", ", rts.OrderByDescending(R).Take(10).Select(r => $"{r.name} {r.width}x{r.height} {r.format} d{r.depth} aa{r.antiAliasing}")));
        var ms = Resources.FindObjectsOfTypeAll<Mesh>();
        o.Add($"  meshes: {ms.Length}, {ms.Sum(m => (long)m.vertexCount) / 1000} thousand vertices, {ms.Count(m => m.isReadable)} with a CPU copy");
        var clips = Resources.FindObjectsOfTypeAll<AudioClip>();
        foreach (var g in clips.GroupBy(c => (c.loadType, c.loadState)).OrderByDescending(g => g.Count()))
            o.Add($"  audio {g.Key.Item1}, {g.Key.Item2}: {g.Count()} clips, {Mb(g.Sum(c => (double)c.samples * c.channels * 2)):0} MB if unpacked");
        o.Add($"  materials {Resources.FindObjectsOfTypeAll<Material>().Length}, shaders {Resources.FindObjectsOfTypeAll<Shader>().Length}, game objects {Resources.FindObjectsOfTypeAll<GameObject>().Length}");
        return o;
    }
}
