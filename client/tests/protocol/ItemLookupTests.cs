using Endless.Apple.Protocol;
using Endless.Apple.World;

internal static class ItemLookupTests
{
    private static byte[] N(int v,int w=1)=>EoWire.Number(v,w);
    private static byte[] Payload()=>[..N(1),..N(1),..N(12,2),..N(250,2),..N(0),..N(0),..N(0),..N(0),..N(0),..N(0),..N(2,2),..N(4,2),..N(0,2)];
    public static async Task<int> RunAsync()
    {
        var checks=0;void Check(bool ok,string why){if(!ok)throw new Exception(why);checks++;}
        var bytes=Payload();var parsed=WorldItemDetails.Parse(bytes);Check(parsed.Found.Single()==new WorldLookupDrop(12,2.5) && parsed.Maps==2 && parsed.Spots==4,"current item fields");
        for(var i=0;i<bytes.Length;i++){try{WorldItemDetails.Parse(bytes.AsSpan(0,i));throw new Exception("Truncation accepted");}catch(InvalidDataException){checks++;}}
        try{WorldItemDetails.Parse([..bytes,1]);throw new Exception("Extension accepted");}catch(InvalidDataException){checks++;}
        foreach(var mode in new[]{"normal","malformed","timeout"})checks+=await Session(mode);
        return checks;
    }
    private static async Task<int> Session(string mode)
    {
        var checks=0;void Check(bool ok,string why){if(!ok)throw new Exception($"Lookup {mode}: {why}");checks++;}
        var clock=new ManualTimeProvider();var world=new RechargedWorldState(42,timeProvider:clock);
        var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,RechargedWireVersion.Current0458);
        using var peer=new SyntheticPeerStream();using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(8));
        Check(!world.RequestItemLookup(960),"pre-entry rejected");
        void Send(byte[] packet){var ids=RechargedIdentifiers.Outgoing(packet[0],packet[1]);packet[0]=ids.Action;packet[1]=ids.Family;peer.Receive(EoWire.Frame(RechargedSession.Transform(packet,world.Entered?20:6,true)));}
        var actor=Enumerable.Repeat((byte)1,52).ToArray();N(42,2).CopyTo(actor,0);N(100,3).CopyTo(actor,18);N(100,3).CopyTo(actor,21);
        Send([13,224,.."Preview"u8.ToArray(),255,..actor,255]);Send([5,30,3,4,1,254,254,1,254,254,1,255]);
        var requested=false;var done=false;var writes=0;
        peer.Written=frame=>
        {
            var body=RechargedSession.Transform(frame.AsSpan(2),9,false);if(body[0]!=17 || body[1]!=22)return;
            writes++;Check(EoWire.Number(body.AsSpan(3,1))==1 && EoWire.Number(body.AsSpan(4,2))==960,"current request on existing writer");
            if(mode!="timeout")Send(mode=="malformed"?[3,113,2]:[3,113,..Payload()]);
        };
        void Update(RechargedWorldState w)
        {
            if(!w.Entered || done)return;
            if(!requested){requested=true;Check(w.RequestItemLookup(960) && !w.RequestItemLookup(1),"serialized read only request");return;}
            if(w.ItemLookupPending){if(mode=="timeout" && writes==1 && clock.GetTimestamp()<16000)clock.AdvanceTo(16000);return;}
            Check(writes==1,"one packet, no retry");
            if(mode=="normal")Check(w.ItemLookupReply?.ItemId==960 && w.ItemLookupReply.Details.Found.Count==1,"matching server result");
            else
            {
                Check(w.ItemLookupReply is null && w.ItemLookupStatus is not null && !w.RequestItemLookup(1),"uncertain lookup blocks ambiguous late reply attribution");
                w.Apply([3,113,..Payload()]);Check(w.ItemLookupReply is null,"late result not attributed to a new item");
            }
            Check(w.Player?.Name=="Preview" && !w.MovePending && !w.ChatPending,"lookup leaves game actions intact");done=true;stop.Cancel();
        }
        try{await world.RunAsync(peer,session,new RechargedWelcome(1,21,0,0,164){SessionId=42},Update,stop.Token,tick:Update);}
        catch(OperationCanceledException)when(done){}
        Check(done,"fixture completed");return checks;
    }
}
