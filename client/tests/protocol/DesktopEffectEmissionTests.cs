using Endless.Apple.World;
internal static class DesktopEffectEmissionTests
{
    internal static int Run()
    {
        var checks=0;void Check(bool value,string why){if(!value)throw new Exception(why);checks++;}
        foreach(var (size,quality,expected) in new[]{(0,3,0),(1,3,10),(11,3,103),(50,3,220),(50,2,170),(50,4,250),(256,3,0),(257,3,10)})
            Check(DesktopEffectEmission.Diameter(size,quality)==expected,"original diameter mapping and quality cap");
        Check(DesktopEffectEmission.Strength(100,9,1,true)==88,"default quality applies stored float0.8 then truncates");
        Check(DesktopEffectEmission.Strength(250,9,1,true)==4 && DesktopEffectEmission.Strength(250,9,1,true,4)==5,"byte overflow precedes quality adjustment");
        var actual=new Raster(120,100,Enumerable.Range(0,120*100*4).Select(i=>(byte)(i*13)).ToArray());
        var expectedImage=new Raster(120,100,(byte[])actual.Rgba.Clone());
        new EffectEmission(11,37,0).DrawDesktop(actual,60,50,1,0,0,false);
        DesktopGlowMask.Get(103,29).Blend(expectedImage,15,7,255,255,255);
        Check(actual.Rgba.AsSpan().SequenceEqual(expectedImage.Rgba),"attached field uses the recovered kernel, anchor and quality operands");
        foreach(var diameter in new[]{0,3,80,220})foreach(var strength in new byte[]{50,200})foreach(var scale in new[]{.25,.75,1.5,2.5})
        foreach(var origin in new[]{(-10,-4),(4,8),(100,100)})
        {
            const int w=31,h=29;var pixels=Enumerable.Range(0,w*h*4).Select(i=>(byte)(i*17)).ToArray();var expected=(byte[])pixels.Clone();
            var mask=DesktopGlowMask.Get(diameter,strength);var alpha=mask.Alpha.Span;
            var left=w/2.0+(origin.Item1-w/2.0)*scale;var top=h/2.0+(origin.Item2-h/2.0)*scale;
            for(var y=0;y<h;y++)for(var x=0;x<w;x++)
            {
                var sx=(int)Math.Floor((x+.5-left)/scale);var sy=(int)Math.Floor((y+.5-top)/scale);
                if(sx<0 || sy<0 || sx>=diameter || sy>=diameter)continue;
                var amount=alpha[sy*diameter+sx];if(amount is 0 or 255)continue;
                for(var c=0;c<3;c++)
                {
                    var value=c==0?231:c==1?7:99;var i=(y*w+x)*4+c;
                    expected[i]=(byte)(expected[i]+(int)Math.Floor((value-expected[i])*amount/256.0));
                }
            }
            mask.Blend(new(w,h,pixels),origin.Item1,origin.Item2,231,7,99,scale);
            Check(pixels.AsSpan().SequenceEqual(expected),"zoom sampling preserves glow clipping, color and destination alpha");
        }
        var outside=new EffectEmission(29,62,0);var beforeOutside=GC.GetAllocatedBytesForCurrentThread();
        outside.DrawDesktop(actual,1000,1000,1,0,0,false);
        Check(GC.GetAllocatedBytesForCurrentThread()==beforeOutside,"offscreen glow does not prepare a cold mask");
        var partial=new Raster(120,100,new byte[120*100*4]);var partialExpected=new Raster(120,100,new byte[120*100*4]);
        outside.DrawDesktop(partial,-10,50,1,0,0,false);
        DesktopGlowMask.Get(171,49).Blend(partialExpected,-89,-27,255,255,255);
        Check(partial.Rgba.AsSpan().SequenceEqual(partialExpected.Rgba) && partial.Rgba.Any(static b=>b!=0),"partial offscreen glow preserves its visible edge");
        var hot=new EffectEmission(11,37,0);hot.DrawDesktop(actual,60,50,1,0,0,false);
        var allocated=GC.GetAllocatedBytesForCurrentThread();
        for(var i=0;i<1000;i++)hot.DrawDesktop(actual,60,50,1,0,0,false);
        Check(GC.GetAllocatedBytesForCurrentThread()==allocated,"native attached glow draws allocate nothing after mask preparation");
        return checks;
    }
}
