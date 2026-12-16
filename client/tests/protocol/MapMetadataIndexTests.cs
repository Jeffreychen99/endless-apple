using Endless.Apple.Protocol;
using Endless.Apple.World;

internal static class MapMetadataIndexTests
{
    internal static int Run(string root)
    {
        var map=WorldMap.Load(File.ReadAllBytes(Path.Combine(root,"data/maps/00197.emf")));
        var resource=map.Resources[0];
        var portal=new MapPortal(6,7,0);var sign=new MapSign(9,10,0,0,0,0,"Notice","Read me");
        var chest=new MapChest(11,12,0,0);
        map=map with {Signs=[sign],Chests=[chest],Portals=[portal]};
        var states=new Dictionary<int,MapMechanismState>();
        int checks=0;
        void Check(bool valid){if(!valid)throw new Exception("Map metadata lookup changed.");checks++;}
        void Lookup(WorldMap state)
        {
            Check(ReferenceEquals(resource,state.ResourceAt(resource.X,resource.Y)));
            Check(ReferenceEquals(resource,state.ResourceById(resource.Id)));
            Check(ReferenceEquals(portal,state.PortalAt(portal.X,portal.Y)));
            Check(ReferenceEquals(sign,state.SignAt(sign.X,sign.Y)));
            Check(ReferenceEquals(chest,state.ChestAt(chest.X,chest.Y)));
        }
        void Sample(int count)
        {
            var state=map;
            for(int i=0;i<count;i++)
            {
                state=state.WithEnvironment(default,states,i%2+1,null,0);
                Lookup(state);
            }
        }
        Sample(300);
        const int samples=1000;
        var before=GC.GetAllocatedBytesForCurrentThread();
        Sample(samples);
        var lookupBytes=GC.GetAllocatedBytesForCurrentThread()-before;
        before=GC.GetAllocatedBytesForCurrentThread();
        var plain=map;
        for(int i=0;i<samples;i++)plain=plain.WithEnvironment(default,states,i%2+1,null,0);
        var copyBytes=GC.GetAllocatedBytesForCurrentThread()-before;
        GC.KeepAlive(plain);
        Console.WriteLine($"Map environment churn: {lookupBytes/samples} B/update with lookup; {copyBytes/samples} B/update for copies alone.");
        Check(lookupBytes==copyBytes); // Index lookups add no allocation after warmup.
        var changed=map with {Signs=[],Chests=[],Resources=[],Portals=[]};
        Check(changed.ResourceAt(resource.X,resource.Y) is null && changed.ResourceById(resource.Id) is null);
        Check(changed.PortalAt(portal.X,portal.Y) is null && changed.SignAt(sign.X,sign.Y) is null && changed.ChestAt(chest.X,chest.Y) is null);
        Lookup(map);
        return checks;
    }
}
