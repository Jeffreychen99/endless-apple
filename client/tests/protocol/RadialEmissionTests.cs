using Endless.Apple.World;
using System.Diagnostics;
internal static class RadialEmissionTests
{
    internal static int Run()
    {
        int checks=0;
        foreach(var size in new[]{1,4,10,11,12,15,25,50,255})
        foreach(var position in new[]{(-10,-20),(120,90),(239,179)})
        foreach(var scale in new[]{.5,1.0,1.3})
        foreach(var time in new[]{0L,100L,99999L})
        {
            var actual=Create();var expected=Create();var e=new EffectEmission(size,40,10);
            e.Draw(actual,position.Item1,position.Item2,scale,time);Reference(expected,e,position.Item1,position.Item2,scale,time);
            if(!actual.Rgba.AsSpan().SequenceEqual(expected.Rgba))throw new Exception($"Emission cache changed pixels: {size},{position},{scale},{time}");
            checks++;
        }
        var before=new List<double>();var after=new List<double>();var raster=Create();var emission=new EffectEmission(50,40,10);
        for(var i=0;i<82;i++)
        {
            void Sample(bool cached)
            {
                var timer=Stopwatch.StartNew();
                if(cached)emission.Draw(raster,120,90,1,0);else Reference(raster,emission,120,90,1,0);
                timer.Stop();if(i>=2)(cached?after:before).Add(timer.Elapsed.TotalMilliseconds);
            }
            Sample(i%2==0);Sample(i%2!=0);
        }
        before.Sort();after.Sort();Console.WriteLine($"Emission cache: {checks} full images equal; median {before[40]:F4}→{after[40]:F4}ms.");
        return checks;
    }
    private static Raster Create()=>new(240,180,Enumerable.Repeat((byte)40,240*180*4).ToArray());
    // The previous rendering path, retained independently as a pixel oracle.
    private static void Reference(Raster target,EffectEmission e,int x,int y,double scale,long now)
    {
        var diameter=e.Size<=10?e.Size*10:(e.Size*150-1500)/40+100;diameter=Math.Clamp(diameter,1,250);
        var radius=diameter/2.0;var cx=target.Width/2.0+(x+6-target.Width/2.0)*scale;var cy=target.Height/2.0+(y+8-target.Height/2.0)*scale;
        var sample=unchecked((uint)(now/100)*0x9e3779b9u);sample^=sample>>16;
        var strength=Math.Clamp(e.Strength+(int)(sample%10),0,100)*255/100.0;
        for(var py=Math.Max(0,(int)Math.Floor(cy-radius*scale));py<Math.Min(target.Height,(int)Math.Ceiling(cy+radius*scale));py++)
        for(var px=Math.Max(0,(int)Math.Floor(cx-radius*scale));px<Math.Min(target.Width,(int)Math.Ceiling(cx+radius*scale));px++)
        {
            var dx=(px-cx)/scale;var dy=(py-cy)/scale;var amount=(int)Math.Round(Math.Max(0,1-Math.Sqrt(dx*dx+dy*dy)/radius)*strength);
            if(amount<=0)continue;var at=(py*target.Width+px)*4;
            target.Rgba[at]=(byte)(target.Rgba[at]+((0-target.Rgba[at])*amount>>8));
            target.Rgba[at+1]=(byte)(target.Rgba[at+1]+((0-target.Rgba[at+1])*amount>>8));
            target.Rgba[at+2]=(byte)(target.Rgba[at+2]+((255-target.Rgba[at+2])*amount>>8));
        }
    }
}
