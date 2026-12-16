using System.Text.Json;
using Endless.Apple.Protocol;
using Endless.Apple.Playtest;
using Endless.Apple.World;

internal static partial class WorldInteractionTests
{
    public static async Task<int> RunMiningGuardAsync()
    {
        var checks=0;
        foreach(var phase in new[]{"unknown-resource","snapshot-zero","empty-resource","arrival","turn","first-swing","ongoing","ongoing-low","clear","low-health","safe-stop","local-rest","local-rest-stop","wood","harvest-departure","work-recovery","resource-recovery","learned-rest","lure-pace"})
        {
            var world=new RechargedWorldState(42);
            var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,RechargedWireVersion.Legacy0457);
            using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(4));
            using var stream=new PeerStream();
            byte[] N(int n,int size)=>EoWire.Number(n,size);
            void Send(byte[] body,int key=6)=>stream.Receive(EoWire.Frame(RechargedSession.Transform(body,key,true)));
            byte[] Guardian(int x,int y)=>[13,220,..N(7,2),..N(1,2),..N(x,1),..N(y,1),1,255];
            var header=Enumerable.Repeat((byte)1,13).ToArray();"ENF"u8.CopyTo(header);header[10]=5;header[11]=58;
            var record=Enumerable.Repeat((byte)1,85).ToArray();record[11]=3;
            var catalog=new NpcCatalog();catalog.Append([..header,2,65,..record]);
            if(catalog.Type(1)!=2)throw new Exception("Mining fixture requires an aggressive guardian");
            var itemHeader=(byte[])header.Clone();"EIF"u8.CopyTo(itemHeader);
            var item=Enumerable.Repeat((byte)1,78).ToArray();item[3]=11;item[4]=phase=="wood"?(byte)16:(byte)15;
            var items=new ItemCatalog();items.Append([..itemHeader,2,65,..item]);
            var map=new WorldMap("Budgeted mining",12,12,0,Enumerable.Range(0,14).Select(_=>(IReadOnlyList<MapTile>)Array.Empty<MapTile>()).ToArray())
                {Resources=[new(0,5,5,phase=="wood"?5:3)]};
            if(phase is "local-rest" or "local-rest-stop")map=map with {RestrictedTiles=Enumerable.Range(0,10).Select(y=>(5,y)).ToHashSet()};
            var actor=LivingActor();N(1,2).CopyTo(actor,40);
            if(phase=="learned-rest")N(30,3).CopyTo(actor,18);
            byte[] descriptor=[..N(20,2),..Enumerable.Repeat((byte)1,8)];
            Send([13,224,65,255,..actor,255]);
            Send(Guardian(phase is "local-rest" or "local-rest-stop"?7:phase=="safe-stop"?20:phase=="arrival"?4:10,phase=="safe-stop"?20:phase=="arrival"?7:5));
            Send([241,226,..N(10,2),..N(70,2),..descriptor,..N(2,4)]);
            Send([5,30,3,4,1,254,254,1,254,254,1,255]);
            var queued=false;var injected=false;var done=false;var attacks=0;var localRestStarted=0L;var stopRequested=false;
            stream.Written=bytes=>
            {
                var body=RechargedSession.Transform(bytes.AsSpan(2),9,false);
                if(phase=="resource-recovery" && body.Length>=6 && body[0]==21 && body[1]==206)
                {Send([2,206,body[4],body[5],1],20);return;}
                if(body.Length<2 || body[0]!=35 || body[1]!=102)return;
                attacks++;
                if(phase is "ongoing" or "ongoing-low" && attacks==1)
                {
                    injected=true;
                    if(phase=="ongoing-low"){var hurt=(byte[])actor.Clone();N(24,3).CopyTo(hurt,18);Send([13,224,65,255,..hurt,255],20);}
                    Send(Guardian(4,7),20);
                }
                else
                {
                    if(phase=="harvest-departure"){world.Apply([22,237,1,1]);world.Apply(Guardian(4,6));}
                    Send([42,237,..descriptor,1,..N(11,2),..N(70,2)],20);
                }
            };
            PlaytestController? controllerForRecovery=null;
            var controller=new PlaytestController(items,catalog,line=>
            {
                using var result=JsonDocument.Parse(line);var r=result.RootElement;
                if(!r.TryGetProperty("id",out var id))
                {
                    if(r.TryGetProperty("status",out var gatherStatus) && gatherStatus.GetString()=="mining-gather-summary")
                    {
                        if(r.GetProperty("strikes").GetInt64()!=world.AttackPacketsSent)
                            throw new Exception("Gather strike measurement differs from transmitted attacks.");
                        if(r.GetProperty("confirmedOre").GetInt32()==1 && world.AttackPacketsSent<1)
                            throw new Exception("Gather claimed a measured ore without transmitting a strike.");
                    }
                    if(phase is "work-recovery" or "resource-recovery" && r.TryGetProperty("cause",out var handoff) && handoff.GetString()=="work-handoff")
                    {
                        if(phase=="resource-recovery" && world.ResourceAmounts.GetValueOrDefault(0)<=0)throw new Exception("Availability recovery handed off before a resource returned.");
                        if(world.MovePending || attacks!=0 || phase=="work-recovery" && (world.Player!.X,world.Player.Y)!=(4,5))throw new Exception("Work escape did not settle before handoff.");
                        done=true;stop.Cancel();
                    }
                    if(phase=="harvest-departure" && r.TryGetProperty("cause",out var departure) && departure.GetString()=="harvest-departure")
                    {if(!injected)throw new Exception("Departed before confirming the harvest.");done=true;stop.Cancel();}
                    if(phase=="local-rest" && r.TryGetProperty("status",out var retreat) && retreat.GetString()=="retreating")
                        throw new Exception("Mining local rest was contradicted by the idle danger guard.");
                    if(phase=="local-rest-stop" && r.TryGetProperty("status",out var earlyProof) && earlyProof.GetString()=="safe-stop-confirmed")throw new Exception("Safe shutdown accepted a local rest site with nearby threats.");
                    if(phase=="safe-stop" && r.TryGetProperty("status",out var proof) && proof.GetString()=="safe-stop-confirmed")
                    {
                        if(r.GetProperty("mapId").GetInt32()!=55 || r.GetProperty("hp").GetInt32()<=0 || world.MovePending)
                            throw new Exception("Safe-stop proof lacks authoritative settled living state.");
                        done=true;
                    }
                    if(r.TryGetProperty("status",out var status) && status.GetString()=="mining-phase")
                    {
                        if(phase=="first-swing"){injected=true;world.Apply(Guardian(4,7));}
                        if(phase=="low-health")
                        {injected=true;var hurt=(byte[])actor.Clone();N(24,3).CopyTo(hurt,18);world.Apply([13,224,65,255,..hurt,255]);}
                    }
                    return;
                }
                if(phase=="lure-pace")
                {
                    var paced=r.GetProperty("changes");
                    if(paced.ValueKind!=JsonValueKind.Object || !paced.TryGetProperty("available",out _)
                        || paced.GetProperty("stage").GetString()!="pace" || paced.GetProperty("guardians").GetArrayLength()!=1)
                        throw new Exception("Public pacing observation lacks coherent guardian geometry.");
                    injected=true;done=true;stop.Cancel();return;
                }
                if(phase=="learned-rest")
                {
                    if(id.GetInt64()==1)
                    {
                        injected=true;var learnedBits=new byte[(map.Width*map.Height+7)/8];var tile=5*map.Width+4;
                        learnedBits[tile/8]|=(byte)(1<<(tile%8));
                        controllerForRecovery!.Enqueue(new(2,"observe",MapId:55,Section:"mining-memory",MiningPursuitBits:new(){{1,Convert.ToHexString(learnedBits)}}));
                    }
                    else if(id.GetInt64()==2)controllerForRecovery!.Enqueue(new(3,"observe",Section:"rest-site"));
                    else
                    {
                        if(!r.GetProperty("changes").GetProperty("safe").GetBoolean() || world.Player!.Hp!=30 || world.MovePending)
                            throw new Exception("Learned safe ground did not permit settled low-health recovery.");
                        done=true;stop.Cancel();
                    }
                    return;
                }
                if(phase is "work-recovery" or "resource-recovery")
                {
                    if(id.GetInt64()==1){injected=true;controllerForRecovery!.Enqueue(new(2,"recover",MapId:55,MiningResumeHp:30,RecoveryIntent:phase=="resource-recovery"?"resources":"work"));}
                    else if(r.GetProperty("status").GetString()!="recovering")throw new Exception("Work recovery was rejected: "+line);
                    return;
                }
                if(id.GetInt64()!=1)return;
                if(phase is "local-rest" or "local-rest-stop"){injected=r.GetProperty("status").GetString()=="observed";return;}
                if(phase is "low-health" or "ongoing-low")
                {
                    if(r.GetProperty("reasonCode").GetString()!="health-low" || attacks!=(phase=="ongoing-low"?1:0))
                        throw new Exception("Mining health reserve failed before the first tool attack: "+line);
                }
                else if(phase=="empty-resource")
                {
                    injected=true;var expected="resource-depleted";
                    if(r.GetProperty("reasonCode").GetString()!=expected || attacks!=0 || world.MovePending)
                        throw new Exception("Unavailable resource triggered a mining action: "+line);
                }
                else if(phase=="arrival")
                {
                    if(r.GetProperty("reasonCode").GetString()!="mining-node-guarded" || attacks!=0 || world.Inventory?.Entries.Single().Amount!=2)
                        throw new Exception("Mining continued with a guardian inside the ore clearance radius: "+line);
                }
                else if(r.GetProperty("status").GetString()!="confirmed" || attacks!=(phase=="ongoing"?2:1) || world.Inventory?.Entries.Single().Amount!=3)
                    throw new Exception("Healthy budgeted mining was cancelled by proximity or lacked an authoritative reward: "+line);
                if(phase=="harvest-departure"){injected=true;return;}
                done=true;stop.Cancel();
            },()=>{if(phase=="safe-stop" && !done)throw new Exception("Host stopped before emitting safety proof.");stop.Cancel();});
            controllerForRecovery=controller;
            void Tick(RechargedWorldState state)
            {
                if(!state.Entered || state.Player is not {} player)return;
                if(!queued){if(phase=="empty-resource")world.Apply([22,237,1,1]);else if(phase=="snapshot-zero")world.Apply([13,237,..N(55,2),1,1,255]);else if(phase=="unknown-resource")world.Apply([13,237,..N(55,2)]);else world.ResourceAmounts.TryAdd(0,1);queued=true;if(phase=="lure-pace")controller.Enqueue(new(1,"observe",Target:0,X:4,Y:5,Section:"mining-lure-pace"));else if(phase=="safe-stop")controller.RequestSafeStop();else if(phase is "local-rest" or "local-rest-stop" or "work-recovery" or "resource-recovery" or "learned-rest"){if(phase=="resource-recovery")world.Apply([22,237,1,1]);localRestStarted=Environment.TickCount64;controller.Enqueue(new(1,"observe",Section:"mining-status"));}else controller.Enqueue(new(1,"mine",X:4,Y:5,Target:0,MapId:55,GatherReserveHp:25,ResourceTypes:phase=="wood"?[5]:[3]));}
                if(phase=="turn" && player.Direction==3 && !injected)
                {injected=true;state.Apply(Guardian(4,7));}
                if(phase=="local-rest-stop" && injected && !stopRequested){stopRequested=true;controller.RequestSafeStop();}
                if(phase=="resource-recovery" && queued && Environment.TickCount64-localRestStarted>=300)world.Apply([22,237,1,2]);
                controller.Tick(state,map);
                if(phase=="local-rest-stop" && stopRequested && state.MovePending)
                {done=true;stop.Cancel();}
                if(phase=="local-rest" && Environment.TickCount64-localRestStarted>=1200)
                {
                    if(!injected || (state.Player!.X,state.Player.Y)!=(4,5) || attacks!=0)throw new Exception("Local mining rest moved or attacked despite verified separation.");
                    done=true;stop.Cancel();
                }
            }
            try{await world.RunAsync(stream,session,new RechargedWelcome(1,55,1,2,100){SessionId=42},Tick,stop.Token,(_,_)=>true,tick:Tick);}
            catch(OperationCanceledException)when(stop.IsCancellationRequested){}
            if(!done || phase is not ("arrival" or "clear" or "safe-stop" or "wood" or "unknown-resource" or "snapshot-zero") && !injected)throw new Exception("Budgeted mining fixture did not reach its intended phase: "+phase);
            checks+=2;
        }
        checks+=await PlaytestScenario(false,refusedMove:true,replanRefused:true);
        return checks;
    }
}
