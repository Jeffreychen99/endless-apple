using Endless.Apple.Protocol;
using Endless.Apple.World;

internal static class MapMechanismLiftTests
{
    public static int Run(string? root,string? previews)
    {
        var checks=0;void Check(bool ok,string why){if(!ok)throw new Exception(why);checks++;}
        MapMechanism[] definitions=[new(5,5,7,0,1,0,0,0),new(5,5,8,0,0,0,0,0),new(6,5,7,0,9,0,0,0)];
        var index=MapMechanismIndex.For(definitions);
        IReadOnlyDictionary<int,MapMechanismState> off=new Dictionary<int,MapMechanismState>();
        IReadOnlyDictionary<int,MapMechanismState> on=new Dictionary<int,MapMechanismState>{{7,new(true,0,0)}};
        Check(ReferenceEquals(index,MapMechanismIndex.For(definitions)),"static definitions reuse index");
        Check(index.At(5,5)?.Id==7 && index.WithId(8).Count==0,"duplicate coordinates keep first definition");
        Check(index.WithId(7).Count==2,"ID can address multiple coordinates");
        Check(index.StandingLift(5,5,off)==5 && index.StandingLift(5,5,on)==3,"inactive and active plate heights");
        Check(index.StandingLift(6,5,off)==5 && index.StandingLift(6,5,on)==3,"ambient inversion does not invert standing height");
        Check(index.StandingLift(7,7,on)==0,"ordinary tiles not raised");
        Check(MapMechanismIndex.For([definitions[0] with {Behavior=8}]).StandingLift(5,5,on)==0,"inversion alone creates no platform");
        var before=GC.GetAllocatedBytesForCurrentThread();var total=0;
        for(var i=0;i<10000;i++)total+=index.StandingLift(5,5,on);
        Check(total==30000 && GC.GetAllocatedBytesForCurrentThread()==before,"hot standing lookup allocates nothing");
        if(root is null)return checks;
        var layers=Enumerable.Range(0,14).Select(_=>(IReadOnlyList<MapTile>)Array.Empty<MapTile>()).ToArray();
        var plain=new WorldMap("Plate fixture",12,12,0,layers);
        var art=new WorldArtwork(root);var camera=new WorldCamera(5,5,240,240);
        var actor=new WorldActor(1,"Preview",5,5,3,0,0,1,0,100,100,new int[9]);
        foreach(var states in new[]{off,on})foreach(var kind in new[]{"actor","item"})
        {
            var lift=states==on?3:5;
            var map=plain with {Mechanisms=definitions,MechanismStates=states};
            WorldActor[] actors=kind=="actor"?[actor]:[];
            WorldGroundItem[] items=kind=="item"?[new(1,1,1,5,5)]:[];
            var expected=SceneCompositor.Render(plain,root,actors,camera:new(5+lift/32.0,5+lift/32.0,240,240),artwork:art,
                groundItems:items,renderFeedback:false,presentationMilliseconds:100000);
            var actual=SceneCompositor.Render(map,root,actors,camera:camera,artwork:art,
                groundItems:items,renderFeedback:false,presentationMilliseconds:100000);
            Check(actual.Rgba.AsSpan().SequenceEqual(expected.Rgba),$"{kind} plate anchor matches independently shifted projection");
        }
        if(previews is not null)
        {
            foreach(var path in Directory.GetFiles(Path.Combine(root,"data/maps"),"*.emf"))
            {
                var map=WorldMap.Load(File.ReadAllBytes(path));
                var candidates=map.Mechanisms.Where(m=>(m.Behavior&7)!=0).ToArray();if(candidates.Length==0)continue;
                var m=candidates[^1];Directory.CreateDirectory(previews);
                foreach(var active in new[]{false,true})
                {
                    var shown=map with {MechanismStates=new Dictionary<int,MapMechanismState>{{m.Id,new(active,0,0)}}};
                    var image=SceneCompositor.Render(shown,root,[actor with {X=m.X,Y=m.Y}],camera:new(m.X,m.Y,620,300),artwork:art,
                        renderFeedback:false,presentationMilliseconds:100000);
                    File.WriteAllBytes(Path.Combine(previews,$"plate-{(active?"on":"off")}.png"),WorldRenderer.Png(image));
                }
                Console.WriteLine($"Plate preview: {Path.GetFileName(path)} ({m.X},{m.Y})");break;
            }
        }
        return checks;
    }
}
