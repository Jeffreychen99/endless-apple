using Endless.Apple.World;
using System.Diagnostics;

internal static class DesktopAmbientLightTests
{
    internal static int Run()
    {
        const int width=620,height=300;var checks=0;
        foreach(var radius in new[]{0,1,10,24,36,100,170,220,250,255})
        foreach(var center in new[]{(310,150),(0,0),(619,299),(-40,-20),(660,330)})
        foreach(var alternate in new[]{false,true})
        foreach(var levels in new[]{(220,80,50),(40,180,255),(250,200,255),(255,255,100)})
        {
            var actual=Enumerable.Repeat((byte)levels.Item2,width*height).ToArray();var expected=(byte[])actual.Clone();
            DesktopAmbientLightField.Apply(actual,width,height,center.Item1,center.Item2,radius,levels.Item3,levels.Item1,levels.Item2,alternate);
            Reference(expected,width,height,center.Item1,center.Item2,radius,levels.Item3,levels.Item1,levels.Item2,alternate);
            if(!actual.AsSpan().SequenceEqual(expected))throw new Exception($"Ambient mask differs: radius{radius}, center{center}, alternate{alternate}, levels{levels}");
            checks++;
        }
        foreach(var scale in new[]{.25,.75,1.5,2.5})
        foreach(var radius in new[]{0,1,36,100,250,255})
        foreach(var center in new[]{(37,29),(0,0),(-20,-10),(84,65)})
        foreach(var alternate in new[]{false,true})
        {
            const int w=79,h=61;var actual=Enumerable.Repeat((byte)80,w*h).ToArray();
            var expected=(byte[])actual.Clone();
            DesktopAmbientLightField.Apply(actual,w,h,center.Item1,center.Item2,radius,50,220,80,alternate,scale);
            ScaledReference(expected,w,h,center.Item1,center.Item2,radius,50,220,80,alternate,scale);
            if(!actual.AsSpan().SequenceEqual(expected))throw new Exception($"Scaled ambient field differs: {scale}, radius{radius}, {center}, {alternate}");
            checks++;
        }
        var hot=new byte[79*61];
        DesktopAmbientLightField.Apply(hot,79,61,37,29,100,50,220,80,false,.75);
        var allocated=GC.GetAllocatedBytesForCurrentThread();
        for(var i=0;i<1000;i++)DesktopAmbientLightField.Apply(hot,79,61,37,29,100,50,220,80,false,.75);
        if(GC.GetAllocatedBytesForCurrentThread()!=allocated)throw new Exception("Scaled ambient field allocates after mask preparation.");
        checks++;
        var slow=new List<double>();var fast=new List<double>();var field=new byte[width*height];
        for(var i=0;i<42;i++)
        {
            void Sample(bool optimized)
            {
                field.AsSpan().Fill(80);var timer=Stopwatch.StartNew();
                for(var j=0;j<8;j++)
                    if(optimized)DesktopAmbientLightField.Apply(field,width,height,80+j*65,150,100,50,220,80,false);
                    else Reference(field,width,height,80+j*65,150,100,50,220,80,false);
                timer.Stop();if(i>=2)(optimized?fast:slow).Add(timer.Elapsed.TotalMilliseconds);
            }
            Sample(i%2==0);Sample(i%2!=0);
        }
        slow.Sort();fast.Sort();
        Console.WriteLine($"Official ambient kernel: {checks} exact fields; eight-emitter median reference{slow[20]:F3}ms, cached runs{fast[20]:F3}ms.");
        return checks;
    }

    // Independently inverse-project each destination sample into the original
    // native integer ellipse; no cached runs or projected row bounds are used.
    private static void ScaledReference(byte[] field,int width,int height,int cx,int cy,int radius,
        int strength,int bright,int ambient,bool alternate,double scale)
    {
        radius=Math.Min(radius,250)+(alternate?1:0);var half=radius/2;var inset=half-18;
        var amount=unchecked((byte)(int)(strength*(double)(float)((bright-ambient)*.01)));
        var high=unchecked((byte)(ambient+amount));var low=unchecked((byte)(ambient+(amount>>1)));
        var originX=width/2.0+(cx-width/2.0)*scale;var originY=height/2.0+(cy-height/2.0)*scale;
        for(var y=0;y<height;y++)for(var x=0;x<width;x++)
        {
            var dx=(int)Math.Floor((x+.5-originX)/scale);
            var dy=(int)Math.Floor((y+.5-originY)/scale);
            bool Inside(int row)=>Math.Abs(dx)<=radius && Math.Abs(row)<=half &&
                unchecked(dx*dx*half*half+row*row*radius*radius)<=unchecked(half*half*radius*radius);
            if(Inside(dy) && unchecked(dx*dx*inset*inset+dy*dy*radius*radius)<=unchecked(inset*inset*(radius-24)*(radius-24)))
                field[y*width+x]=Math.Max(field[y*width+x],high);
            dy-=7;
            if(y+.5-7*scale>=0 && y+.5-7*scale<height && Inside(dy))field[y*width+x]=Math.Max(field[y*width+x],low);
        }
    }

    // Literal original integer loop, deliberately independent of run construction.
    private static void Reference(byte[] field,int width,int height,int cx,int cy,int radius,int strength,int bright,int ambient,bool alternate)
    {
        if(ambient==255)return;
        radius=Math.Min(radius,250);if(alternate)radius++;
        var half=radius/2;var inset=half-18;
        var amount=unchecked((byte)(int)(strength*(double)(float)((bright-ambient)*.01)));
        var high=unchecked((byte)(ambient+amount));var low=unchecked((byte)(ambient+(amount>>1)));
        for(var dy=-half;dy<=half;dy++)for(var dx=-radius;dx<=radius;dx++)
        {
            if(unchecked(dx*dx*half*half+dy*dy*radius*radius)>unchecked(half*half*radius*radius))continue;
            int x=cx+dx,y=cy+dy;
            if(x<0 || x>=width || y<0 || y>=height)continue;
            if(unchecked(dx*dx*inset*inset+dy*dy*radius*radius)<=unchecked(inset*inset*(radius-24)*(radius-24)))
                field[y*width+x]=Math.Max(field[y*width+x],high);
            if(y+7<height)field[(y+7)*width+x]=Math.Max(field[(y+7)*width+x],low);
        }
    }
}
