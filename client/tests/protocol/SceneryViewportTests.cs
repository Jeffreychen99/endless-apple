using System.Diagnostics;
using Endless.Apple.Protocol;
using Endless.Apple.World;

internal static class SceneryViewportTests
{
    public static int Run(string root)
    {
        var checks=0;
        foreach(var id in new[]{15,166,391,392})
        {
            var map=WorldMap.Load(File.ReadAllBytes(Path.Combine(root,$"data/maps/{id:D5}.emf")));
            var art=new WorldArtwork(root,new(_=>0)){DesktopLifeEffects=true};
            var expectedPicking=new WorldPicking();var actualPicking=new WorldPicking();
            var expected=new Raster(320,240,new byte[320*240*4]);var actual=new Raster(320,240,new byte[320*240*4]);
            var resources=map.Resources.ToDictionary(r=>r.Id,_=>1);
            foreach(var scale in new[]{.25,.5,1,2.5})foreach(var offset in new[]{0.0,.333,-.499})
            {
                var camera=new WorldCamera(map.Width*.5+offset,map.Height*.5-offset,320,240);
                WorldActor[] actors=[new(1,"Offline",map.Width/2,map.Height/2,0,0,0,1,0,100,100,new int[9])];
                Raster Render(bool indexed,Raster target,WorldPicking picking)
                {
                    art.SceneryIndexEnabled=indexed;
                    return WorldRenderer.Render(map,root,actors,camera,art,animationFrame:3,target:target,picking:picking,
                        resourceAmounts:resources,presentationMilliseconds:100000);
                }
                Render(false,expected,expectedPicking);Render(true,actual,actualPicking);
                if(!expected.Rgba.AsSpan().SequenceEqual(actual.Rgba))throw new Exception($"Scenery index pixels: map{id}, scale{scale}, offset{offset}");checks++;
                for(var y=0;y<240;y++)for(var x=0;x<320;x++)
                    if(expectedPicking.ActorAt(x,y)!=actualPicking.ActorAt(x,y) || expectedPicking.NpcAt(x,y)!=actualPicking.NpcAt(x,y) || expectedPicking.DoorAt(x,y)!=actualPicking.DoorAt(x,y) || expectedPicking.LockerAt(x,y)!=actualPicking.LockerAt(x,y) || expectedPicking.ObjectAt(x,y)!=actualPicking.ObjectAt(x,y))throw new Exception("Scenery index changed picking");
                checks++;
            }
            // Alternating paired samples share warm artwork and exclude preparation cost.
            var view=new WorldCamera(map.Width/2.0,map.Height/2.0,320,240);
            var before=new List<double>();var after=new List<double>();
            for(var i=0;i<140;i++)foreach(var enabled in i%2==0?new[]{false,true}:new[]{true,false})
            {
                art.SceneryIndexEnabled=enabled;var start=Stopwatch.GetTimestamp();
                WorldRenderer.Render(map,root,camera:view,artwork:art,target:actual,presentationMilliseconds:100000);
                var elapsed=Stopwatch.GetElapsedTime(start).TotalMilliseconds;
                if(i>=20)(enabled?after:before).Add(elapsed);
            }
            before.Sort();after.Sort();
            Console.WriteLine($"Scenery map{id}: baseline {before[60]:F3}ms / indexed {after[60]:F3}ms median; p95 {before[114]:F3}/{after[114]:F3}ms");
        }
        return checks+ShadowPreference(root);
    }
    private static int ShadowPreference(string root)
    {
        var original=WorldMap.Load(File.ReadAllBytes(Path.Combine(root,"data/maps/00015.emf")));
        var shadow=original.Layers[1].First(tile=>tile.Graphic>0);
        var layers=new IReadOnlyList<MapTile>[original.Layers.Length];
        Array.Fill(layers,Array.Empty<MapTile>());
        layers[1]=[shadow];
        var map=new WorldMap("Shadow fixture",original.Width,original.Height,original.FillTile,layers);
        var withoutShadows=map with {Layers=layers.Select((tiles,layer)=>layer==1?Array.Empty<MapTile>():tiles).ToArray()};
        var art=new WorldArtwork(root,new(_=>0));
        var camera=new WorldCamera(shadow.X,shadow.Y,320,240);
        var on=WorldRenderer.Render(map,root,camera:camera,artwork:art,presentationMilliseconds:100000);
        var off=WorldRenderer.Render(map,root,camera:camera,artwork:art,presentationMilliseconds:100000,showMapShadows:false);
        var expected=WorldRenderer.Render(withoutShadows,root,camera:camera,artwork:art,presentationMilliseconds:100000);
        if(on.Rgba.AsSpan().SequenceEqual(off.Rgba) || !expected.Rgba.AsSpan().SequenceEqual(off.Rgba))
            throw new Exception("The map shadow toggle did not suppress exactly the shadow layer.");
        return 2;
    }

}
