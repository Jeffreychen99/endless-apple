using Endless.Apple.Protocol;
using Endless.Apple.World;
using Endless.Apple.Playtest;
using System.Text.Json;
internal static class PlaytestDropControlTests
{
    public static async Task<int> RunAsync()
    {
        var checks=0;
        foreach(var mode in new[]{"valid","adjacent","distant","partial-target","stale-key","zero-quantity"})checks+=await Session(mode);
        return checks;
    }
    private static async Task<int> Session(string mode)
    {
        var checks=0;void Check(bool ok,string why){if(!ok)throw new Exception("Drop control "+mode+": "+why);checks++;}
        byte[] N(int value,int width)=>EoWire.Number(value,width);
        var item=ItemDescriptor.Parse([..N(2,2),1,1,1,1,1,1,1,1]);
        var world=new RechargedWorldState(42);
        using var peer=new ChatTests.Peer();using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,RechargedWireVersion.Legacy0457);
        void Send(byte[] b)=>peer.Receive(EoWire.Frame(RechargedSession.Transform(b,world.Entered?20:6,true)));
        var actor=Enumerable.Repeat((byte)1,52).ToArray();N(42,2).CopyTo(actor,0);actor[2]=5;actor[3]=6;N(100,3).CopyTo(actor,18);N(100,3).CopyTo(actor,21);
        Send([13,224,.."Preview"u8.ToArray(),255,..actor,255]);Send([241,226,..N(20,2),..N(70,2),..item.ToArray(),..N(10,4)]);
        Send([5,30,3,4,1,254,254,1,254,254,1,255]);
        var output=new List<string>();var controller=new PlaytestController(new ItemCatalog(),new NpcCatalog(),output.Add,()=>{});
        var map=new WorldMap("Synthetic",8,8,0,Enumerable.Range(0,14).Select(_=>(IReadOnlyList<MapTile>)Array.Empty<MapTile>()).ToArray());
        var phase=0;var writes=0;var done=false;
        JsonElement? Result(long wanted){foreach(var line in output){using var d=JsonDocument.Parse(line);if(d.RootElement.TryGetProperty("id",out var id) && id.GetInt64()==wanted)return d.RootElement.Clone();}return null;}
        peer.Written=data=>
        {
            var b=RechargedSession.Transform(data.AsSpan(2),9,false);if(b[0]!=44 || b[1]!=100)return;
            writes++;Check(b.AsSpan(3,10).SequenceEqual(item.ToArray()) && EoWire.Number(b.AsSpan(13,3))==2,"exact descriptor and quantity written");
            Check(world.Inventory!.Entries.Single().Amount==10,"inventory is not predicted");
            Send([44,100,..item.ToArray(),..N(2,4),..N(8,4),..N(81,2),..N(mode=="adjacent"?5:4,1),..N(5,1),..N(18,2),..N(70,2)]);
        };
        void Tick(RechargedWorldState w)
        {
            if(!w.Entered)return;controller.Tick(w,map);
            if(phase==0){phase=1;controller.Enqueue(new(1,"observe",Section:"inventory"));}
            else if(phase==1 && Result(1) is {} observed)
            {
                phase=2;var key=observed.GetProperty("changes").GetProperty("items")[0].GetProperty("key").GetString();
                Check(controller.Enqueue(new(2,"drop",MapId:w.CurrentMapId,Key:mode=="stale-key"?"stale":key,Target:2,Index:mode=="zero-quantity"?0:2,X:mode is "adjacent" or "partial-target"?5:mode=="distant"?7:null,Y:mode is "adjacent" or "distant"?5:null)),"one explicit command admitted");
            }
            else if(phase==2 && Result(2) is {} result)
            {
                var valid=mode is "valid" or "adjacent";Check(result.GetProperty("status").GetString()==(valid?"confirmed":"rejected"),"authoritative result classified");
                Check(writes==(valid?1:0),"no duplicate or invalid write");
                Check(w.Inventory!.Entries.Single().Amount==(valid?8:10) && !w.DropPending && !w.InventoryUnsupported,"stock reconciles only after receipt");
                done=true;stop.Cancel();
            }
        }
        try{await world.RunAsync(peer,session,new RechargedWelcome(1,15,0,0,164){SessionId=42},Tick,stop.Token,tick:Tick);}
        catch(OperationCanceledException)when(done){}
        Check(done,"bounded fixture completes");return checks;
    }
}
