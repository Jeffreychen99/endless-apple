using System.Text.Json;
using Endless.Apple.Protocol;
using Endless.Apple.Playtest;
using Endless.Apple.World;

internal static partial class WorldInteractionTests
{
    public static async Task<int> RunConcurrentMarketAsync()
    {
        var checks=0;void Check(bool ok,string why){if(!ok)throw new Exception("Concurrent market: "+why);checks++;}
        byte[] N(int v,int width=1)=>EoWire.Number(v,width);
        var world=new RechargedWorldState(42,equipmentType:id=>id==268?19:null);
        using var peer=new SyntheticPeerStream();using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(7));
        var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,RechargedWireVersion.Current0459);
        void Send(byte[] packet){var ids=RechargedIdentifiers0459.Outgoing(packet[0],packet[1]);packet[0]=ids.Action;packet[1]=ids.Family;peer.Receive(EoWire.Frame(RechargedSession.Transform(packet,world.Entered?20:6,true)));}
        var catalog=new NpcCatalog();var header=Enumerable.Repeat((byte)1,13).ToArray();"ENF"u8.CopyTo(header);header[10]=5;header[11]=58;
        var record=Enumerable.Repeat((byte)1,85).ToArray();record[11]=2;catalog.Append([..header,2,65,..record]);
        var map=new WorldMap("Synthetic",10,10,0,Enumerable.Range(0,14).Select(_=>(IReadOnlyList<MapTile>)Array.Empty<MapTile>()).ToArray());
        Send([13,224,.."Preview"u8.ToArray(),255,..LivingActor(4,5),255]);
        Send([241,226,..N(1,2),..N(100,2),..WorldBank.Eons.ToArray(),..N(1000,4)]);
        Send([13,220,..N(7,2),..N(1,2),..N(4),..N(6),1,255]);
        Send([2,232,2,1,1,1,1]);Send([5,30,3,4,1,254,254,1,254,254,1,255]);
        var collections=0; var attacksDuringCollection=0; var receiptSent=false;
        var started=false;var readDone=false;var writeDone=false;var done=false;var attacks=0;var reads=0;
        PlaytestController? controller=null;
        controller=new(new ItemCatalog(),catalog,line=>
        {
            using var j=JsonDocument.Parse(line);var reply=j.RootElement;
            if(!reply.TryGetProperty("id",out var id))return;
            if(id.GetInt64()==2)
            {
                Check(reply.GetProperty("status").GetString()=="received","read receives server snapshot");
                Check(reply.GetProperty("changes").GetProperty("controllerAction").GetString()=="fight","fight keeps ownership while read completes");
                Check(world.BankCash==1000 && !world.AuctionSalePending && !world.InventoryUnsupported,"read leaves cash and inventory usable");
                readDone=true;
                controller!.Enqueue(new(3,"market-write",Section:"auction-collect-all",MapId:world.CurrentMapId,Index:1,Key:PlaytestController.AuctionProceedsBatchKey(world)));return;
            }
            if(id.GetInt64()==3)
            {
                Check(reply.GetProperty("status").GetString()=="confirmed","collection completes during combat");
                Check(collections==1 && world.BankCash==1122 && attacksDuringCollection>0,"one collection and confirmed balance with an attack before receipt");
                Check(!world.AuctionSalePending && !world.InventoryUnsupported,"rejected write sends no inventory transfer");
                writeDone=true;return;
            }
            if(id.GetInt64()==1)
            {
                Check(readDone && writeDone && reads==2 && attacks>=2,"read completed between two attacks with no duplicate request");
                Check(reply.GetProperty("status").GetString()=="confirmed","fight completes normally");
                done=true;stop.Cancel();
            }
        },()=>stop.Cancel());
        peer.Written=frame=>
        {
            var body=RechargedSession.Transform(frame.AsSpan(2),9,false);
            if((body[0],body[1])==RechargedIdentifiers0459.Outgoing(80,54))
            {
                reads++;
                if(reads==1)Send([80,54,..N(700,4),..N(268,2),1,1,1,1,1,1,1,1,..N(20),..N(125,4),..N(0,4),.."Preview"u8.ToArray(),255]);
                else Send([80,54,..N(0,2)]);
                return;
            }
            if(body[0]==33 && body[1]==74){collections++;return;}
            if((body[0],body[1])!=RechargedIdentifiers0459.Outgoing(35,102))return;
            attacks++;
            if(attacks==1)
            {
                controller.Enqueue(new(2,"market-read",Section:"sell"));
                Send([46,220,..N(42,2),..N(7,2),51,..N(10,4),1,1]);
            }
            else if(collections>0 && !receiptSent)
            {
                attacksDuringCollection++;receiptSent=true;
                Send([2,54,..N(122,4),..N(1122,4)]);
            }
            else if(writeDone)
            {
                Send([46,220,..N(42,2),..N(7,2),1,..N(100,4),1,2]);Send([2,232,12,1,1,1,1]);
            }
        };
        void Tick(RechargedWorldState w)
        {
            if(!w.Entered || w.Player is null || w.Experience is null)return;
            if(!started){started=true;controller.Enqueue(new(1,"fight",MapId:w.CurrentMapId,Target:7,HuntContinuation:true));}
            controller.Tick(w,map);
        }
        try{await world.RunAsync(peer,session,new RechargedWelcome(1,21,0,0,164){SessionId=42},Tick,stop.Token,tick:Tick);}
        catch(OperationCanceledException)when(done){}
        catch(OperationCanceledException){throw new Exception($"Overlap timeout: started={started} attacks={attacks} reads={reads} collections={collections} pending={world.AuctionSalePending} status={world.AuctionSaleStatus} receipt={receiptSent} fightReady={world.CanRepeatAttack} hp={world.Player?.Hp}");}
        Check(done,"bounded concurrent controller fixture completes");return checks;
    }
}
