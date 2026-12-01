using System.Runtime.InteropServices;
namespace Singularity.NativeGpuVideo;
internal static class StarSmoke
{
    internal static int Run(string root)
    {
        const int w=1920,h=1080;
        var raster=new NativeStarRaster(w,h);
        var pixels=new uint[w*h];
        var configs=new[]{(752.64,false,0d,1d,false),(752.64,true,0d,1d,true),(700d,false,.32,1.3,true)};
        for(int i=0;i<configs.Length;i++){
            var (disk,top,rot,span,motion)=configs[i];
            raster.Draw(pixels,10000,disk,top,rot,span,true,motion);
            var expected=File.ReadAllBytes(Path.Combine(root,i+".rgba"));
            var actual=MemoryMarshal.AsBytes(pixels.AsSpan());
            int differences=0,lit=0,alphaError=0;
            for(int j=0;j<actual.Length;j+=4){if(!actual.Slice(j,4).SequenceEqual(expected.AsSpan(j,4)))differences++;if(expected[j+3]>0)lit++;alphaError=Math.Max(alphaError,Math.Abs(actual[j+3]-expected[j+3]));}
            Console.WriteLine($"Star case {i}: mismatched pixels={differences}, reference lit={lit}, max alpha error={alphaError}");
            if(differences>10||alphaError>5)throw new InvalidOperationException("Native starfield differs from reference beyond floating-point tolerance.");
        }
        var a=new uint[w*h];raster.Draw(a,10000,752.64,false,0,1,true,true,true,0);
        raster.Draw(pixels,10000,752.64,false,0,1,true,true,true,35);
        if(a.AsSpan().SequenceEqual(pixels))throw new InvalidOperationException("Orbit stars did not move.");
        Console.WriteLine("PASS: lensed starfield compared with JavaScript reference and moving-star region animates.");
        return 0;
    }
}