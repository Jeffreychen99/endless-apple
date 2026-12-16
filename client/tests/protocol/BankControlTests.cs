using Endless.Apple.Protocol;
using Endless.Apple.World;
using Endless.Apple.Playtest;
using System.Text.Json;

internal static class BankControlTests
{
    private static byte[] N(int n,int w)=>EoWire.Number(n,w);
    public static async Task<int> RunAsync(string root)
    {
        var checks=0;
        foreach(var mode in new[]{"valid","stale","overspend"})checks+=await Session(root,mode);
        return checks;
    }
    private static async Task<int> Session(string root,string mode)
    {
        var checks=0;void Check(bool v,string why){if(!v)throw new Exception($"Bank control {mode}: {why}");checks++;}
        var world=new RechargedWorldState(42);using var peer=new ChatTests.Peer();using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,RechargedWireVersion.Current0458);
        void Send(byte[] body){var ids=RechargedIdentifiers.Outgoing(body[0],body[1]);body[0]=ids.Action;body[1]=ids.Family;peer.Receive(EoWire.Frame(RechargedSession.Transform(body,world.Entered?20:6,true)));}
        var actor=Enumerable.Repeat((byte)1,52).ToArray();N(42,2).CopyTo(actor,0);actor[2]=5;actor[3]=6;N(100,3).CopyTo(actor,18);N(100,3).CopyTo(actor,21);
        Send([13,224,.."Preview"u8.ToArray(),255,..actor,255]);Send([241,226,..N(0,2),..N(70,2),..WorldBank.Eons.ToArray(),..N(1000,4)]);
        Send([13,220,..N(7,2),..N(16,2),5,5,1,255]);Send([5,30,3,4,1,254,254,1,254,254,1,255]);
        var outputs=new List<string>();var controller=new PlaytestController(ItemCatalog.Load(root),NpcCatalog.Load(root),outputs.Add,()=>{});
        var map=new WorldMap("Bank",8,8,0,Enumerable.Range(0,14).Select(_=>(IReadOnlyList<MapTile>)Array.Empty<MapTile>()).ToArray());
        var phase=0;var opens=0;var transfers=0;var done=false;
        peer.Written=data=>
        {
            var b=RechargedSession.Transform(data.AsSpan(2),9,false);if(b[1]!=62)return;
            if(b[0]==31){opens++;Send(P2Tests.BankListing());return;}
            transfers++;Check(b[0]==17 && EoWire.Number(b.AsSpan(7,4))==40,"explicit withdrawal amount");
            Send([2,239,..N(1,1),..N(1040,4),..N(460,4),..N(0,4)]);
        };
        JsonElement? Result(long id)
        {
            foreach(var line in outputs){using var doc=JsonDocument.Parse(line);if(doc.RootElement.TryGetProperty("id",out var value) && value.GetInt64()==id)return doc.RootElement.Clone();}
            return null;
        }
        void Tick(RechargedWorldState w)
        {
            if(!w.Entered)return;controller.Tick(w,map);
            if(phase==0){phase=1;controller.Enqueue(new(1,"bank-open",Target:7,MapId:w.CurrentMapId));}
            else if(phase==1 && Result(1) is {} opened)
            {
                Check(opened.GetProperty("status").GetString()=="received","bank listing observed: "+opened.ToString());
                var key=opened.GetProperty("changes").GetProperty("bank").GetProperty("key").GetString();Check(key is not null,"fresh key exposed");
                phase=2;controller.Enqueue(new(2,"bank-withdraw",Index:mode=="overspend"?501:40,MapId:w.CurrentMapId,Key:mode=="stale"?"stale":key));
            }
            else if(phase==2 && Result(2) is {} result)
            {
                var valid=mode=="valid";Check(result.GetProperty("status").GetString()==(valid?"confirmed":"rejected"),"confirmed result or rejection");
                Check(opens==1 && transfers==(valid?1:0),"no stale or excessive mutation");
                Check(w.BankCash==(valid?1040:1000) && w.Bank?.Balance==(valid?460:500),"server balances preserved/applied");done=true;stop.Cancel();
            }
        }
        try{await world.RunAsync(peer,session,new RechargedWelcome(1,21,0,0,164){SessionId=42},Tick,stop.Token,tick:Tick);}
        catch(OperationCanceledException)when(done){}
        Check(done,"bounded fixture complete");return checks;
    }
}
