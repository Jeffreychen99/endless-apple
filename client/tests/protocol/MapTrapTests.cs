using Endless.Apple.Protocol;
using Endless.Apple.World;

internal static class MapTrapTests
{
    internal static int Run(string root,string? previews)
    {
        var checks=0;void Check(bool value,string reason){if(!value)throw new Exception(reason);checks++;}
        MapTrap plain=new(5,5,0,3,1,1,0,0,0);
        Check(!plain.Active(2) && plain.Active(3) && plain.Active(4) && !plain.Active(5),"native phase window is inclusive");
        Check((plain with{Mirror=1,Length=0}).Active(13),"mirrored reverse phase");
        Check((plain with{Repetitions=4}).Active(7),"repeated phase window");
        Check(plain.Visible(3,true,false) && plain.Visible(3,false,false) &&
            plain.Visible(4,true,false) && !plain.Visible(4,false,false),"pulse expires without cutting short a sustained phase");
        Check((plain with{Mode=1}).Visible(3,true,true) && !(plain with{Mode=1}).Visible(3,true,false) &&
            !(plain with{Mode=1}).Visible(3,false,true) && (plain with{Mode=2}).Visible(8,false,true),
            "player-linked object gates use occupancy separately from the pulse");
        var map=new WorldMap("Traps",30,30,0,Enumerable.Repeat<IReadOnlyList<MapTile>>([],14).ToArray())
        {
            Traps=[plain,plain with{X=6},plain with{X=7,Kind=1,Mode=1},plain with{Kind=3,Mode=2}],
            Resources=[new(0,7,5,1)]
        };
        var stock=new List<WorldActor>();
        Check(MapTrap.Sounds(map,3,5,5,stock) is [{Id:36,Bank:WorldSoundBank.Client,Gain:var gain}] &&
            Math.Abs(gain-.31622777f)<.00001f,"nearest active trap per kind wins; unoccupied tile is silent");
        stock.Add(new(7,"Preview",7,5,0,0,0,0,0,100,100,[]));
        Check(MapTrap.Sounds(map,3,5,5,stock) is [{Id:36},{Id:127}],"player occupancy gates the linked trap sound");
        Check(MapTrap.Sounds(map,3,5,17,stock) is [{Id:36}] && MapTrap.Sounds(map,3,5,18,stock).Length==0,"native -3000 cutoff");
        Check(MapTrap.Sounds(map,2,5,5,stock).Length==0,"inactive phase is silent");
        foreach(var id in new[]{36,126,127})
            Check(File.Exists(Path.Combine(root,WorldSceneSound.RelativePath(id,WorldSoundBank.Client)!)),"original trap WAV exists");
        var clock=new MapTrapPhaseClock();
        var latchMap=map with{Traps=[plain with{Phase=2,Length=2,Mirror=1}]};
        clock.Receive(latchMap,3,5,5,stock);
        Check(clock.HeldTiles.Contains((5,5)),"regular phase sets the native hold latch");
        clock.Receive(latchMap,14,5,5,stock);
        Check(clock.HeldTiles.Contains((5,5)),"mirrored early return preserves the preceding latch");
        clock.Receive(latchMap,8,5,5,stock);
        Check(clock.HeldTiles.Count==0,"inactive regular phase clears the latch");
        clock.Enter(map);
        Check(clock.HeldTiles.Count==0,"new map clears prior phase state");
        var maps=0;var records=0;var pictured=false;
        foreach(var file in Directory.EnumerateFiles(Path.Combine(root,"data/maps"),"*.emf"))
        {
            var current=WorldMap.Load(File.ReadAllBytes(file));
            if(current.Traps.Count==0)continue;
            maps++;records+=current.Traps.Count;
            if(!pictured)
            {
                var objects=current.Layers[4].Where(tile=>tile.Graphic>0).ToDictionary(t=>(t.X,t.Y));
                foreach(var trap in current.Traps)
                {
                    if(trap.Mode!=0 || !objects.TryGetValue((trap.X,trap.Y),out var tile))continue;
                    var art=new WorldArtwork(root){DesktopEnvironmentEffects=true};
                    if(art.Archive(7).OptionalBitmap(tile.Graphic) is null)continue;
                    var layers=current.Layers.ToArray();layers[4]=[tile];
                    var fixture=current with {Layers=layers,Traps=[trap with {Length=0}],LightMode=0,
                        AmbientEffects=[],Resources=[],SwitchTiles=new Dictionary<(int,int),MapSwitchTile>(),
                        Mechanisms=[],AmbientVariant=trap.Phase,TrapPhaseReceived=true};
                    var camera=new WorldCamera(trap.X,trap.Y,400,300);
                    Raster Render(WorldMap scene)=>SceneCompositor.Render(scene,root,camera:camera,
                        artwork:art,presentationMilliseconds:5000);
                    var idle=Render(fixture);var active=Render(fixture with{TrapPulse=true});
                    if(idle.Rgba.AsSpan().SequenceEqual(active.Rgba))continue;
                    Check(active.Rgba.AsSpan().SequenceEqual(Render(fixture with{Traps=[]}).Rgba),
                        "timed reveal draws the exact unmasked original object");
                    Check(idle.Rgba.AsSpan().SequenceEqual(Render(fixture with{Layers=layers.Select((l,i)=>i==4?Array.Empty<MapTile>():l).ToArray()}).Rgba),
                        "expired trap is absent from the scene");
                    if(previews is not null)
                    {
                        Directory.CreateDirectory(previews);
                        File.WriteAllBytes(Path.Combine(previews,"trap-idle.png"),WorldRenderer.Png(idle));
                        File.WriteAllBytes(Path.Combine(previews,"trap-active.png"),WorldRenderer.Png(active));
                    }
                    pictured=true;break;
                }
            }
            foreach(var trap in current.Traps)
                Check(trap.Repetitions is 1 or 2 or 4 or 8 && trap.Phase is >=0 and <=15,"original trap packed fields decode");
        }
        Check(pictured,"shipped corpus has a visible timed object");
        Console.WriteLine($"Native timed traps: {records} records across {maps} original maps.");
        return checks;
    }
}
