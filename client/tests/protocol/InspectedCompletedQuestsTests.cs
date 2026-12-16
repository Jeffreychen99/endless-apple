using Endless.Apple.Protocol;

internal static class InspectedCompletedQuestsTests
{
    internal static async Task<int> RunAsync()
    {
        var checks=0;
        void Check(bool condition,string message){if(!condition)throw new Exception(message);checks++;}
        byte[] Num(int value,int width)=>EoWire.Number(value,width);
        var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,RechargedWireVersion.Current0459);
        using var peer=new SyntheticPeerStream();
        using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var world=new RechargedWorldState(42);
        void Send(byte[] raw)=>peer.Receive(EoWire.Frame(RechargedSession.Transform(raw,world.Entered?20:6,true)));
        void Seed(byte action,byte family,byte[] body)
        {
            var wire=RechargedIdentifiers0459.Outgoing(action,family);
            Send([wire.Action,wire.Family,..body]);
        }
        var actor=Enumerable.Repeat((byte)1,52).ToArray();
        Num(42,2).CopyTo(actor,0);Num(100,3).CopyTo(actor,18);Num(100,3).CopyTo(actor,21);
        Seed(13,224,[.."Preview"u8.ToArray(),255,..actor,255]);
        Seed(241,226,[..Num(0,2),..Num(70,2)]);
        Seed(5,30,[3,4,1,254,254,1,254,254,1,255]);
        var profile=Enumerable.Repeat((byte)1,301).ToArray();
        Num(42,2).CopyTo(profile,0);
        var stage=0;
        peer.Written=frame=>
        {
            var body=RechargedSession.Transform(frame.AsSpan(2),9,false);
            if(body[0]!=30 || body[1]!=53)return;
            Check(body.AsSpan(3).SequenceEqual((byte[])[..Num(42,2),..Num(0,1)]),"official request carries inspected player short and mode zero");
            Send([30,53,..Num(44,2),..Num(0,1),..Num(99,2)]);
            Send([30,53,..Num(42,2),..Num(0,1),..Num(8,2),..Num(5,2),..Num(8,2)]);
        };
        void Update(RechargedWorldState state)
        {
            if(!state.Entered)return;
            if(stage==0)
            {
                stage=1;
                Send([2,53,.."Preview"u8.ToArray(),255,255,255,255,255,255,255,255,..profile]);
            }
            else if(stage==1 && state.Paperdoll is {PlayerId:42})
            {
                Check(!state.RequestInspectedCompletedQuests(44),"quest list requires the selected paperdoll");
                Check(state.RequestInspectedCompletedQuests(42) && !state.RequestInspectedCompletedQuests(42),"one request queues for the selected player");
                stage=2;
            }
            else if(stage==2 && state.InspectedQuestHistory is {} result)
            {
                Check(result.PlayerId==42 && result.QuestIds.SequenceEqual(new[]{8,5,8}),"only matching response populates ordered results");
                Check(state.QuestHistory is null && state.InspectedQuestHistoryStatus is null,"remote quest result does not change personal history");
                stage=3;stop.Cancel();
            }
        }
        try{await world.RunAsync(peer,session,new RechargedWelcome(1,21,0,0,164){SessionId=42},Update,stop.Token,tick:Update);}
        catch(OperationCanceledException) when(stage==3){}
        Check(stage==3,"synthetic inspected completed-quest exchange completed");
        return checks;
    }
}
