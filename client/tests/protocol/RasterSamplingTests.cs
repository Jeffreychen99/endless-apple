using Endless.Apple.World;

internal static class RasterSamplingTests
{
    public static int Run()
    {
        var random=new Random(2197);var checks=0;
        foreach(var scale in new[]{.125,.25,.5,.7,1.25,2.5,4.0})
        foreach(var flip in new[]{false,true})
        foreach(var blend in new[]{0,1,2,3,4,5})
        foreach(var picking in new[]{false,true})
        {
            var width=scale==4?640:137;const int height=193;
            var source=new byte[128*64*4];random.NextBytes(source);
            for(var i=0;i<source.Length;i+=28)source[i+3]=0;
            var sprite=new Raster(128,64,source);var a=new byte[width*height*4];random.NextBytes(a);var b=(byte[])a.Clone();
            var left=random.Next(-80,width+20);var top=random.Next(-50,height+20);
            var ap=picking?new WorldPicking():null;var bp=picking?new WorldPicking():null;ap?.Reset(width,height);bp?.Reset(width,height);
            var opacity=blend%2==0?255:117;int? key=picking && blend%3==0?17:null;
            RasterBlitter.Blit(a,width,height,sprite,left,top,100,51,7,3,flip,key,opacity,ap,42,scale,blend);
            ReferenceRasterBlitter.Blit(b,width,height,sprite,left,top,100,51,7,3,flip,key,opacity,bp,42,scale,blend);
            if(!a.AsSpan().SequenceEqual(b))throw new Exception($"Scaled sampling changed pixels: {scale}/{flip}/{blend}");checks++;
            for(var y=0;y<height;y++)for(var x=0;x<width;x++)
                if(ap?.ActorAt(x,y)!=bp?.ActorAt(x,y))throw new Exception("Scaled sampling changed picking");
            checks++;
        }
        return checks;
    }
}
