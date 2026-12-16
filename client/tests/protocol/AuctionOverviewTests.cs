using Endless.Apple.Protocol;

internal static class AuctionOverviewTests
{
    internal static async Task<int> RunAsync()=>await Scenario(false)+await Scenario(true)+await Scenario(false,category:true);
    private static async Task<int> Scenario(bool buy,bool category=false)
    {
        int checks=0;void Check(bool ok,string why){if(!ok)throw new Exception(why);checks++;}
        static byte[] N(int n,int width=1)=>EoWire.Number(n,width);
        static byte[] Item(int id)=>[..N(id,2),1,1,1,1,1,1,1,1];
        static byte[] Row(int id,int item)=>[..N(id,4),..Item(item),..N(1),..N(100,4),..N(1440,4),.."Synthetic seller"u8.ToArray(),255];
        var world=new RechargedWorldState(42,equipmentType:id=>id==1234?19:0);
        using var peer=new SyntheticPeerStream();using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(8));
        var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,RechargedWireVersion.Current0459);
        void Send(byte action,byte family,byte[] body)
        {var ids=RechargedIdentifiers0459.Outgoing(action,family);peer.Receive(EoWire.Frame(RechargedSession.Transform([ids.Action,ids.Family,..body],world.Entered?20:6,true)));}
        var actor=Enumerable.Repeat((byte)1,52).ToArray();N(42,2).CopyTo(actor,0);N(100,3).CopyTo(actor,18);N(100,3).CopyTo(actor,21);
        Send(13,224,[.."Preview"u8.ToArray(),255,..actor,255]);Send(241,226,[..N(1,2),..N(100,2),..Item(1),..N(1000,4)]);
        Send(5,30,[3,4,1,254,254,1,254,254,1,255]);
        var opens=0;var reads=0;var queries=0;var purchases=0;var stage=0;var done=false;
        peer.Written=frame=>
        {
            var body=RechargedSession.Transform(frame.AsSpan(2),9,false);
            if(body[1]!=74)return;
            if(body[0]==28)
            {
                opens++;Check(body.AsSpan(3).SequenceEqual(N(0)),"official board-open constant");
                Send(36,54,[..N(12,4),..N(700000,4),..N(2),..N(5)]);return;
            }
            if(body[0]==15)
            {
                reads++;Check(opens==1 && body.AsSpan(3).SequenceEqual(N(0)),"recent update follows board open with native zero selector");
                Send(38,54,[..Row(700,1234),..Row(701,1235)]);return;
            }
            var query=RechargedIdentifiers0459.Outgoing(1,54);var purchase=RechargedIdentifiers0459.Outgoing(34,54);
            if(body[0]==query.Action)
            {
                queries++;Check(body.AsSpan(3).SequenceEqual((byte[])[..N(19),..N(category?0:1234,2)]),"original filter carries type and item, with zero for all items in that type");
                Send(38,54,category?Row(700,1234):Row(701,1235));return;
            }
            if(body[0]==purchase.Action)
            {
                purchases++;Check(body.AsSpan(3).SequenceEqual((byte[])[..N(19),..N(700,4)]),"mixed recent-list purchase uses the selected item's published category");
                Send(34,54,[..N(700,4),..N(900,4)]);
            }
        };
        void Update(RechargedWorldState state)
        {
            if(!state.Entered || state.Player is null || state.Inventory is null || done)return;
            if(stage==0)
            {
                stage=1;Check(state.RequestAuctionOpen() && !state.RequestAuctionOpen(),"one registered market-open read");
                Check(state.AuctionOverviewPending && !state.RequestAuctionBrowse(1234,19) && !state.RequestRecentAuctions(),"recent and filtered reads cannot overlap");return;
            }
            if(stage==1 && state.Auction is {} recent && !state.AuctionPending)
            {
                Check(state.AuctionListingCount==12 && state.BankCash==1000,"board welcome confirms listing count without changing cash");
                Check(recent.IsRecent && recent.RequestedItemId==0 && recent.Listings.Select(r=>r.Item.ItemId).SequenceEqual(new[]{1234,1235}),"registered recent reply retains mixed item types");
                stage=2;
                Check(buy?state.RequestAuctionBuy(recent,700,100):category?state.RequestAuctionCategory(19):state.RequestAuctionBrowse(1234,19),"explicit selected action queues after recent reply");return;
            }
            if(stage!=2)return;
            if(buy)
            {
                if(state.AuctionPurchased is null)return;
                Check(state.BankCash==900 && !state.Inventory.Entries.Any(e=>e.ItemId==1234) && !state.AuctionDeliveryConfirmed,"confirmed payment does not invent delivery");
            }
            else
            {
                if(state.AuctionPending)return;
                if(category)
                    Check(state.Auction is {IsRecent:false,Category:19,RequestedItemId:0} filtered && filtered.Listings.Single().Item.ItemId==1234,
                        "type-only read is distinct from Recent and item-specific filters");
                else Check(state.Auction is null && state.AuctionStatus?.Contains("requested filter")==true && !state.RequestRecentAuctions(),"mixed reply cannot satisfy a later item-specific query or reopen an uncertain read");
            }
            done=true;stop.Cancel();
        }
        try{await world.RunAsync(peer,session,new RechargedWelcome(1,21,0,0,164){SessionId=42},Update,stop.Token,tick:Update);}
        catch(OperationCanceledException)when(done){}
        Check(done && opens==1 && reads==1 && queries==(buy?0:1) && purchases==(buy?1:0),"overview scenario completes without duplicate reads or writes");
        return checks;
    }
}
