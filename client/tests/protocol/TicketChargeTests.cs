using Endless.Apple.Protocol;
using Endless.Apple.World;
internal static class TicketChargeTests
{
    private static byte[] N(int n,int w)=>EoWire.Number(n,w);
    private static byte[] Descriptor(int id=748,int variant=0)=>[..N(id,2),..N(variant,1),1,1,1,1,1,1,1];
    private static byte[] Snapshot(int amount=4)=>[241,226,..N(5,2),..N(70,2),..Descriptor(),..N(amount,4),..Descriptor(747),..N(2,4)];
    private static byte[] Charge(int remaining=3,int id=748,int variant=0)=>[2,100,..N(43,1),..Descriptor(id,variant),..N(remaining,4),..N(4,2)];
    public static int Run(string? root)
    {
        var checks=0;void Check(bool ok,string why){if(!ok)throw new Exception("Ticket charge: "+why);checks++;}
        RechargedWorldState Ready(Func<int,int?>? metadata=null)
        {var world=new RechargedWorldState(42,equipmentType:metadata??(id=>id is 747 or 748?43:null));world.Apply(Snapshot());return world;}
        var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,RechargedWireVersion.Current0458);
        var raw=Charge();raw[1]=13;
        Check(session.Decode(RechargedSession.Transform(raw,6,true)).SequenceEqual(Charge()),"current raw2/13 type43 normalizes exactly");
        var world=Ready();Check(!world.ItemUsePending,"no inventory Use request needed for an authoritative ticket balance");
        var boat=world.Inventory!.Entries.Single(e=>e.ItemId==747);
        Check(world.Apply(Charge()) && world.Inventory!.Entries.Single(e=>e.ItemId==748).Amount==3 && world.Inventory.Weight==4 && world.Inventory.Capacity==70,"exact air-ticket count and weight assigned");
        Check(world.Inventory!.Entries.Single(e=>e.ItemId==747)==boat && world.LastItemAward is null && world.ConfirmedPickup is null && world.Experience is null && world.Player is null && world.ItemUseStatus is null && !world.ItemUsePending,"charge changes no unrelated stack or invented travel/use/reward outcome");
        world.Apply(Charge());Check(world.Inventory!.Entries.Single(e=>e.ItemId==748).Amount==3,"duplicate absolute count never deducts twice");
        world.Apply([30,100,..Descriptor(),..N(2,4),..N(4,2)]);world.Apply(Charge(2));Check(world.Inventory!.Entries.Single(e=>e.ItemId==748).Amount==2,"ordinary count and ticket balance remain absolute in either order");
        world.Apply([3,216,1]);world.Apply(Charge(1));Check(world.Inventory!.Entries.Single(e=>e.ItemId==748).Amount==1 && !world.InventoryUnsupported,"authoritative balance still applies during travel loading");
        world.Apply(Charge(0));world.Apply(Charge(0));Check(world.Inventory!.Entries.All(e=>e.ItemId!=748) && !world.InventoryUnsupported,"last ticket removes exact stack and repeated zero is harmless");
        foreach(var length in Enumerable.Range(3,16))
        {
            var broken=Ready();var before=broken.Inventory;Check(broken.Apply(Charge()[..length]) && broken.InventoryUnsupported && broken.InventoryIssue is not null && ReferenceEquals(before,broken.Inventory),"truncated charge contained atomically");
        }
        foreach(var packet in new byte[][]{[..Charge(),1],[2,100,44,1,254,..Charge()[5..]],[..Charge()[..13],255,1,1,1,..N(4,2)],Charge(id:747,variant:1),Charge(id:22),Charge(variant:1)})
        {var broken=Ready();var before=broken.Inventory;Check(broken.Apply(packet) && broken.InventoryUnsupported && ReferenceEquals(before,broken.Inventory),"unknown identity, metadata, suffix or malformed number never fabricates a stack");}
        foreach(var metadata in new Func<int,int?>[]{_=>null,_=>10})
        {var broken=Ready(metadata);var before=broken.Inventory;broken.Apply(Charge());Check(broken.InventoryUnsupported && ReferenceEquals(before,broken.Inventory),"missing/mismatching catalog remains unknown");}
        var absent=new RechargedWorldState(42,equipmentType:_=>43);absent.Apply(Charge());Check(absent.Inventory is null && absent.InventoryUnsupported,"charge does not create a missing baseline");
        var invalid=Ready();invalid.Apply(Charge()[..^1]);var stale=invalid.Inventory;invalid.Apply(Charge(1));Check(ReferenceEquals(stale,invalid.Inventory) && invalid.InventoryUnsupported,"partial charge cannot repair an invalid baseline");
        invalid.Apply(Snapshot());invalid.Apply(Charge(1));Check(!invalid.InventoryUnsupported && invalid.Inventory!.Entries.Single(e=>e.ItemId==748).Amount==1,"complete valid snapshot restores baseline before later charge");
        byte[] Boarding(int remaining=0,int id=747,int variant=0)=>[3,214,..Descriptor(id,variant),..N(remaining,4),..N(4,2),..N(0,1)];
        var transport=Ready();var air=transport.Inventory!.Entries.Single(e=>e.ItemId==748);
        var wire=Boarding();wire[1]=37;
        Check(session.Decode(RechargedSession.Transform(wire,6,true)).SequenceEqual(Boarding()),"live transport raw3/37 has its own normalized balance schema");
        transport.Apply([3,216,1]);
        Check(transport.Apply(Boarding()) && transport.Inventory!.Entries.All(e=>e.ItemId!=747) && transport.Inventory.Weight==4,"boarding charge removes final ticket during a map transition");
        transport.Apply(Boarding());
        Check(!transport.InventoryUnsupported && transport.Inventory!.Entries.Single(e=>e.ItemId==748)==air && transport.LastItemAward is null && transport.Experience is null,"duplicate boarding balance preserves other tickets and invents no reward");
        var counted=Ready();counted.Apply(Boarding(1));counted.Apply(Boarding(1));
        Check(counted.Inventory!.Entries.Single(e=>e.ItemId==747).Amount==1,"boarding remaining is absolute rather than a debit");
        foreach(var packet in Enumerable.Range(2,17).Select(n=>Boarding()[..n]).Concat(new byte[][]{[..Boarding(),1],[..Boarding()[..18],255],Boarding(id:22),Boarding(1,variant:1)}))
        {var broken=Ready();var before=broken.Inventory;Check(broken.Apply(packet) && broken.InventoryUnsupported && ReferenceEquals(before,broken.Inventory),"malformed/unknown boarding balance preserves the baseline atomically: "+Convert.ToHexString(packet));}
        Check(!WorldItemUse.SupportsItem(43,1) && !WorldItemUse.SupportsItem(43,2),"ticket replies never enable direct inventory Use");
        if(root is not null)
        {var items=ItemCatalog.Load(root);Check(items.Find(747) is {Type:43,Name:"Boat Ticket",EffectTarget:1} && items.Find(748) is {Type:43,Name:"Air Ticket",EffectTarget:2} && items.Find(749) is {Type:43,Name:"Train Ticket",EffectTarget:3},"original current ticket metadata");}
        return checks;
    }
}
