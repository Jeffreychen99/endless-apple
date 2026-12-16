using Endless.Apple.Protocol;
using Endless.Apple.World;

internal static class SpawnRegistrationTests
{
    private static byte[] N(int value,int width)=>EoWire.Number(value,width);

    internal static async Task<int> RunAsync()
    {
        int checks=0;
        foreach(var mode in new[]{"register","close","current","unaffordable","wrong-id","scene-changed"})
            checks+=await Run(mode);
        return checks;
    }

    internal static int CheckMap(string root)
    {
        var map=WorldMap.Load(File.ReadAllBytes(Path.Combine(root,"data","maps","00015.emf")));
        if(map.SpawnPoint!=new MapSpawnPoint(2,30,41))
            throw new Exception("Aeven spawnpoint header shifted.");
        var art=new WorldArtwork(root){DesktopEnvironmentEffects=true};
        var marker=art.Scenery(map).Single(s=>s.Layer==4 && s.Tile is {X:30,Y:41,Graphic:2515});
        if(marker.Target!=WorldPicking.ObjectTarget(30,41))
            throw new Exception("Aeven spawnpoint sprite does not receive desktop interaction.");
        return 2;
    }

    private static async Task<int> Run(string mode)
    {
        int checks=0;
        void Check(bool ok,string what){if(!ok)throw new Exception($"{mode}: {what}");checks++;}
        var point=new MapSpawnPoint(2,30,41);
        MapSpawnPoint? mapPoint=point;
        var world=new RechargedWorldState(42){SpawnPointOnMap=()=>mapPoint};
        using var peer=new SyntheticPeerStream();using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,RechargedWireVersion.Current0459);
        void Send(byte[] message)=>peer.Receive(EoWire.Frame(RechargedSession.Transform(message,world.Entered?20:6,true)));
        void Seed(byte a,byte f,byte[] body){var p=RechargedIdentifiers0459.Outgoing(a,f);Send([p.Action,p.Family,..body]);}
        var actor=Enumerable.Repeat((byte)1,52).ToArray();N(42,2).CopyTo(actor,0);N(100,3).CopyTo(actor,18);N(100,3).CopyTo(actor,21);
        Seed(13,224,[.."Preview"u8.ToArray(),255,..actor,255]);
        Seed(241,226,[..N(20,2),..N(70,2),..N(1,2),1,1,1,1,1,1,1,1,..N(100,4)]);
        Seed(5,30,[3,4,1,254,254,1,254,254,1,255]);
        int stage=0,requests=0,writes=0;
        bool done=false;
        peer.Written=frame=>
        {
            var p=RechargedSession.Transform(frame.AsSpan(2),9,false);
            if(p[1]!=47)return;
            Check(p.AsSpan(3).SequenceEqual(N(point.Id,2)),"request contains only the two-byte map point ID");
            if(p[0]==5)
            {
                requests++;
                Send([6,47,..N(mode=="register"?0:1,1),1,..N(mode=="wrong-id"?point.Id+1:point.Id,2),..N(mode=="current"?1:0,1),
                    ..N(mode=="unaffordable"?101:10,3),.."Aeven"u8.ToArray()]);
            }
            else
            {
                Check(p[0]==11 && mode=="register" && stage==2,"registration requires explicit approval");
                writes++;
                Send([11,47,1]); // incomplete reply must not settle the transaction
                Send([11,47,1,1,1,1,..N(89,4)]); // authoritative wallet, independent of local fee arithmetic
            }
        };
        void Tick(RechargedWorldState w)
        {
            int Wallet()=>w.Inventory?.Entries.FirstOrDefault(i=>i.ItemId==1)?.Amount??0;
            if(done || !w.Entered)return;
            if(stage==0)
            {
                Check(!w.RequestSpawnRegistration(point with {Id=42}) && w.RequestSpawnRegistration(point),"only a published point can be requested");
                Check(!w.RequestSpawnRegistration(point),"single pending offer");
                stage=1;
            }
            else if(stage==1 && !w.SpawnRegistrationPending)
            {
                Check(requests==1 && writes==0 && Wallet()==100,"opening is read-only");
                if(mode=="wrong-id")Check(w.SpawnRegistration is null,"mismatched point rejected");
                else
                {
                    var offer=w.SpawnRegistration??throw new Exception($"{mode}: Missing offer ({w.SpawnRegistrationNotice ?? "no notice"}).");
                    Check(offer.Name=="Aeven" && offer.Point==point && offer.NewlyDiscovered==(mode=="register"),"verified offer title and identity");
                    Check(!w.RegisterSpawn(offer with {Fee=0}),"cannot substitute a different offer");
                    if(mode=="register")
                    {
                        stage=2;
                        Check(w.RegisterSpawn(offer) && !w.RegisterSpawn(offer),"one approved commit");
                        return;
                    }
                    if(mode=="scene-changed")mapPoint=null;
                    if(mode=="close")w.CloseSpawnRegistration();
                    Check(!w.RegisterSpawn(offer),"refuse unavailable, already-current, canceled or stale offer");
                }
                done=true;stop.Cancel();
            }
            else if(stage==2 && !w.SpawnRegistrationPending)
            {
                Check(writes==1 && Wallet()==89 && w.SpawnRegistration is {IsCurrent:true,NewlyDiscovered:false},"server reply confirms point and wallet");
                done=true;stop.Cancel();
            }
        }
        try{await world.RunAsync(peer,session,new RechargedWelcome(1,15,0,0,164){SessionId=42},Tick,stop.Token,tick:Tick);}
        catch(OperationCanceledException) when(done){}
        Check(done,"bounded fixture completed");
        return checks;
    }
}
