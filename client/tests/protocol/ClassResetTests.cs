using Endless.Apple.Protocol;

internal static class ClassResetTests
{
    private static byte[] N(int value,int width)=>EoWire.Number(value,width);
    private static ItemDescriptor Item()=>ItemDescriptor.Parse([..N(2,2),1,1,1,1,1,1,1,1]);
    private static byte[] Profile(int id,int classId)
    {
        var record=Enumerable.Repeat((byte)1,301).ToArray();N(id,2).CopyTo(record,0);record[2]=N(classId,1)[0];
        return [2,227,.."Preview"u8.ToArray(),255,255,255,255,255,255,255,255,..record];
    }
    public static async Task<int> RunAsync()
    {
        var checks=0;
        foreach(var mode in new[]{"normal","before-ack","wrong-profile","remote-profile","malformed","refused","timeout","stale-class","stale-stack","stale-choice","transition"})checks+=await Run(mode);
        return checks;
    }
    private static async Task<int> Run(string mode)
    {
        using var scenario=ScenarioTiming.Measure("ClassResetTests/"+mode,"virtual");
        var checks=0;void Check(bool ok,string why){if(!ok)throw new Exception($"Class reset {mode}: {why}");checks++;}
        var clock=new ManualTimeProvider();
        var allowed=true;var world=new RechargedWorldState(42,timeProvider:clock,equipmentType:id=>id==2?8:0,itemEffectTarget:_=>1){ClassResetAllowed=id=>allowed && id is >=1 and <=7};
        var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,RechargedWireVersion.Current0458);
        // The builder is current-wire; the session fixture uses the domain peer
        // through its identifier mapping, never a real socket or account.
        using var peer=new SyntheticPeerStream();using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(15));
        void Send(byte[] packet){var ids=RechargedIdentifiers.Outgoing(packet[0],packet[1]);packet[0]=ids.Action;packet[1]=ids.Family;peer.Receive(EoWire.Frame(RechargedSession.Transform(packet,world.Entered?20:6,true)));}
        byte[] Bag(int amount)=>[241,226,..N(20,2),..N(70,2),..Item().ToArray(),..N(amount,4)];
        var actor=Enumerable.Repeat((byte)1,52).ToArray();N(42,2).CopyTo(actor,0);N(100,3).CopyTo(actor,18);N(100,3).CopyTo(actor,21);
        Send([13,224,.."Preview"u8.ToArray(),255,..actor,255]);Send(Bag(3));Send([5,30,3,4,1,254,254,1,254,254,1,255]);
        var requested=false;var done=false;var sent=0;var refreshes=0;
        peer.Written=bytes=>
        {
            var body=RechargedSession.Transform(bytes.AsSpan(2),9,false);
            if(body[0]==30 && body[1]==13)
            {
                sent++;Check(body.AsSpan(3).SequenceEqual([..Item().ToArray(),..N(4,2)]),"current descriptor and explicit class short");
                Check(world.ConfirmedClassId==1 && world.Inventory!.Entries[0].Amount==3 && world.ItemUsePending,"no optimistic class or consumption");
                Check(!world.RequestMove(0) && !world.RequestUse(Item()) && !world.RequestClassReset(Item(),5) && !world.RequestDrop(Item(),1),"pending mutation isolation");
                if(mode=="timeout"){clock.AdvanceTo(clock.GetTimestamp()+11000);return;}
                if(mode=="transition"){Send([3,216,..N(0,1)]);return;}
                if(mode=="refused"){Send([2,103,..N(1,2)]);return;}
                if(mode=="before-ack")Send(Profile(42,4));
                byte[] ack=[2,100,..N(8,1),..Item().ToArray(),..N(2,4),..N(19,2)];Send(mode=="malformed"?ack[..^1]:ack);return;
            }
            if(body[0]==1 && body[1]==52)
            {
                refreshes++;Check(world.ItemUsePending && world.Inventory!.Entries[0].Amount==2,"consumption waits for own class confirmation");
                if(mode=="remote-profile"){Send(Profile(43,4));clock.AdvanceTo(clock.GetTimestamp()+11000);}else Send(Profile(42,mode=="wrong-profile"?3:4));
            }
        };
        void CheckFinish()
        {
            if(!requested || world.ItemUsePending)return;
            var unsent=mode.StartsWith("stale-");
            Check(sent==(unsent?0:1),"one dispatch, no replay");
            if(mode is "normal" or "before-ack")
                Check(!world.InventoryUnsupported && world.ConfirmedClassId==4 && world.ItemUseStatus=="Class changed." && world.Inventory!.Entries[0].Amount==2 && refreshes==1,"confirmed class and consumption");
            else if(mode=="refused")Check(!world.InventoryUnsupported && world.ConfirmedClassId==1 && world.Inventory!.Entries[0].Amount==3 && world.ItemUseStatus!.Contains("equipped"),"refusal changes nothing");
            else if(unsent)Check(!world.InventoryUnsupported && refreshes==0,"unsent stale choice does not lock inventory");
            else Check(world.InventoryUnsupported && world.ItemUseStatus!.Contains("unconfirmed"),"missing or mismatched result is never success");
            Check(!world.Apply([2,100,..N(8,1),..Item().ToArray(),..N(2,4),..N(19,2)]) || world.Inventory!.Entries[0].Amount==(mode=="stale-stack"?4:mode is "normal" or "before-ack" or "wrong-profile" or "remote-profile"?2:3),"late result cannot consume again");
            done=true;stop.Cancel();
        }
        try
        {
            await world.RunAsync(peer,session,new RechargedWelcome(1,21,0,0,164){SessionId=42},w=>
            {
                if(!w.Entered)return;
                if(!requested)
                {
                    Check(!w.CanChooseClassReset(Item()) && !w.RequestUse(Item()),"unknown class and unselected ordinary use rejected");
                    w.Apply(Profile(42,1));Check(w.CanChooseClassReset(Item()),"confirmed own class permits chooser");
                    Check(!w.RequestClassReset(Item(),1) && !w.RequestClassReset(Item(),0) && !w.RequestClassReset(Item(),99),"same/unknown class rejected");
                    requested=true;Check(w.RequestClassReset(Item(),4),"explicit choice queued");
                    if(mode=="stale-class")w.Apply(Profile(42,3));if(mode=="stale-stack")w.Apply(Bag(4));if(mode=="stale-choice")allowed=false;return;
                }
                CheckFinish();
            },stop.Token,tick:_=>CheckFinish());
        }
        catch(OperationCanceledException)when(done){}
        Check(done,"fixture completed");return checks;
    }
}
