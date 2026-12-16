using Endless.Apple.World;
internal static class TerrainViewportTests
{
    public static int Run()
    {
        var checks=0;void Check(bool ok,string why){if(!ok)throw new Exception("Terrain viewport: "+why);checks++;}
        // Independent brute-force screen rectangles establish every potentially
        // visible floor tile. The optimized traversal must include all of them.
        foreach(var (width,height) in new[]{(1,1),(320,396),(390,700),(2048,1536)})
        foreach(var scale in new[]{.03,.25,.5,1,2.5,4})
        foreach(var (cx,cy) in new[]{(0.0,0.0),(124.25,124.75),(249.0,249.0),(-500.0,0.0),(125.0,1000.0)})
        {
            var window=TerrainWindow.For(250,250,cx,cy,width,height,scale);
            var complete=true;
            for(var y=0;y<250 && complete;y++)for(var x=0;x<250;x++)
            {
                var px=(int)(width/2.0+((x-cx)-(y-cy))*32)-32;
                var py=(int)(height/2.0+((x-cx)+(y-cy))*16)-16;
                var left=width/2.0+(px-width/2.0)*scale;
                var top=height/2.0+(py-height/2.0)*scale;
                if(left+64*scale<=0 || top+32*scale<=0 || left>=width || top>=height)continue;
                if(window.Empty || x<window.MinX || x>window.MaxX || y<window.MinY || y>window.MaxY){complete=false;break;}
            }
            Check(complete,"visible floor coverage across zoom, edges, off-map and fractional cameras");
        }
        var compact=TerrainWindow.For(250,250,125,125,390,480,1);
        Check((compact.MaxX-compact.MinX+1)*(compact.MaxY-compact.MinY+1)<1000,"normal viewport visits less than one thousand tiles of a62500-tile map");
        Check(TerrainWindow.For(9,9,-1000,-1000,390,480,1).Empty,"far outside camera produces bounded empty window");
        Check(TerrainWindow.For(0,0,0,0,390,480,1).Empty,"empty map window");
        foreach(var scale in new[]{0.0,-1,double.NaN,double.PositiveInfinity})
            Check(TerrainWindow.For(9,9,4,4,390,480,scale)==new TerrainWindow(0,0,8,8),"invalid scale falls back conservatively without integer overflow");
        return checks;
    }
}
