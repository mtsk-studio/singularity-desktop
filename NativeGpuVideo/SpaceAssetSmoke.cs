using System.Runtime.InteropServices;
namespace Singularity.NativeGpuVideo;
internal static class SpaceAssetSmoke
{
    internal static int Run(string root)
    {
        var assets=NativeSpaceAssets.Rocks().Append(NativeSpaceAssets.Nebula()).ToArray();
        if(assets.Length!=17||assets.Take(16).Any(a=>a.Length!=128*128)||assets[16].Length!=384*216)throw new InvalidOperationException("Incorrect asset dimensions");
        long differences=0;int worst=0;
        for(int i=0;i<assets.Length;i++){
            var reference=File.ReadAllBytes(Path.Combine(root,i+".rgba"));
            var native=MemoryMarshal.AsBytes(assets[i].AsSpan());
            if(native.Length!=reference.Length)throw new InvalidOperationException("Incorrect asset length");
            for(int j=0;j<native.Length;j++){int error=Math.Abs(native[j]-reference[j]);if(error!=0)differences++;worst=Math.Max(worst,error);}
        }
        Console.WriteLine($"Rock/nebula reference mismatched bytes: {differences}; maximum channel delta: {worst}");
        if(worst>1||differences>1000)throw new InvalidOperationException("Native asset mismatch");
        return 0;
    }
}