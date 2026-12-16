using Endless.Apple.Protocol;

internal static class GiftBoxTests
{
    private static byte[] N(int v,int w=1)=>EoWire.Number(v,w);
    private static byte[] Item(int id)=>[..N(id,2),1,1,1,1,1,1,1,1];
    private static byte[] Row(int id=268,int amount=20)=>[..Item(id),..N(amount,3),..N(16),.."auction purchase"u8.ToArray(),..N(3,2)];
    public static async Task<int> RunAsync()
    {
        var checks=0;void Check(bool ok,string why){if(!ok)throw new Exception(why);checks++;}
        var row=Row();var entry=WorldGiftBox.Parse(row).Entries.Single();
        Check(entry.Item.ItemId==268 && entry.Amount==20 && entry.Note=="auction purchase" && entry.OpaqueValue==3,"Gift Box independent field offsets");
        Check(WorldGiftBox.Parse([]).Entries.Count==0 && WorldGiftBox.Parse([255]).Entries.Count==0,"empty Gift Box");
        Check(WorldGiftBox.Parse([..row,..Row(498,2)]).Entries.Count==2,"unrelated gifts preserved");
        for(var i=1;i<row.Length;i++)try{WorldGiftBox.Parse(row.AsSpan(0,i));throw new Exception("Truncated gift accepted");}catch(InvalidDataException){checks++;}
        foreach(var bad in new[]{Row(0),Row(amount:0),row.Concat(row).ToArray()})try{WorldGiftBox.Parse(bad);throw new Exception("Invalid gift accepted");}catch(InvalidDataException){checks++;}
        foreach(var mode in new[]{"success","wrong-quantity","wrong-remainder","silent","observe"})checks+=await Session(mode);
        return checks;
    }
    private static async Task<int> Session(string mode)
    {
        var checks=0;void Check(bool ok,string why){if(!ok)throw new Exception($"Gift {mode}: {why}");checks++;}
        var clock=new ManualTimeProvider();var world=new RechargedWorldState(42,timeProvider:clock){ObserveGiftBox=mode=="observe"};
        var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,RechargedWireVersion.Current0458);
        using var peer=new SyntheticPeerStream();using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(8));
        void Send(byte[] packet){var ids=RechargedIdentifiers.Outgoing(packet[0],packet[1]);packet[0]=ids.Action;packet[1]=ids.Family;peer.Receive(EoWire.Frame(RechargedSession.Transform(packet,world.Entered?20:6,true)));}
        var actor=Enumerable.Repeat((byte)1,52).ToArray();N(42,2).CopyTo(actor,0);N(100,3).CopyTo(actor,18);N(100,3).CopyTo(actor,21);
        Send([13,224,.."Preview"u8.ToArray(),255,..actor,255]);
        Send([241,226,..N(1,2),..N(100,2),..Item(1),..N(1000,4),..Item(268),..N(4,4)]);
        Send([5,30,3,4,1,254,254,1,254,254,1,255]);
        var stage=0;var done=false;var claims=0;var browses=0;
        peer.Written=frame=>
        {
            var body=RechargedSession.Transform(frame.AsSpan(2),9,false);
            if(body[0]==31 && body[1]==76)
            {browses++;Check(body.Length==4 && EoWire.Number(body.AsSpan(3,1))==1,"Gift Box browse serializer");Send([36,55,..N(12,2),..Row(),..Row(498,2)]);return;}
            if(body[0]!=17 || body[1]!=76)return;
            claims++;Check(body.Length==16 && ItemDescriptor.Parse(body.AsSpan(3,10)).ItemId==268 && EoWire.Number(body.AsSpan(13,3))==20,"exact gift identity/quantity serialized");
            if(mode=="silent")return;
            Send([42,55,..Item(268),..N(mode=="wrong-quantity"?19:20,3),..N(1,2),..N(100,2),..(mode=="wrong-remainder"?Row():Array.Empty<byte>()),..Row(498,2)]);
        };
        void Update(RechargedWorldState w)
        {
            if(!w.Entered || done)return;
            if(mode=="observe")
            {
                if(w.GiftBox is null || w.GiftBoxPending || browses<2)return;
                Check(claims==0 && w.Inventory!.Entries.Single(x=>x.ItemId==268).Amount==4,"background observation never claims or changes inventory");
                Check(browses==2 && w.GiftBox.Entries.Count==2,"periodic refresh discovers confirmed contents");
                done=true;stop.Cancel();return;
            }
            if(stage==0){stage=1;Check(w.RequestGiftBox(),"browse admitted");return;}
            if(stage==1)
            {
                if(w.GiftBoxPending)return;
                var box=w.GiftBox!;var item=box.Entries.First().Item;
                Check(!w.RequestGiftClaim(new(box.Entries),item,20) && !w.RequestGiftClaim(box,item,21),"stale snapshot/excess quantity refused");
                stage=2;Check(w.RequestGiftClaim(box,item,20),"claim admitted");
                Check(!w.RequestGiftClaim(box,item,20) && !w.RequestAuctionBrowse(268),"pending claim excludes repeat and concurrent trade");return;
            }
            if(w.GiftBoxPending){if(mode=="silent" && claims==1 && clock.GetTimestamp()<16000)clock.AdvanceTo(16000);return;}
            Check(claims==1,"one claim packet, no retry");
            if(mode=="success")Check(w.GiftClaimed?.Amount==20 && w.Inventory!.Entries.Single(x=>x.ItemId==268).Amount==24 && w.GiftBox!.Entries.Single().Item.ItemId==498 && w.BankCash==1000,"only confirmed cotton claimed, unrelated gift and cash preserved");
            else Check(w.GiftClaimed is null && w.InventoryUnsupported && w.GiftBoxStatus is not null,"mismatched/uncertain claim never invents inventory");
            done=true;stop.Cancel();
        }
        var advancing=mode=="observe"?Task.Run(async()=>
        {
            try{while(!stop.IsCancellationRequested){await Task.Delay(1,stop.Token);clock.AdvanceTo(clock.GetTimestamp()+100);}}
            catch(OperationCanceledException){}
        }):Task.CompletedTask;
        try{await world.RunAsync(peer,session,new RechargedWelcome(1,21,0,0,164){SessionId=42},Update,stop.Token,tick:Update);}
        catch(OperationCanceledException)when(done){}
        catch(OperationCanceledException){throw new Exception($"Gift {mode} stalled stage={stage} reads={browses} pending={world.GiftBoxPending} status={world.GiftBoxStatus} entered={world.Entered} now={clock.GetTimestamp()}");}
        await advancing;
        Check(done,"gift fixture completed");return checks;
    }
}
