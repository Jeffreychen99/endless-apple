using Endless.Apple.Protocol;
using Endless.Apple.Playtest;
using Endless.Apple.World;

internal static class WorldRefreshTests
{
    public static Task<int> RunAsync()=>RunCoreAsync(false);
    public static Task<int> RunPlaytestAsync()=>RunCoreAsync(true);
    private static async Task<int> RunCoreAsync(bool playtest)
    {
        var checks=0;void Check(bool ok,string why){if(!ok)throw new Exception(why);checks++;}
        var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,RechargedWireVersion.Current0458);
        var clock=new ManualTimeProvider();var world=new RechargedWorldState(42,timeProvider:clock);using var peer=new SyntheticPeerStream();using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(8));
        void Send(byte[] p){var ids=RechargedIdentifiers.Outgoing(p[0],p[1]);p[0]=ids.Action;p[1]=ids.Family;peer.Receive(EoWire.Frame(RechargedSession.Transform(p,world.Entered?20:6,true)));}
        byte[] N(int v,int width)=>EoWire.Number(v,width);
        var actor=Enumerable.Repeat((byte)1,52).ToArray();N(42,2).CopyTo(actor,0);N(100,3).CopyTo(actor,18);N(100,3).CopyTo(actor,21);
        Send([13,224,.."Preview"u8.ToArray(),255,..actor,255]);
        Send([241,226,..N(1,2),..N(100,2),..N(1,2),1,1,1,1,1,1,1,1,..N(1000,4)]);
        Send([5,30,3,4,1,254,254,1,254,254,1,255]);
        var writes=0;var started=false;var done=false;
        var attempted=false;
        var trace=new List<string>();
        var map=new WorldMap("Refresh fixture",3,3,0,Enumerable.Range(0,14).Select(_=>(IReadOnlyList<MapTile>)Array.Empty<MapTile>()).ToArray());
        var controller=new PlaytestController(new ItemCatalog(),new NpcCatalog(),line=>
        {
            if(trace.Count<20)trace.Add(line);
            using var result=System.Text.Json.JsonDocument.Parse(line);
            if(result.RootElement.GetProperty("status").GetString()=="attempted")
            {Check(writes==1,"playtest reports attempted only after the real socket write");attempted=true;}
        },()=>stop.Cancel());
        peer.Written=frame=>
        {
            var p=RechargedSession.Transform(frame.AsSpan(2),9,false);
            if(p[0]!=1 || p[1]!=4)return;
            writes++;Check(p.Length==4 && p[3]==255,"official F12 wire request has only FF payload");
            Send([13,237,..N(21,2),..N(0,1),..N(2,1),255]);
        };
        void Update(RechargedWorldState w)
        {
            if(!w.Entered || done)return;
            if(playtest)controller.Tick(w,map);
            if(!started)
            {
                started=true;w.Harvest.Begin(0,w.Player!,w.SceneRevision,Environment.TickCount64);
                Check(!w.RequestWorldRefresh(),"active harvest cannot be interrupted by refresh");w.Harvest.Cancel();
                Check(w.WorldRefreshCooldownRemainingMilliseconds==0,"no cooldown before an accepted request");
                if(playtest)
                {
                    Check(controller.Enqueue(new(1,"refresh",MapId:21)),"refresh command admitted");
                    // The virtual clock is intentionally frozen while checking the
                    // cooldown. Dispatch now instead of waiting for a timed tick.
                    controller.Tick(w,map);
                }
                else Check(w.RequestWorldRefresh() && !w.RequestWorldRefresh(),"one queued read, no duplicate request");
                return;
            }
            if(w.ResourceAmount(0)!=2)return;
            if(playtest && !attempted)return;
            Check(writes==1 && w.WorldRefreshRequestsSent==1 && !w.WorldRefreshPending,"write confirmation is separate from snapshot arrival");
            Check(w.WorldRefreshCooldownRemainingMilliseconds==10000,"accepted refresh starts the ten-second button cooldown");
            Check(!w.RequestWorldRefresh(),"repeated refresh is rate limited");
            clock.AdvanceTo(9999);Check(w.WorldRefreshCooldownRemainingMilliseconds==1 && !w.RequestWorldRefresh(),"cooldown remains blocked at 9999ms");
            clock.AdvanceTo(10000);Check(w.WorldRefreshCooldownRemainingMilliseconds==0,"button becomes ready at ten seconds");
            Check(w.BankCash==1000 && w.Inventory!.Entries.Count==1,"refresh does not fabricate rewards or change cash");
            done=true;stop.Cancel();
        }
        try{await world.RunAsync(peer,session,new RechargedWelcome(1,21,0,0,164){SessionId=42},Update,stop.Token,tick:Update);}
        catch(OperationCanceledException)when(stop.IsCancellationRequested){}
        Check(done,"refresh fixture completed: "+string.Join(";",trace));return checks;
    }
}
