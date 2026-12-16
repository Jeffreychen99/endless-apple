using Endless.Apple.Protocol;
internal static class InventoryContainmentTests
{
    private static byte[] N(int n,int w)=>EoWire.Number(n,w);
    private static byte[] Item(int variant=0)=>[..N(12,2),..N(variant,1),1,1,1,1,1,1,1];
    private static byte[] Snapshot(int amount=3)=>[241,226,..N(5,2),..N(70,2),..Item(),..N(amount,4)];
    private static byte[] Award()=>[14,100,..Item(),..N(2,3),..N(6,2),..N(70,2)];
    private static byte[] Count(int amount=1)=>[30,100,..Item(),..N(amount,4),..N(6,2)];
    private static byte[] Pickup()=>[42,100,..Item(),..N(7,2),..N(2,3),..N(6,2),..N(70,2)];
    public static int Run()
    {
        var checks=0;void Check(bool ok,string why){if(!ok)throw new Exception(why);checks++;}
        RechargedWorldState Ready(int amount=3)
        {
            var state=new RechargedWorldState(42);state.Apply(Snapshot(amount));
            var actor=Enumerable.Repeat((byte)1,52).ToArray();N(42,2).CopyTo(actor,0);N(100,3).CopyTo(actor,18);N(100,3).CopyTo(actor,21);
            state.Apply([13,224,.."Preview"u8.ToArray(),255,..actor,255]);
            state.Apply([13,100,..N(7,2),..Item(),..N(2,3),..N(4,1),..N(5,1)]);return state;
        }
        foreach(var valid in new[]{Award(),Count(),Pickup(),Snapshot()})for(var length=2;length<valid.Length;length++)
        {
            // Weight and capacity alone are a valid empty full snapshot.
            if(valid[0]==241 && length==6)continue;
            var state=Ready();var before=state.Inventory;var ground=state.GroundItems.Single();
            Check(state.Apply(valid[..length]),"malformed inventory packet contained inside world reader");
            Check(state.InventoryUnsupported && state.InventoryIssue is not null && ReferenceEquals(before,state.Inventory) && state.GroundItems.Single()==ground && state.LastItemAward is null && state.ConfirmedPickup is null,"bad packet changes no bag, ground or reward acknowledgement");
            state.Apply([21,204,..N(42,2),..N(2,1)]);Check(state.Player!.Direction==2,"unrelated authoritative gameplay updates continue after inventory failure");
        }
        var broken=Ready();var baseline=broken.Inventory;broken.Apply(Award()[..^1]);
        foreach(var valid in new[]{Award(),Count(),Pickup()}){broken.Apply(valid);Check(ReferenceEquals(baseline,broken.Inventory) && broken.GroundItems.Count==1 && broken.InventoryUnsupported,"partial updates never recover an unconfirmed bag");}
        broken.Apply(Snapshot(9));Check(!broken.InventoryUnsupported && broken.InventoryIssue is null && broken.Inventory!.Entries.Single().Amount==9,"complete valid snapshot recovers inventory atomically");
        broken.Apply(Pickup());Check(broken.Inventory!.Entries.Single().Amount==11 && broken.GroundItems.Count==0 && broken.ConfirmedPickup is not null,"verified pickup works after full recovery");
        foreach(var packet in new[]{Award(),Pickup()})
        {
            var overflow=Ready(int.MaxValue);var before=overflow.Inventory;overflow.Apply(packet);
            Check(overflow.InventoryUnsupported && ReferenceEquals(before,overflow.Inventory) && overflow.GroundItems.Count==1,"overflow cannot partially apply an item delta");
        }
        var unknown=Ready();unknown.Apply([30,100,..Item(1),..N(3,4),..N(6,2)]);Check(unknown.InventoryUnsupported && unknown.Inventory!.Entries.Single().Amount==3,"unknown positive descriptor remains unsupported, not a fabricated stack");
        var healthy=Ready();healthy.Apply(Award());healthy.Apply(Award());Check(healthy.Inventory!.Entries.Single().Amount==7,"two distinct equal server awards both count without invented deduplication");
        healthy.Apply(Count(0));Check(healthy.Inventory!.Entries.Count==0 && !healthy.InventoryUnsupported,"absolute zero removes an ordinary stack");
        return checks;
    }
}
