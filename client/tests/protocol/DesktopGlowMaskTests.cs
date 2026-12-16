using Endless.Apple.World;
using System.Security.Cryptography;
using System.Text.Json;

internal static class DesktopGlowMaskTests
{
    public static int Run()
    {
        var count=0;
        using var stream=typeof(DesktopGlowMaskTests).Assembly.GetManifestResourceStream("DesktopGlowReference")!;
        using var vectors=JsonDocument.Parse(stream);
        var hashes=vectors.RootElement.EnumerateArray().ToDictionary(
            row=>(row.GetProperty("diameter").GetInt32(),row.GetProperty("strength").GetInt32()),row=>row.GetProperty("sha256").GetString());
        foreach(var diameter in new[]{0,1,2,3,10,11,80,125,170,220,250,300})
        foreach(var strength in new byte[]{0,1,39,50,99,100,101,200,255})
        {
            var mask=DesktopGlowMask.Get(diameter,strength);var size=Math.Min(250,diameter);var radius=size/2;
            var expected=mask.Alpha.ToArray();
            if(!string.Equals(Convert.ToHexString(SHA256.HashData(expected)),hashes[(diameter,strength)],StringComparison.OrdinalIgnoreCase))
                throw new Exception($"Glow gradient differs from independent x87 reference at {diameter}/{strength}");
            foreach(var origin in new[]{(-80,-20),(0,0),(13,8),(30,25),(100,100)})
            {
                var pixels=Enumerable.Range(0,31*29*4).Select(i=>(byte)(i*17)).ToArray();
                var wanted=(byte[])pixels.Clone();
                for(var y=0;y<29;y++)for(var x=0;x<31;x++)
                {
                    var sx=x-origin.Item1;var sy=y-origin.Item2;
                    if(sx<0 || sy<0 || sx>=size || sy>=size)continue;
                    var alpha=expected[sy*size+sx];if(alpha is 0 or 255)continue;
                    var colors=new[]{231,7,99};
                    for(var channel=0;channel<3;channel++)
                    {
                        var index=(y*31+x)*4+channel;
                        wanted[index]=(byte)(wanted[index]+(int)Math.Floor((colors[channel]-wanted[index])*alpha/256.0));
                    }
                }
                mask.Blend(new(31,29,pixels),origin.Item1,origin.Item2,231,7,99);
                if(!pixels.AsSpan().SequenceEqual(wanted))throw new Exception("Glow clipping, color blend or alpha preservation differs");
                count++;
            }
            count++;
        }
        var cached=DesktopGlowMask.Get(80,50);var bytes=GC.GetAllocatedBytesForCurrentThread();
        for(var i=0;i<10000;i++)if(!ReferenceEquals(cached,DesktopGlowMask.Get(80,50)))throw new Exception("Cached glow replaced");
        if(GC.GetAllocatedBytesForCurrentThread()!=bytes)throw new Exception("Cached glow lookup allocated");
        return count+1;
    }
}
