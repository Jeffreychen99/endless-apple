using Endless.Apple.Protocol;
using Endless.Apple.World;

internal static class BountyPackTests
{
    public static async Task<int> RunAsync(string root)
    {
        int checks=0;void Check(bool value,string why){if(!value)throw new Exception(why);checks++;}
        static byte[] N(int n,int width)=>EoWire.Number(n,width);
        static ItemDescriptor Item(int id)=>ItemDescriptor.Parse([..N(id,2),1,1,1,1,1,1,1,1]);
        var items=ItemCatalog.Load(root);int id=Enumerable.Range(1,items.Count).Single(i=>items.Find(i) is {Type:48,Name:"Halloween Bounty Pack"});
        Check(items.BundleContents(id) is [{ItemId:733,Amount:6},{ItemId:734,Amount:6},{ItemId:735,Amount:3}],"official item-bundle rows grouped by ID");
        Check(items.BundleSummary(id)=="6 × Spooky Candy, 6 × Sweet Candy, 3 × Halloween Slime","pack displays official reward names and amounts");
        var bag=new WorldInventory(5,70,[new(id,1){Descriptor=Item(id)}]);
        Check(items.CanOpenBundle(id,bag),"room for three new stacks");
        var occupied=Enumerable.Repeat(new InventoryEntry(733,1){Descriptor=Item(733)},17*4*3).ToArray();
        Check(!items.CanOpenBundle(id,bag with {Entries=occupied}),"three full pages cannot hold new rewards");
        occupied[0]=new(734,1){Descriptor=Item(734)};occupied[1]=new(735,1){Descriptor=Item(735)};
        Check(items.CanOpenBundle(id,bag with {Entries=occupied}),"full bag can stack all rewards when compatible");
        var packed=DesktopBagLayout.Place(Enumerable.Repeat((1,1),205).ToArray());
        Check(packed[67]==new DesktopBagSlot(0,16,3) && packed[68]==new DesktopBagSlot(1,0,0) &&
            packed[204]==new DesktopBagSlot(2,0,4),"desktop pages fill in order and retain overflow separately");
        var gaps=(from page in Enumerable.Range(0,3)
                  from row in Enumerable.Range(0,4)
                  from column in Enumerable.Range(0,9)
                  select new DesktopBagSlot(page,column*2,row)).ToArray();
        var tiny=Enumerable.Repeat((1,1),gaps.Length).ToArray();
        var retained=DesktopBagLayout.Place(tiny,gaps.Select((slot,i)=>(i,slot)).ToDictionary(p=>p.i,p=>p.slot));
        Check(retained.SequenceEqual(gaps),"desktop bag keeps legal positions, including all deliberate gaps");
        Check(DesktopBagLayout.FindSpace(retained,tiny,(2,1),1) is null &&
            DesktopBagLayout.FindSpace(DesktopBagLayout.Place(tiny),tiny,(2,1),1) is not null,
            "fragmentation changes whether a wide reward fits");
        var sparse=bag with {Entries=[new(733,1){Descriptor=Item(733)},new(id,1){Descriptor=Item(id)}]};
        Check(items.CanOpenBundle(id,sparse,[new(0,0,0),new(2,16,3)]),"confirmed split-page bag can hold rewards");
        Check(!items.CanOpenBundle(id,sparse,[new(0,0,0),new(2,0,4)]),"overflow is never treated as official capacity");
        var world=new RechargedWorldState(42,equipmentType:i=>items.Find(i)?.Type,itemEffectTarget:i=>items.Find(i)?.EffectTarget){BundleFits=items.CanOpenBundle};
        using var peer=new SyntheticPeerStream();using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(6));
        var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,RechargedWireVersion.Current0459);
        void Seed(byte a,byte f,byte[] data)
        {
            var ids=RechargedIdentifiers0459.Outgoing(a,f);
            peer.Receive(EoWire.Frame(RechargedSession.Transform([ids.Action,ids.Family,..data],world.Entered?20:6,true)));
        }
        var actor=Enumerable.Repeat((byte)1,52).ToArray();N(42,2).CopyTo(actor,0);N(100,3).CopyTo(actor,18);N(100,3).CopyTo(actor,21);
        Seed(13,224,[.."Preview"u8.ToArray(),255,..actor,255]);
        Seed(241,226,[..N(5,2),..N(70,2),..Item(id).ToArray(),..N(1,4)]);
        Seed(5,30,[3,4,1,254,254,1,254,254,1,255]);
        int stage=0,sends=0;
        peer.Written=frame=>
        {
            var p=RechargedSession.Transform(frame.AsSpan(2),9,false);
            if(!p.AsSpan(3).SequenceEqual(Item(id).ToArray()))return;
            sends++;Check(sends==1,"one descriptor-use request");
            Seed(2,100,[..N(48,1),..Item(id).ToArray(),..N(0,4),..N(4,2)]);
        };
        void Update(RechargedWorldState s)
        {
            if(stage==0 && s.Entered && s.Player is not null && s.Inventory is not null)
            {stage=1;Check(s.RequestUse(Item(id)) && !s.RequestUse(Item(id)),"consume only once");}
            else if(stage==1 && sends>0 && !s.ItemUsePending && s.Inventory!.Entries.Count==0)
            {
                stage=2;
                foreach(var row in items.BundleContents(id)!)
                    Seed(41,100,[..Item(row.ItemId).ToArray(),..N(row.Amount,3),..N(5,2)]);
            }
            else if(stage==2 && s.Inventory?.Entries.Count==3)
            {Check(s.Inventory.Entries.Select(i=>i.Amount).SequenceEqual(new[]{6,6,3}),"inventory rewards appear only from server packets");stage=3;stop.Cancel();}
        }
        try{await world.RunAsync(peer,session,new RechargedWelcome(1,21,0,0,164){SessionId=42},Update,stop.Token,tick:Update);}
        catch(OperationCanceledException)when(stage==3){}
        Check(stage==3,"pack completed");return checks;
    }
}
