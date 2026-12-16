using Endless.Apple.Protocol;
using Endless.Apple.World;
using Endless.Apple.Playtest;
using System.Text.Json;

internal static class JournalControlTests
{
    public static async Task<int> RunAsync()
    {
        var checks=0;
        foreach(var join in new[]{false,true})checks+=await Session(join);
        return checks;
    }
    private static async Task<int> Session(bool join)
    {
        var checks=0;void Check(bool value,string why){if(!value)throw new Exception("Journal control: "+why);checks++;}
        byte[] N(int value,int width)=>EoWire.Number(value,width);
        var world=new RechargedWorldState(42);
        using var peer=new ChatTests.Peer();using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,RechargedWireVersion.Current0458);
        void Send(byte[] body){var ids=RechargedIdentifiers.Outgoing(body[0],body[1]);body[0]=ids.Action;body[1]=ids.Family;peer.Receive(EoWire.Frame(RechargedSession.Transform(body,world.Entered?20:6,true)));}
        var actor=Enumerable.Repeat((byte)1,52).ToArray();N(42,2).CopyTo(actor,0);actor[2]=5;actor[3]=6;N(100,3).CopyTo(actor,18);N(100,3).CopyTo(actor,21);
        Send([13,224,.."Preview"u8.ToArray(),255,..actor,255]);Send([241,226,..N(0,2),..N(70,2),..WorldBank.Eons.ToArray(),..N(1000,4)]);
        Send([13,220,..N(7,2),..N(16,2),5,5,1,255]);Send([5,30,3,4,1,254,254,1,254,254,1,255]);
        var output=new List<string>();var controller=new PlaytestController(new ItemCatalog(),new NpcCatalog(),output.Add,()=>{});
        var map=new WorldMap("Synthetic",8,8,0,Enumerable.Range(0,14).Select(_=>(IReadOnlyList<MapTile>)Array.Empty<MapTile>()).ToArray());
        var phase=0;var reads=0;var done=false;
        peer.Written=data=>{var body=RechargedSession.Transform(data.AsSpan(2),9,false);if(body.Length>=4 && body[0]==33 && body[1]==78 && body[3]==2)reads++;};
        JsonElement? Result(){foreach(var line in output){using var doc=JsonDocument.Parse(line);if(doc.RootElement.TryGetProperty("id",out var id) && id.GetInt64()==1)return doc.RootElement.Clone();}return null;}
        void Tick(RechargedWorldState w)
        {
            if(!w.Entered)return;controller.Tick(w,map);
            if(phase==0)
            {
                phase=1;
                if(join)Check(w.RequestJournal(),"pre-existing journal read starts");
                Check(controller.Enqueue(new(1,"quest-journal",MapId:w.CurrentMapId)),"observer queued");
            }
            else if(phase==1)
            {
                Check(Result() is null,"observer waits for the in-flight server reply");
                if(reads==1){phase=2;Send([38,57,2,1,1,1,1,1,1,1,1,255,255]);}
            }
            else if(phase==2 && Result() is {} result)
            {
                Check(result.GetProperty("status").GetString()=="received","fresh journal confirmed");
                Check(reads==1,"joining does not send a duplicate request");
                Check(w.QuestJournal is not null && !w.QuestJournalPending,"server reply clears pending state");
                done=true;stop.Cancel();
            }
        }
        try{await world.RunAsync(peer,session,new RechargedWelcome(1,21,0,0,164){SessionId=42},Tick,stop.Token,tick:Tick);}
        catch(OperationCanceledException)when(done){}
        Check(done,"bounded journal fixture completes");return checks;
    }
}
