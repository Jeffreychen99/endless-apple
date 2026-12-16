using Endless.Apple.Protocol;
using Endless.Apple.World;

internal static class MapEnvironmentTests
{
    public static int Run()
    {
        var map=new WorldMap("Environment",4,4,0,Enumerable.Range(0,11).Select(_=>(IReadOnlyList<MapTile>)Array.Empty<MapTile>()).ToArray());
        var values=new byte[1000];values[23]=7;
        var mechanisms=new Dictionary<int,MapMechanismState>();
        // Maps may use numeric conditions without any switch-linked artwork.
        var updated=map.WithEnvironment(values,mechanisms,2,null,14);
        if(updated.SwitchValues.Span[23]!=7 || updated.LightPhase!=2 || updated.AmbientVariant!=14 ||
           !ReferenceEquals(updated.MechanismStates,mechanisms))throw new Exception("Environment snapshot was incomplete");
        if(map.SwitchValues.Length!=0 || map.LightPhase!=0)throw new Exception("Old snapshot was mutated");
        if(!ReferenceEquals(map.Layers,updated.Layers) || !ReferenceEquals(map.Mechanisms,updated.Mechanisms) ||
           !ReferenceEquals(map.AmbientEffects,updated.AmbientEffects))throw new Exception("Immutable definitions were rebuilt");
        if(!ReferenceEquals(updated,updated.WithEnvironment(values,mechanisms,2,null,14)))throw new Exception("Unchanged environment made a map copy");
        for(var i=0;i<100;i++)updated.WithEnvironment(values,mechanisms,2,null,14);
        var allocated=GC.GetAllocatedBytesForCurrentThread();
        for(var i=0;i<10000;i++)updated.WithEnvironment(values,mechanisms,2,null,14);
        if(GC.GetAllocatedBytesForCurrentThread()!=allocated)throw new Exception("Unchanged environment allocated");
        var cleared=updated.WithEnvironment(ReadOnlyMemory<byte>.Empty,mechanisms,0,null,0);
        if(cleared.SwitchValues.Length!=0 || cleared.LightPhase!=0 || cleared.AmbientVariant!=0)throw new Exception("Map entry did not clear environment");
        var nextValues=(byte[])values.Clone();nextValues[23]=0;
        if(updated.WithEnvironment(nextValues,mechanisms,2,null,14).SwitchValues.Span[23]!=0)throw new Exception("Confirmed zero was dropped");
        var groups=new WorldAmbientGroups();var empty=groups.Enabled;
        groups.Set(7,true);var first=groups.Enabled;
        var scene=new WorldCutscene(new(1,[new(34,7,0),new(34,8,2),new(34,256,1),new(1,1)]),_=>null,false,0,setAmbientGroup:groups.Set);
        scene.Advance(0,[],null);
        if(groups.Enabled.Contains(7) || !groups.Enabled.SetEquals(new[]{8}) || !first.SetEquals(new[]{7}) || empty.Count!=0)
            throw new Exception("Scene ambient groups did not preserve immutable snapshots or nonzero enable semantics");
        var grouped=updated.WithEnvironment(values,mechanisms,2,null,14,groups.Enabled);
        if(!ReferenceEquals(grouped.EnabledAmbientGroups,groups.Enabled))throw new Exception("Renderer did not receive scene groups");
        scene.Stop();if(!groups.Enabled.Contains(8))throw new Exception("Scene completion erased map-local groups");
        groups.Clear();if(groups.Enabled.Count!=0 || !grouped.EnabledAmbientGroups.Contains(8))throw new Exception("Map reset mutated old scene snapshot");
        Console.WriteLine("Environment snapshots preserve definitions and allocate nothing for unchanged receipts.");
        return 11;
    }
}
