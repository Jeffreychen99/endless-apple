using Endless.Apple.Protocol;

internal static class TransportSessionTests
{
    internal static async Task<int> RunAsync()
    {
        var total=0;
        foreach(var mode in new[]{1,5,7})total+=await Scenario(mode);
        return total;
    }
    private static async Task<int> Scenario(int mode)
    {
        var checks=0;void Check(bool ok,string reason){if(!ok)throw new Exception(reason);checks++;}
        static byte[] N(int value,int width=1)=>EoWire.Number(value,width);
        const int item=1234;
        byte[] descriptor=[..N(item,2),1,1,1,1,1,1,1,1];
        var world=new RechargedWorldState(42,canTransport:id=>id==20){TransportPayment=m=>new(item,$"Ticket for {m}")};
        using var peer=new SyntheticPeerStream();using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,RechargedWireVersion.Current0459);
        void Send(byte action,byte family,byte[] payload)
        {
            var ids=RechargedIdentifiers0459.Outgoing(action,family);
            peer.Receive(EoWire.Frame(RechargedSession.Transform([ids.Action,ids.Family,..payload],world.Entered?20:6,true)));
        }
        var actor=Enumerable.Repeat((byte)1,52).ToArray();N(42,2).CopyTo(actor,0);N(100,3).CopyTo(actor,18);N(100,3).CopyTo(actor,21);
        Send(13,224,[.."Preview"u8.ToArray(),255,..actor,255]);
        Send(241,226,[..N(1,2),..N(70,2),..descriptor,..N(3,4)]);
        Send(13,220,[..N(7,2),..N(20,2),5,5,1,255]);
        Send(5,30,[3,4,1,254,254,1,254,254,1,255]);
        var stage=0;var trips=0;var finished=false;
        peer.Written=frame=>
        {
            var data=RechargedSession.Transform(frame.AsSpan(2),9,false);
            var open=RechargedIdentifiers0459.Outgoing(36,214);
            var travel=RechargedIdentifiers0459.Outgoing(34,214);
            if(data[0]==open.Action && data[1]==open.Family)
            {
                Send(36,214,[..N(6,2),..N(123,3),..N(mode),.."Renamed service"u8.ToArray(),255,
                    ..N(1),..N(4),.."Port"u8.ToArray(),..N(1,2),..N(999,2),1,1,..N(10,2),1,1,..N(2,2)]);
            }
            else if(data[0]==travel.Action && data[1]==travel.Family)
            {
                trips++;
                Check(data.AsSpan(3).SequenceEqual((byte[])[..N(6,2),..N(0),..N(123,4)]),"session writes only the offered service, choice and ticket");
                Check(world.Inventory!.Entries.Single().Amount==3,"boarding write does not predict ticket consumption");
                finished=true;stop.Cancel();
            }
        };
        void Update(RechargedWorldState state)
        {
            if(!state.Entered || state.Player is null || state.Inventory is null || state.Npcs.Count==0)return;
            if(stage==0){stage=1;Check(state.RequestTransport(7),"synthetic transport opens");return;}
            if(stage!=1 || state.Transport is not {} listing)return;
            stage=2;
            Check(listing.Payment==new WorldTransportPayment(item,$"Ticket for {mode}"),"receipt is bound to published payment metadata");
            if(mode==5)
            {
                Check(!state.RequestTravel(listing,0),"closed service cannot enqueue boarding");
                finished=true;stop.Cancel();return;
            }
            Check(state.RequestTravel(listing,0) && !state.RequestTravel(listing,0),"reviewed trip queues exactly once");
        }
        try{await world.RunAsync(peer,session,new RechargedWelcome(1,21,0,0,164){SessionId=42},Update,stop.Token,tick:Update);}
        catch(OperationCanceledException)when(finished){}
        Check(finished && trips==(mode==5?0:1),"transport scenario finishes without duplicate travel");
        return checks;
    }
}
