using Endless.Apple.Protocol;

internal static class AuctionTests
{
    private static byte[] N(int v,int w=1)=>EoWire.Number(v,w);
    private static byte[] Item(int id)=>[..N(id,2),1,1,1,1,1,1,1,1];
    private static byte[] Row(int id=700,int item=268,int price=125)=>[..N(id,4),..Item(item),..N(20),..N(price,4),..N(123456,4),.."Seller"u8.ToArray(),255];
    public static async Task<int> RunAsync()
    {
        var checks=0;void Check(bool ok,string why){if(!ok)throw new Exception(why);checks++;}
        var row=Row();var listing=WorldAuctionSnapshot.Parse(row).Listings.Single();
        Check(listing.Id==700 && listing.Item.ItemId==268 && listing.Price==125 && listing.Seller=="Seller" && listing.Amount==20 && listing.RemainingMinutes==123456,"independent auction record offsets");
        Check((listing with {RemainingMinutes=0}).TimeRemaining()=="expired" &&
            (listing with {RemainingMinutes=1720}).TimeRemaining()=="1d 04h 40m" &&
            (listing with {RemainingMinutes=14400}).TimeRemaining()=="10 days","native listing-time format boundaries");
        Check(WorldAuctionSnapshot.Parse([]).Listings.Count==0,"empty market is known empty");
        Check(WorldAuctionSnapshot.Parse([1,254]).Listings.Count==0,"live encoded zero means no listings");
        foreach(var badEmpty in new byte[][]{[2,254],[1,1],[254,254]})try{WorldAuctionSnapshot.Parse(badEmpty);throw new Exception("Unsupported short reply accepted");}catch(InvalidDataException){checks++;}
        Check(WorldAuctionSnapshot.Parse([..row,..Row(701,268,75)]).Listings.MinBy(x=>x.Price)!.Id==701,"multiple prices remain distinct");
        for(var i=1;i<row.Length;i++)try{WorldAuctionSnapshot.Parse(row.AsSpan(0,i));throw new Exception("Truncated listing accepted");}catch(InvalidDataException){checks++;}
        foreach(var bad in new[]{Row(0),Row(price:0),Row(item:0),row.Concat(row).ToArray(),row.Select((x,i)=>i==4?(byte)255:x).ToArray()})
            try{WorldAuctionSnapshot.Parse(bad);throw new Exception("Malformed auction accepted");}catch(InvalidDataException){checks++;}
        foreach(var mode in new[]{"normal","equipment","mismatched","malformed","timeout","concurrent","concurrent-equipment"})checks+=await Session(mode);
        foreach(var mode in new[]{"success","award-first","silent","wrong-id","wrong-cash","cash-only"})checks+=await PurchaseSession(mode);
        foreach(var mode in new[]{"success","award-first","silent","wrong-id","wrong-cash","cash-only"})
            checks+=await PurchaseSession(mode,RechargedWireVersion.Current0459,10);
        checks+=await AuctionSellingTests.RunAsync();
        return checks;
    }
    private static async Task<int> Session(string mode)
    {
        var checks=0;void Check(bool ok,string why){if(!ok)throw new Exception($"Auction {mode}: {why}");checks++;}
        var clock=new ManualTimeProvider();var world=new RechargedWorldState(42,timeProvider:clock);
        var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,RechargedWireVersion.Current0458);
        using var peer=new SyntheticPeerStream();using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(8));
        Check(!world.RequestAuctionBrowse(268),"pre-entry rejected");
        void Send(byte[] packet){var ids=RechargedIdentifiers.Outgoing(packet[0],packet[1]);packet[0]=ids.Action;packet[1]=ids.Family;peer.Receive(EoWire.Frame(RechargedSession.Transform(packet,world.Entered?20:6,true)));}
        var actor=Enumerable.Repeat((byte)1,52).ToArray();N(42,2).CopyTo(actor,0);N(100,3).CopyTo(actor,18);N(100,3).CopyTo(actor,21);
        Send([13,224,.."Preview"u8.ToArray(),255,..actor,255]);Send([241,226,..N(1,2),..N(100,2),..Item(1),..N(1000,4)]);Send([5,30,3,4,1,254,254,1,254,254,1,255]);
        var requested=false;var done=false;var writes=0;var equipment=mode.EndsWith("equipment");var concurrent=mode.StartsWith("concurrent");var queryItem=equipment?1963:268;var category=equipment?23:0;
        peer.Written=frame=>
        {
            var body=RechargedSession.Transform(frame.AsSpan(2),9,false);if(body[0]!=1 || body[1]!=75)return;
            writes++;Check(body.Length==6 && EoWire.Number(body.AsSpan(3,1))==category && EoWire.Number(body.AsSpan(4,2))==queryItem,"current filter serializer on sole session writer");
            if(mode!="timeout")Send(mode=="malformed"?[38,54,2]:[38,54,..Row(item:mode=="mismatched"?999:queryItem)]);
        };
        void Update(RechargedWorldState w)
        {
            if(!w.Entered || done)return;
            if(!requested){
                if(concurrent)Check(w.CanRepeatAttack,"settled live actor can attack before market read");
                requested=true;Check(w.RequestAuctionBrowse(queryItem,category) && !w.RequestAuctionBrowse(1),"one outstanding request");
                if(concurrent){Check(w.CanRepeatAttack,"pending read preserves attack readiness");Check(w.RequestAttack(),"attack may queue while auction read is outstanding");Check(w.AuctionPending,"attack does not cancel auction read");}
                return;
            }
            if(w.AuctionPending){if(mode=="timeout" && writes==1 && clock.GetTimestamp()<16000)clock.AdvanceTo(16000);return;}
            Check(writes==1,"no retry");
            if(mode is "normal" or "equipment" or "concurrent" or "concurrent-equipment"){Check(w.Auction?.Listings.Single().Price==125 && w.BankCash==1000 && w.Auction.Category==category,"listing does not spend or invent inventory");if(equipment)Check(!w.RequestAuctionBuy(w.Auction!,700,125),"equipment browse does not enable unsupported purchases");}
            else{Check(w.Auction is null && w.AuctionStatus is not null && !w.RequestAuctionBrowse(1),"uncertain read blocks late attribution");w.Apply([38,54,..Row()]);Check(w.Auction is null,"late reply not accepted for new query");}
            done=true;stop.Cancel();
        }
        try{await world.RunAsync(peer,session,new RechargedWelcome(1,21,0,0,164){SessionId=42},Update,stop.Token,tick:Update);}
        catch(OperationCanceledException)when(done){}
        Check(done,"fixture completed");return checks;
    }
    private static async Task<int> PurchaseSession(string mode,RechargedWireVersion version=RechargedWireVersion.Current0458,int category=0)
    {
        var checks=0;void Check(bool ok,string why){if(!ok)throw new Exception($"Auction purchase {mode}: {why}");checks++;}
        var itemId=category==0?268:1963;
        var clock=new ManualTimeProvider();var world=new RechargedWorldState(42,timeProvider:clock);
        var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,version);
        using var peer=new SyntheticPeerStream();using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(8));
        void Send(byte[] packet){var ids=version==RechargedWireVersion.Current0459?RechargedIdentifiers0459.Outgoing(packet[0],packet[1]):RechargedIdentifiers.Outgoing(packet[0],packet[1]);packet[0]=ids.Action;packet[1]=ids.Family;peer.Receive(EoWire.Frame(RechargedSession.Transform(packet,world.Entered?20:6,true)));}
        var actor=Enumerable.Repeat((byte)1,52).ToArray();N(42,2).CopyTo(actor,0);N(100,3).CopyTo(actor,18);N(100,3).CopyTo(actor,21);
        Send([13,224,.."Preview"u8.ToArray(),255,..actor,255]);
        Send([241,226,..N(1,2),..N(100,2),..Item(1),..N(1000,4),..Item(itemId),..N(4,4)]);
        Send([5,30,3,4,1,254,254,1,254,254,1,255]);
        var stage=0;var done=false;var purchases=0;
        byte[] Award()=>[14,100,..Item(itemId),..N(20,3),..N(1,2),..N(100,2)];
        peer.Written=frame=>
        {
            var body=RechargedSession.Transform(frame.AsSpan(2),9,false);
            var browse=version==RechargedWireVersion.Current0459?RechargedIdentifiers0459.Outgoing(1,54):RechargedIdentifiers.Outgoing(1,54);
            var buy=version==RechargedWireVersion.Current0459?RechargedIdentifiers0459.Outgoing(34,54):RechargedIdentifiers.Outgoing(34,54);
            if(body[0]==browse.Action && body[1]==browse.Family){Send([38,54,..Row(item:itemId)]);return;}
            if(body[0]!=buy.Action || body[1]!=buy.Family)return;
            purchases++;Check(body.Length==8 && EoWire.Number(body.AsSpan(3,1))==category && EoWire.Number(body.AsSpan(4,4))==700,"exact listing and reviewed category serialized");
            if(mode=="silent")return;
            if(mode=="award-first")Send(Award());
            Send([34,54,..N(mode=="wrong-id"?701:700,4),..N(mode=="wrong-cash"?874:875,4)]);
            if(mode=="success")Send(Award());
        };
        void Update(RechargedWorldState w)
        {
            if(!w.Entered || done)return;
            if(stage==0){stage=1;Check(w.RequestAuctionBrowse(itemId,category),"browse admitted");return;}
            if(stage==1)
            {
                if(w.AuctionPending)return;
                var snapshot=w.Auction!;
                Check(!w.RequestAuctionBuy(new(snapshot.Listings),700,125),"stale/copy snapshot refused");
                Check(!w.RequestAuctionBuy(snapshot,701,125) && !w.RequestAuctionBuy(snapshot,700,124),"unknown listing and insufficient price consent refused");
                stage=2;Check(w.RequestAuctionBuy(snapshot,700,125),"fresh bounded purchase admitted");
                Check(!w.RequestAuctionBuy(snapshot,700,125) && !w.RequestAuctionBrowse(itemId,category),"pending mutation excludes another spend/read");return;
            }
            if(w.AuctionMutationPending)
            {
                if(purchases==1 && mode=="silent" && clock.GetTimestamp()<16000)clock.AdvanceTo(16000);
                return;
            }
            if(mode is "success" or "award-first" && w.AuctionPurchased is not null && !w.AuctionDeliveryConfirmed)return;
            Check(purchases==1,"exactly one purchase packet");
            if(mode is "success" or "award-first")
            {
                Check(w.AuctionPurchased?.Id==700 && w.BankCash==875 && w.Inventory!.Entries.Single(x=>x.ItemId==itemId).Amount==24,"cash and delivered quantity reconciled independent of packet order");
                Check(w.Auction!.RequestedItemId==itemId && w.Auction.Category==category,"purchase preserves the browse filter metadata");
                Check(w.Auction!.Listings.Count==0 && !w.InventoryUnsupported,"purchased listing removed only after confirmation");
            }
            else if(mode=="cash-only")
            {
                Check(w.AuctionPurchased?.Id==700 && !w.AuctionDeliveryConfirmed && w.BankCash==875 && !w.InventoryUnsupported,"cash-confirmed purchase awaits Gift Box without inventing delivery");
                Check(!w.RequestAuctionBuy(w.Auction!,700,125),"uncollected purchase blocks another buy");
            }
            else
            {
                Check(w.AuctionPurchased is null && w.InventoryUnsupported && w.AuctionPurchaseStatus is not null,"uncertain purchase gates spending and retains failure");
                Check(!w.RequestAuctionBuy(w.Auction!,700,125),"uncertain mutation cannot be replayed");
            }
            done=true;stop.Cancel();
        }
        try{await world.RunAsync(peer,session,new RechargedWelcome(1,21,0,0,164){SessionId=42},Update,stop.Token,tick:Update);}
        catch(OperationCanceledException)when(done){}
        catch(OperationCanceledException e){throw new Exception($"{mode}: stage={stage},writes={purchases},time={clock.GetTimestamp()},pending={world.AuctionMutationPending},status={world.AuctionPurchaseStatus},read={world.AuctionPending}",e);}
        Check(done,"purchase fixture completed");return checks;
    }

}
