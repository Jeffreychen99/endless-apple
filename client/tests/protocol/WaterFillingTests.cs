using Endless.Apple.Protocol;

internal static class WaterFillingTests
{
    private static byte[] N(int n,int w)=>EoWire.Number(n,w);
    private static ItemDescriptor Item(int id)=>ItemDescriptor.Parse([..N(id,2),1,1,1,1,1,1,1,1]);
    public static async Task<int> RunAsync()
    {
        var checks=Parser();
        foreach(var mode in new[]{"result","refreshed","refused","moved","wrong-mode","malformed","interactive","closed"})checks+=await Session(mode);
        return checks;
    }
    private static int Parser()
    {
        var checks=0;void Check(bool valid,string why){if(!valid)throw new Exception(why);checks++;}
        byte[] packet=[41,237,..Item(48).ToArray(),..N(0,3),..N(46,2),..N(22,3),..N(3,2),..N(5000,4)];
        var result=WorldWaterFill.Parse(packet);
        Check(result.SourceId==46 && result.Weight==22 && result.Effect==3 && result.Duration==5000,"verified water field offsets");
        var bag=new WorldInventory(20,70,[new(46,1){Descriptor=Item(46)},new(48,2){Descriptor=Item(48)}]);
        var filled=result.Apply(bag,Item(46));
        Check(filled.Entries.Count==1 && filled.Entries[0].Amount==3 && filled.Weight==22,"last bucket removed and existing result stack merged");
        Check(bag.Entries.Count==2 && bag.Entries[0].Amount==1,"replacement is immutable");
        for(var length=0;length<packet.Length;length++)
        {try{WorldWaterFill.Parse(packet.AsSpan(0,length));throw new Exception("Truncated water reply accepted");}catch(InvalidDataException){checks++;}}
        var bad=(byte[])packet.Clone();bad[17]=255;
        try{WorldWaterFill.Parse(bad);throw new Exception("Malformed weight accepted");}catch(InvalidDataException){checks++;}
        try{result.Apply(bag,Item(47));throw new Exception("Wrong container accepted");}catch(InvalidDataException){checks++;}
        var full=new WorldInventory(20,70,[new(46,1){Descriptor=Item(46)},new(48,int.MaxValue){Descriptor=Item(48)}]);
        try{result.Apply(full,Item(46));throw new Exception("Overflow accepted");}catch(InvalidDataException){checks++;}
        Check(full.Entries[0].Amount==1,"failed output merge cannot consume the input");return checks;
    }
    private static async Task<int> Session(string mode)
    {
        var checks=0;void Check(bool v,string why){if(!v)throw new Exception($"Water {mode}: {why}");checks++;}
        bool interactive=mode is "interactive" or "closed";
        int container=interactive?65:46;
        var world=new RechargedWorldState(42);
        if(interactive)world.FillableContainer=id=>id==container;
        using var peer=new ChatTests.Peer();using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,interactive?RechargedWireVersion.Current0459:RechargedWireVersion.Current0458);
        void Send(byte[] body){var ids=interactive?RechargedIdentifiers0459.Outgoing(body[0],body[1]):RechargedIdentifiers.Outgoing(body[0],body[1]);body[0]=ids.Action;body[1]=ids.Family;peer.Receive(EoWire.Frame(RechargedSession.Transform(body,world.Entered?20:6,true)));}
        var actor=Enumerable.Repeat((byte)1,52).ToArray();N(42,2).CopyTo(actor,0);actor[2]=5;actor[3]=6;N(100,3).CopyTo(actor,18);N(100,3).CopyTo(actor,21);
        byte[] Appearance()=>[13,224,.."Preview"u8.ToArray(),255,..actor,255];
        Send(Appearance());Send([241,226,..N(20,2),..N(70,2),..Item(container).ToArray(),..N(6,4)]);Send([5,30,3,4,1,254,254,1,254,254,1,255]);
        var started=false;var done=false;var requests=0;var completions=0;long approvedAt=0;
        world.CanFillWater=(x,y)=>x==4 && y==4;
        peer.Written=bytes=>
        {
            var b=RechargedSession.Transform(bytes.AsSpan(2),9,false);if(b[1]!=(interactive?61:60))return;
            if(b[0]==(interactive?28:31))
            {Check(b.Length==5 && EoWire.Number(b.AsSpan(3,1))==4 && EoWire.Number(b.AsSpan(4,1))==4,"exact source coordinates");
                if(mode=="refreshed")Send([241,226,..N(20,2),..N(70,2),..Item(46).ToArray(),..N(6,4)]);
                Send([36,237,..N(mode=="wrong-mode"?2:1,1),..N(77,4),.."Well"u8.ToArray()]);}
            if(b[0]==(interactive?14:16))
            {
                requests++;Check(EoWire.Number(b.AsSpan(4,4))==77 && EoWire.Number(b.AsSpan(8,2))==container,"server context and owned source item ID, independent of bag slot");
                approvedAt=Environment.TickCount64;Send([3,237,..N(mode=="refused"?0:1,1),..N(88,4)]);
                if(mode=="moved"){actor[2]=6;Send(Appearance());}
            }
            if(b[0]==(interactive?33:36))
            {
                completions++;Check(Environment.TickCount64-approvedAt>=5000,"no accelerated filling");
                Check(EoWire.Number(b.AsSpan(4,4))==88,"completion uses replacement challenge");
                Send(mode=="malformed"?[41,237,1]:[41,237,..Item(48).ToArray(),..N(0,3),..N(container,2),..N(21,3),..N(0,2),..N(5000,4)]);
            }
        };
        void Tick(RechargedWorldState w)
        {
            if(w.Entered && !started)
            {
                started=true;Check(!w.RequestWaterFill(7,7,Item(46)) && !w.RequestWaterFill(4,4,Item(47)),"reject unknown source and filled container");
                Check((interactive?w.RequestWaterSource(4,4):w.RequestWaterFill(4,4,Item(46))) &&
                    !w.RequestWaterSource(4,4),"single water source opening");
                Check(!w.RequestDrop(Item(46),1),"pending filling locks transfers");
            }
            else if(interactive && w.WaterChoosing && w.WaterSource is {} source)
            {
                Check(requests==0 && completions==0 && source.Name=="Well","opening the well consumes nothing before a container is chosen");
                Check(!w.BeginWaterFill(source with {Name="Stale"},Item(container)) && !w.BeginWaterFill(source,Item(46)),
                    "stale source and unsupported containers cannot fill");
                Check(mode=="closed"?w.CloseWaterSource():w.BeginWaterFill(source,Item(container)) && !w.BeginWaterFill(source,Item(container)),
                    "explicit container submission or cancellation is single-use");
            }
            else if(started && !w.WaterPending)
            {
                Check(requests==(mode is "wrong-mode" or "closed"?0:1),"one request without replay");
                Check(completions==(mode is "result" or "refreshed" or "malformed" or "interactive"?1:0),"no completion after rejection or movement");
                var success=mode is "result" or "refreshed" or "interactive";
                Check(success ? w.Inventory!.Entries.Single(e=>e.ItemId==container).Amount==5 && w.Inventory.Entries.Single(e=>e.ItemId==48).Amount==1 && w.Inventory.Weight==21
                    :w.Inventory!.Entries.Single().Amount==6,"only a complete matching result replaces one container");
                Check((w.WaterResult is not null)==success,"confirmed result is distinct from refusal or timeout");
                Check(w.InventoryUnsupported==(mode is "moved" or "malformed"),"uncertain mutation requires fresh inventory");done=true;stop.Cancel();
            }
        }
        try{await world.RunAsync(peer,session,new RechargedWelcome(1,21,0,0,164){SessionId=42},Tick,stop.Token,tick:Tick);}
        catch(OperationCanceledException)when(done){}
        Check(done,"bounded fixture completed");return checks;
    }
}
