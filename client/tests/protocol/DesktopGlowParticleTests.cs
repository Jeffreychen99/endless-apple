using System.Security.Cryptography;
using System.Text.Json;
using Endless.Apple.World;
internal static class DesktopGlowParticleTests
{
    internal static int Run()
    {
        using var stream=typeof(DesktopGlowParticleTests).Assembly.GetManifestResourceStream("DesktopParticleReference")!;
        using var document=JsonDocument.Parse(stream);
        var vectors=document.RootElement.EnumerateArray().ToDictionary(r=>(r.GetProperty("kind").GetInt32(),r.GetProperty("size").GetInt32(),r.GetProperty("frame").GetInt32()),r=>r.GetProperty("sha256").GetString());
        var checks=0;
        foreach(var kind in new[]{14,19,20,21})foreach(var size in new[]{10,55})
        {
            var diameter=DesktopEffectEmission.Diameter(size);var basis=Enumerable.Range(0,diameter*diameter).Select(i=>(byte)(i*13+7)).ToArray();
            var alpha=new byte[basis.Length];var repeated=new byte[basis.Length];
            var state=new DesktopGlowParticles(kind,size,0x1234567800000007);
            for(var frame=0;frame<32;frame++)
            {
                basis.CopyTo(alpha,0);var random=new DesktopEffectRandom(((ulong)(frame+1)<<32)|17);
                state.Apply(diameter,alpha,frame*100,frame%2==0,ref random);
                if(vectors.TryGetValue((kind,size,frame),out var expected))
                {
                    if(!string.Equals(Convert.ToHexString(SHA256.HashData(alpha)),expected,StringComparison.OrdinalIgnoreCase))throw new Exception($"Native particle reference differs: {kind}/{size}/{frame}");checks++;
                }
                basis.CopyTo(repeated,0);random=new DesktopEffectRandom(999);
                state.Apply(diameter,repeated,frame*100+16,frame%2==0,ref random);
                if(!alpha.AsSpan().SequenceEqual(repeated))throw new Exception("High display FPS advanced particle counters or changed their render random state.");checks++;
            }
            state.Reset();basis.CopyTo(alpha,0);var first=new DesktopEffectRandom((1UL<<32)|17);state.Apply(diameter,alpha,0,true,ref first);
            if(!string.Equals(Convert.ToHexString(SHA256.HashData(alpha)),vectors[(kind,size,0)],StringComparison.OrdinalIgnoreCase))throw new Exception("Particle map re-entry lost its initial state.");checks++;
            var before=GC.GetAllocatedBytesForCurrentThread();
            for(var i=1;i<=1000;i++){basis.CopyTo(alpha,0);var random=new DesktopEffectRandom(((ulong)(i+1)<<32)|17);state.Apply(diameter,alpha,i*100,i%2==0,ref random);}
            if(GC.GetAllocatedBytesForCurrentThread()!=before)throw new Exception("Native particle state allocates after preparation.");checks++;
        }
        return checks;
    }
}
