using System.Diagnostics;
using Endless.Apple.Protocol;
using Endless.Apple.World;

internal static class PreparedSceneryCacheTests
{
    public static int Run(string root)
    {
        var checks=0;void Check(bool ok,string why){if(!ok)throw new Exception(why);checks++;}
        var map=WorldMap.Load(File.ReadAllBytes(Path.Combine(root,"data/maps/00015.emf")));
        var art=new WorldArtwork(root);var initial=art.Scenery(map);
        var state=map with {LightPhase=2,AmbientVariant=7,SwitchValues=new byte[1000],MechanismStates=new Dictionary<int,MapMechanismState>{{1,new(true,3,0)}}};
        Check(ReferenceEquals(initial,art.Scenery(state)),"state-only update reuses prepared geometry");
        foreach(var changed in new[]{map with {Layers=map.Layers.ToArray()},map with {Resources=map.Resources.ToArray()},
            map with {TileTypes=new Dictionary<(int,int),int>(map.TileTypes)},map with {Portals=map.Portals.ToArray()},
            map with {Chests=map.Chests.ToArray()},map with {Signs=map.Signs.ToArray()},
            map with {SwitchTiles=new Dictionary<(int,int),MapSwitchTile>(map.SwitchTiles)},map with {Mechanisms=map.Mechanisms.ToArray()}})
        {
            art.Scenery(map);
            Check(!ReferenceEquals(initial,art.Scenery(changed)),"each changed geometry dependency invalidates cache");
            Check(art.Scenery(changed).SequenceEqual(PreparedScenery.Create(changed,art)),"rebuilt metadata preserves every prepared entry");
        }
        var desktop=new WorldArtwork(root){DesktopEnvironmentEffects=true};
        var layers=new IReadOnlyList<MapTile>[14];
        Array.Fill<IReadOnlyList<MapTile>>(layers,Array.Empty<MapTile>());
        int Graphic(int archive)=>Enumerable.Range(1,200).First(id=>desktop.Archive(archive).BitmapSize(id) is not null);
        var raised=new MapTile(2,2,Graphic(6),12);
        var objectTile=new MapTile(2,2,Graphic(7));
        layers[3]=[raised,new MapTile(3,2,0,24)];
        layers[4]=layers[7]=layers[13]=[objectTile];
        layers[5]=layers[11]=[new(2,2,Graphic(10))];
        layers[6]=[new(2,2,1609)];
        layers[12]=[new(2,2,Graphic(8))];
        layers[8]=[new(2,2,Graphic(9))];
        layers[9]=[new(2,3,Graphic(9))];
        layers[10]=[objectTile,objectTile with {X=3}];
        var anchors=map with {Layers=layers};
        var desktopAnchors=desktop.Scenery(anchors);
        PreparedScenery At(int layer,int x=2)=>desktopAnchors.Single(e=>e.Layer==layer && e.Tile.X==x);
        int Baseline(PreparedScenery e)=>e.Top+e.Sprite!.Height;
        int Center(PreparedScenery e)=>e.Left+e.Width/2;
        var platform=At(3);
        Check(platform.Top==-26 && platform.Left==-30-Math.Max(0,(platform.Sprite!.Width/platform.Frames-63)/2),
            "raised platform uses its original elevated origin and logical sprite width");
        Check(Baseline(At(4))==4 && Center(At(4))==0,"ordinary desktop objects inherit the raised tile baseline");
        Check(Baseline(At(7))==-28 && Center(At(7))==0,"early objects are one diamond above ordinary desktop objects");
        Check(At(8).Left==-30 && Baseline(At(8))==11 && At(9).Left==2 && Baseline(At(9))==-11,
            "wall 8 adds the raised tile correction and wall 9 uses the preceding render row");
        Check(Baseline(At(10))==-22 && Center(At(10))==18,"secondary object shifts right with a south wall");
        Check(Baseline(At(10,3))==-10 && Center(At(10,3))==-14,"unwalled secondary object ignores a height without raised art");
        Check(Baseline(At(11))==4 && Center(At(11))==0 && Baseline(At(13))==4 && Center(At(13))==0,
            "foreground layers center on the raised baseline using their own sprite dimensions");
        Check(ReferenceEquals(At(5).Sprite,At(11).Sprite) && Baseline(At(5))==4,
            "core mask and foreground mask share the desktop archive and elevated baseline");
        Check(At(6).Sprite is not null && At(6).Left==-30 && At(6).Top==-58 &&
            At(12).Sprite is not null && At(12).Left==-30 && At(12).Top==-90,
            "fixed-origin core layers use their respective raised offsets");
        Check(At(6).Width==64 && At(6).Frames==4 && At(6).AnimationFrame(0,500,true)==1
            && At(6).AnimationFrame(0,100,true)==0,"upper ground uses the ordinary clock for original fast strips");
        var fast=platform with {Sprite=new Raster(257,32,new byte[257*32*4]),Frames=4};
        var ordinary=At(4) with {Frames=4};
        Check(fast.AnimationFrame(3,100,true)==1 && fast.AnimationFrame(0,400,true)==0,
            "desktop 257-pixel strips advance on each original map tick");
        Check(ordinary.AnimationFrame(3,499,true)==0 && ordinary.AnimationFrame(0,500,true)==1 &&
            ordinary.AnimationFrame(0,2000,true)==0 && ordinary.AnimationFrame(3,499,false)==3,
            "ordinary desktop scenery advances every five map ticks and mobile uses its own clock");
        Check(TerrainRenderer.FrameSource(256,2 | 4<<2)==128 &&
            TerrainRenderer.FrameSource(257,2 | 4<<2)==192 && TerrainRenderer.FrameSource(257,2)==0,
            "terrain caches distinguish regular and fast ground frames without changing mobile sheet selection");
        var mobile=art.Scenery(anchors);
        Check(mobile.Single(e=>e.Layer==11).Top==-80 && Baseline(mobile.Single(e=>e.Layer==7))==16,
            "mobile anchors retain their original offsets");
        var camera=new WorldCamera(map.Width/2.0,map.Height/2.0,320,240);
        foreach(var phase in new[]{0,1,2,3})foreach(var scale in new[]{.5,1.0,1.5})
        {
            var input=state with {LightPhase=phase};
            var cached=WorldRenderer.Render(input,root,camera:camera,artwork:art,scale:scale,presentationMilliseconds:100000);
            var rebuilt=WorldRenderer.Render(input,root,camera:camera,artwork:new WorldArtwork(root),scale:scale,presentationMilliseconds:100000);
            Check(cached.Rgba.AsSpan().SequenceEqual(rebuilt.Rgba),"reused scenery and viewport index preserve full rendered output");
        }
        var interval=art.AnimationInterval(map);
        Check(art.AnimationInterval(state)==interval,"state-only snapshots retain scenery animation cadence");
        var animationBytes=GC.GetAllocatedBytesForCurrentThread();
        for(var i=0;i<10000;i++)art.AnimationInterval(state);
        Check(GC.GetAllocatedBytesForCurrentThread()==animationBytes,"cached animation cadence allocates nothing");
        foreach(var fill in new[]{0,1,map.FillTile})
        {
            var input=map with {FillTile=fill,Layers=map.Layers.Select(_=>(IReadOnlyList<MapTile>)Array.Empty<MapTile>()).ToArray()};
            Check(art.AnimationInterval(input)==new WorldArtwork(root).AnimationInterval(input),"fill changes agree with fresh animation metadata");
            var other=input with {FillTile=map.FillTile};
            Check(art.AnimationInterval(other)==new WorldArtwork(root).AnimationInterval(other),"fill changes invalidate reused geometry profile");
        }
        var before=new List<double>();var after=new List<double>();long oldBytes=0,newBytes=0;
        art.Scenery(map);
        for(var i=0;i<120;i++)foreach(var reuse in i%2==0?new[]{false,true}:new[]{true,false})
        {
            var input=map with {LightPhase=i%4};var startBytes=GC.GetAllocatedBytesForCurrentThread();var start=Stopwatch.GetTimestamp();
            var prepared=reuse?art.Scenery(input):PreparedScenery.Create(input,art);
            var elapsed=Stopwatch.GetElapsedTime(start).TotalMilliseconds;var bytes=GC.GetAllocatedBytesForCurrentThread()-startBytes;
            if(i>=20){(reuse?after:before).Add(elapsed);if(reuse)newBytes+=bytes;else oldBytes+=bytes;}
            Check(prepared.SequenceEqual(initial),"reuse preserves ordered scenery through repeated map updates");
        }
        before.Sort();after.Sort();Console.WriteLine($"Prepared state-copy scenery: rebuild {before[50]:F4}ms/{oldBytes/100}B, reuse {after[50]:F4}ms/{newBytes/100}B median/mean allocations.");
        return checks;
    }
}
