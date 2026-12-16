using Endless.Apple.World;
using System.Diagnostics;
internal static class DesktopAmbientCorpusTests
{
    internal static int Run(string root)
    {
        var art=new WorldArtwork(root){DesktopEnvironmentEffects=true};
        var target=new Raster(240,180,new byte[240*180*4]);var maps=0;var emitters=0;var timer=Stopwatch.StartNew();
        foreach(var path in Directory.EnumerateFiles(Path.Combine(root,"data/maps"),"*.emf"))
        {
            var map=WorldMap.Load(File.ReadAllBytes(path));
            var focus=map.AmbientEffects.FirstOrDefault(e=>e.Kind is >=10 and <=21);
            var camera=new WorldCamera(focus.Kind!=0?focus.X:(map.Width-1)/2.0,focus.Kind!=0?focus.Y:(map.Height-1)/2.0,240,180);
            var image=SceneCompositor.Render(map,root,camera:camera,artwork:art,scale:.75,target:target,presentationMilliseconds:maps*100);
            for(var i=3;i<image.Rgba.Length;i+=4)if(image.Rgba[i]!=255)throw new Exception("Native environment composition lost opaque frame alpha in "+path);
            maps++;emitters+=map.AmbientEffects.Count;
        }
        if(maps!=470 || emitters!=9574)throw new Exception("Native map emitter corpus changed.");
        Console.WriteLine($"Native environment sweep: {maps} original maps, {emitters} decoded emitters; {timer.Elapsed.TotalSeconds:F2}s. No network.");
        return maps;
    }
}
