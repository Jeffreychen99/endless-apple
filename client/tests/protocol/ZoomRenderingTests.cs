using Endless.Apple.World;
using Endless.Apple.Protocol;
using System.Diagnostics;
internal static class ZoomRenderingTests
{
    public static int Run(string root)
    {
        var map=WorldMap.Load(File.ReadAllBytes(Path.Combine(root,"data/maps/00392.emf")));
        var actor=new WorldActor(42,"Fixture",38,38,0,0,0,1,0,100,100,new int[9]);
        foreach(var zoom in new[]{1.0,.5,.25})foreach(var legacyBudget in new[]{true,false})
        {
            var width=legacyBudget?(int)(320/Math.Max(.5,zoom)):WorldRasterBudget.Width(zoom);var height=(int)(width*1.25);var scale=zoom*width/320;
            var art=new WorldArtwork(root);var renderer=new WorldFrameRenderer(root,art);var target=new Raster(width,height,new byte[width*height*4]);var picking=new WorldPicking();
            var times=new List<double>();WorldRenderTimings timing=default;
            for(var i=0;i<12;i++)
            {
                var input=new WorldFrameInput(map,1,0,width,height,scale,[actor],[],[],new HashSet<(int,int)>(),null,[],[],[],42,true,null,(38+i*.05,38.0),null,false,0)
                {EntityCoverage=new(38,38,18),PresentationMilliseconds=1000};
                var start=Stopwatch.GetTimestamp();var output=renderer.Render(input,target,picking,0,true);
                if(i>=4)times.Add(Stopwatch.GetElapsedTime(start).TotalMilliseconds);timing=output.Timings??default;
            }
            times.Sort();Console.WriteLine($"Atlantis zoom {zoom} legacy-buffer {legacyBudget}: median {times[4]:F2}ms; stages {timing}; map {map.Width}x{map.Height}");
        }
        foreach(var zoom in new[]{.25,.5,1.0,2.5})
        {
            var width=WorldRasterBudget.Width(zoom);
            if(width>640 || zoom<=.5 && width!=640)throw new Exception("Zoom-out detail must retain the bounded640px raster");
            var oldWidth=(int)(320/Math.Max(.5,zoom));
            var before=WorldView.TileAt(new WorldCamera(38,38,oldWidth,oldWidth*5/4),zoom*oldWidth/320,oldWidth*.8,oldWidth*5/4*.2);
            var after=WorldView.TileAt(new WorldCamera(38,38,width,width*5/4),zoom*width/320,width*.8,width*5/4*.2);
            if(Math.Abs(before.X-after.X)>1e-9 || Math.Abs(before.Y-after.Y)>1e-9)throw new Exception("Raster budget changed camera framing");
        }
        return 5;
    }
}
