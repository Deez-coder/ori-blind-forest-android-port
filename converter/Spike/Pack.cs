// OriPort converter spike (D15): LZ4-compresses a written bundle (chunk-based, like Unity's ChunkBasedCompression:
// loads fast and in parts). GPL-3.0-or-later.
using AssetsTools.NET;
using AssetsTools.NET.Extra;

static partial class Program
{
    // usage: spike pack <bundle> <out>
    static int Pack(string input, string output)
    {
        var am = new AssetsManager();
        var bun = am.LoadBundleFile(input, true);
        using (var w = new AssetsFileWriter(output)) bun.file.Pack(w, AssetBundleCompressionType.LZ4);
        Console.WriteLine($"packed {input} -> {output}: {new FileInfo(input).Length / 1048576} MB -> {new FileInfo(output).Length / 1048576} MB");
        return 0;
    }
}
