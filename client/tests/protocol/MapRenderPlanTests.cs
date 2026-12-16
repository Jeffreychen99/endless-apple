using System.Diagnostics;
using Endless.Apple.World;

internal static class MapRenderPlanTests
{
    public static int Run(string root)
    {
        int checks=0;void Check(bool value,string why){if(!value)throw new Exception(why);checks++;}
        var map=WorldMap.Load(File.ReadAllBytes(Path.Combine(root,"data/maps/00015.emf")));
        var plan=WorldRenderPlan.For(map);
        Check(ReferenceEquals(plan,WorldRenderPlan.For(map with {LightPhase=2,AmbientVariant=3})),"state-only map shares geometry plan");
        var changed=map with {Resources=map.Resources.ToArray()};
        Check(!ReferenceEquals(plan,WorldRenderPlan.For(changed)),"resource replacement gets its own plan");
        Check(plan.Scenery.SequenceEqual(WorldRenderPlan.For(changed).Scenery),"equal resource content preserves exact depth order");
        var layers=map.Layers.ToArray();layers[4]=[];
        Check(!ReferenceEquals(plan,WorldRenderPlan.For(map with {Layers=layers})),"layer replacement gets its own plan");
        var art=new WorldArtwork(root);var camera=new WorldCamera(map.Width/2.0,map.Height/2.0,320,240);
        foreach(var phase in new[]{0,1,2,3})
        {
            var state=map with {LightPhase=phase};
            var shared=WorldRenderer.Render(state,root,camera:camera,artwork:art,presentationMilliseconds:100000);
            var rebuilt=WorldRenderer.Render(state with {Layers=map.Layers.ToArray()},root,camera:camera,artwork:art,presentationMilliseconds:100000);
            Check(shared.Rgba.AsSpan().SequenceEqual(rebuilt.Rgba),"state-only cache changes no rendered pixels");
        }
        // Both inputs represent identical map geometry. The fresh layer identity
        // forces the same rebuild that a state-only map copy used to cause.
        var rebuilds=Enumerable.Range(0,160).Select(i=>map with {LightPhase=i%4,Layers=map.Layers.ToArray()}).ToArray();
        var copies=Enumerable.Range(0,160).Select(i=>map with {LightPhase=i%4}).ToArray();
        var before=new List<double>();var after=new List<double>();
        for(int i=0;i<160;i++)foreach(bool shared in i%2==0?new[]{false,true}:new[]{true,false})
        {
            var start=Stopwatch.GetTimestamp();var result=WorldRenderPlan.For(shared?copies[i]:rebuilds[i]);
            var elapsed=Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            if(i>=20)(shared?after:before).Add(elapsed);
            Check(result.Scenery.SequenceEqual(plan.Scenery),"cached or rebuilt plan preserves every entry");
        }
        before.Sort();after.Sort();Console.WriteLine($"State-only geometry plan: rebuild {before[70]:F4}ms, reuse {after[70]:F4}ms median.");
        return checks;
    }
}
