using Endless.Apple.Protocol;
using Endless.Apple.Playtest;
using Endless.Apple.World;
using System.Threading.Channels;

internal static partial class WorldInteractionTests
{
    private static byte[] LivingActor(int x=4,int y=5)
    {
        var actor=Enumerable.Repeat((byte)1,52).ToArray();
        EoWire.Number(42,2).CopyTo(actor,0);EoWire.Number(x,1).CopyTo(actor,2);EoWire.Number(y,1).CopyTo(actor,3);
        EoWire.Number(100,3).CopyTo(actor,18);EoWire.Number(100,3).CopyTo(actor,21);
        return actor;
    }

    public static async Task<int> RunFightAsync()
    {
        var checks=0;
        foreach(var mode in new[]{"batch-kill","batch-progress","hold-kill","hold-wait","hold-blocker","hold-overrun","hold-invalid-anchor","unknown-exp","kill","kill-no-exp","kill-hurt","kill-hurt-fast","kill-hurt-danger","kill-low-danger","kill-no-exp-danger","approach-burst","approach-refused","approach-contested","approach-contested-hurt","hurt","merchant","missing","damaged","distant","low-health","low-policy","contested","route-blocked","opportunity","commit-primary","commit-secondary","commit-stale","commit-blocked"})
        foreach(var newHit in mode=="kill-hurt-fast"?new[]{false,true}:new[]{false})
        {
            var approachOnly=mode.StartsWith("approach-");
            byte[] N(int n,int size)=>EoWire.Number(n,size);
            var world=new RechargedWorldState(42);
            var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,RechargedWireVersion.Legacy0457);
            using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(mode=="approach-refused"?10:6));using var stream=new PeerStream();
            void Send(byte[] body,int key=6)=>stream.Receive(EoWire.Frame(RechargedSession.Transform(body,key,true)));
            var catalog=new NpcCatalog();var header=Enumerable.Repeat((byte)1,13).ToArray();"ENF"u8.CopyTo(header);header[10]=5;header[11]=58;
            var record=Enumerable.Repeat((byte)1,85).ToArray();record[11]=(byte)(mode=="merchant"?6:mode.EndsWith("-danger") || mode=="hold-overrun"?3:2);catalog.Append([..header,2,65,..record]);
            if(mode is "opportunity" or "commit-secondary")catalog.Append([..header,5,72,97,114,101,..record]);
            var map=new WorldMap("Synthetic",10,10,0,Enumerable.Range(0,14).Select(_=>(IReadOnlyList<MapTile>)Array.Empty<MapTile>()).ToArray());
            if(approachOnly || mode.StartsWith("commit-") || mode is "opportunity" or "distant" or "hold-wait" or "hold-blocker")map=map with {Width=30,Height=30};
            if(mode=="route-blocked")map=map with {RestrictedTiles=Enumerable.Range(0,10).Select(y=>(2,y)).ToHashSet()};
            if(mode=="commit-blocked")map=map with {RestrictedTiles=Enumerable.Range(0,30).Select(y=>(2,y)).ToHashSet()};
            var data=Enumerable.Repeat((byte)1,52).ToArray();N(42,2).CopyTo(data,0);N(mode=="low-policy"?30:mode=="low-health"?85:100,3).CopyTo(data,18);N(100,3).CopyTo(data,21);
            Send([13,224,65,255,..data,255]);Send([13,220,..N(7,2),..N(mode=="commit-secondary"?2:1,2),(byte)(mode=="distant" || approachOnly || mode.StartsWith("commit-")?21:mode=="opportunity"?5:mode is "hold-wait" or "hold-blocker"?14:1),2,1,255]);
            // A second enemy four tiles away must stop the hold before either exit closes.
            if(mode=="hold-overrun")Send([13,220,..N(8,2),..N(1,2),5,1,1,255]);
            if(mode=="opportunity"){Send([13,220,..N(8,2),..N(2,2),1,2,1,255]);Send([13,220,..N(9,2),..N(2,2),21,3,1,255]);}
            if(mode.StartsWith("commit-"))Send([13,220,..N(8,2),..N(1,2),1,2,1,255]);
            if(mode=="commit-stale")Send([46,220,..N(99,2),..N(7,2),51,..N(1,4),1,1]);
            if(mode=="damaged")Send([46,220,..N(99,2),..N(7,2),51,..N(1,4),1,1]);
            if(mode!="unknown-exp")Send([2,232,2,1,1,1,1]);Send([5,30,3,4,1,254,254,1,254,254,1,255]);
            var writes=0;var moves=0;var originX=0;var originY=0;var queued=false;var done=false;var contestedObserved=false;var contestedRetreated=false;long handoffUntil=0;long completedAt=0;long holdQueuedAt=0;bool holdArrived=false;var recoveryHandoffStage=0;var batched=new List<byte[]>();
            PlaytestController? controller=null;
            controller=new PlaytestController(new ItemCatalog(),catalog,line=>{
                using var j=System.Text.Json.JsonDocument.Parse(line);var r=j.RootElement;
                if(!r.TryGetProperty("id",out _))
                {
                    if(mode=="hold-overrun" && recoveryHandoffStage==-1 && r.GetProperty("status").GetString()=="retreating")
                    {
                        recoveryHandoffStage=-2;
                        controller!.Enqueue(new(6,"recover",MapId:55,RecoveryIntent:"hunt",HuntContinuation:true,MinFightHp:95,CombatReserveHp:25));
                        return;
                    }
                    if(mode.EndsWith("-danger") && r.GetProperty("status").GetString()=="retreating")
                    {
                        if(completedAt==0 || Environment.TickCount64-completedAt>=1000)
                            throw new Exception("Completed/vanished hunt must report its evidence then escape without a quiet wait");
                        checks++;done=true;stop.Cancel();return;
                    }
                    if(mode=="approach-contested" && r.GetProperty("status").GetString()=="retreating")
                        throw new Exception("Unattacked lost approach target must replan instead of fleeing a distant threat");
                    if(mode=="contested" && r.GetProperty("status").GetString()=="retreating")
                    {contestedRetreated=true;done=contestedObserved;if(done)stop.Cancel();return;}
                    if((mode=="kill-hurt-fast" || mode=="approach-contested-hurt") && r.GetProperty("status").GetString()=="retreating")
                        {
                            if(newHit && handoffUntil==long.MaxValue){checks++;done=true;stop.Cancel();return;}
                            throw new Exception("Finished hunt damage triggered false idle retreat");
                        }
                    return;
                }
                if(mode=="hold-overrun" && r.GetProperty("id").GetInt64()==6)
                {
                    if(r.GetProperty("status").GetString()!="recovering")throw new Exception("Nearby attackers must retain recovery ownership");
                    checks++;recoveryHandoffStage=1;
                    batched.Add([13,220,..N(7,2),..N(1,2),7,2,1,255]);
                    batched.Add([46,220,..N(99,2),..N(8,2),1,..N(100,4),1,2]);
                    return;
                }
                if(mode=="hold-overrun" && r.GetProperty("id").GetInt64()==7)
                {
                    if(r.GetProperty("status").GetString()!="confirmed" || moves!=0 || writes!=0)
                        throw new Exception("Healthy separated hunt must reclaim recovery without replaying movement or attacks");
                    checks++;done=true;stop.Cancel();return;
                }
                if(r.GetProperty("id").GetInt64()==8)
                {
                    if(r.GetProperty("status").GetString()!="confirmed")throw new Exception("Loot handoff did not end");
                    checks++;return;
                }
                if(r.GetProperty("id").GetInt64()==7)
                {
                    var position=r.GetProperty("changes");
                    if(position.GetProperty("mode").GetString()!="explore" || position.GetProperty("position").ValueKind==System.Text.Json.JsonValueKind.Null)
                        throw new Exception("Recent defeated target must not impose an idle exploration delay");
                    checks++;done=true;stop.Cancel();return;
                }
                if(r.GetProperty("id").GetInt64()==6)
                {
                    if(r.GetProperty("changes").ValueKind!=System.Text.Json.JsonValueKind.Object)throw new Exception($"Fight {mode} observation failed: {line}");
                    if(r.GetProperty("changes").GetProperty("competitors").GetInt32()!=(mode=="contested"?1:0))throw new Exception("Competition must exclude own hits and count other attackers");
                    checks++;
                    if(mode=="kill"){controller!.Enqueue(new(7,"observe",Section:"hunt-position",OpportunityDefinitions:[1]));return;}
                    done=true;stop.Cancel();return;
                }
                if(r.GetProperty("id").GetInt64()==1)
                {
                    var selection=r.GetProperty("changes");
                    if(mode.StartsWith("commit-"))
                    {
                        var committedExpected=mode is "commit-stale" or "commit-blocked"?8:7;
                        if(selection.GetProperty("target").GetProperty("Id").GetInt32()!=committedExpected)
                            throw new Exception("Committed target was not retained/released correctly: "+mode);
                        checks++;done=true;stop.Cancel();return;
                    }
                    if(!selection.GetProperty("available").GetBoolean())throw new Exception("Hunt selector unavailable");
                    var selected=selection.GetProperty("target");
                    if(mode is "merchant" or "missing" or "damaged")
                    {if(selected.ValueKind!=System.Text.Json.JsonValueKind.Null)throw new Exception("Ineligible hunt selected");}
                    else if(selected.GetProperty("Id").GetInt32()!=(mode=="opportunity"?8:7) || selected.GetProperty("steps").GetInt32()!=(mode=="distant" || approachOnly?20:mode is "hold-wait" or "hold-blocker"?13:0))
                        throw new Exception("Adjacent hunt selection wrong");
                    checks++;return;
                }
                if(r.GetProperty("id").GetInt64()==3)
                {
                    var selected=r.GetProperty("changes").GetProperty("target");
                    if(mode=="opportunity")
                    {if(selected.GetProperty("Id").GetInt32()!=8 || selected.GetProperty("DefinitionId").GetInt32()!=2)throw new Exception("Secondary selection without primary failed");}
                    else if(selected.ValueKind!=System.Text.Json.JsonValueKind.Null)throw new Exception("Unapproved fallback selected");
                    checks++;return;
                }
                if(r.GetProperty("id").GetInt64()==4)
                {
                    var selected=r.GetProperty("changes").GetProperty("target");
                    if(mode=="opportunity")
                    {if(selected.GetProperty("Id").GetInt32()!=9 || selected.GetProperty("steps").GetInt32()<=12)throw new Exception("Idle fallback must search beyond short detour radius");}
                    else if(selected.ValueKind!=System.Text.Json.JsonValueKind.Null)throw new Exception("Excluded secondary selected");
                    checks++;return;
                }
                if(r.GetProperty("id").GetInt64()==2)
                {
                    var site=r.GetProperty("changes");
                    if(site.GetProperty("safe").GetBoolean()==(mode.EndsWith("-danger") || mode=="hold-overrun") || site.GetProperty("mapId").GetInt32()!=55)
                        throw new Exception("Healthy ordinary floor should permit local spawn waiting");
                    checks++;return;
                }
                var expected=mode=="batch-progress"?"approached":mode is "batch-kill" or "hold-kill" or "hold-wait" or "hold-blocker"?"confirmed":mode=="unknown-exp"?"rejected":mode=="approach-burst"?"approached":mode=="approach-refused"?"target-unreachable":mode is "approach-contested" or "approach-contested-hurt"?"target-unavailable":mode=="opportunity"?"opportunity":mode=="route-blocked"?"target-unreachable":mode is "kill" or "kill-no-exp" or "kill-no-exp-danger" or "kill-hurt" or "kill-hurt-fast" or "kill-hurt-danger" or "kill-low-danger" or "low-policy"?"confirmed":mode=="low-health"?"fight-not-ready":mode is "merchant" or "missing" or "damaged" or "distant"?"target-unavailable":"blocked";
                if(r.GetProperty("status").GetString()!=expected)throw new Exception("Fight result "+mode+": "+line);
                if(mode.StartsWith("hold-"))
                {
                    if(moves!=0 || mode=="hold-invalid-anchor" && writes!=0)
                        throw new Exception("Stationary combat left its anchor or attacked after an invalid anchor");
                    checks++;
                }
                if(mode=="unknown-exp")
                {
                    if(r.GetProperty("reasonCode").GetString()!="experience-unavailable" || writes!=0 || moves!=0)
                        throw new Exception("Unknown EXP refusal must have a stable code and send no attack/move");
                    checks++;done=true;stop.Cancel();return;
                }
                if(approachOnly)
                {
                    if(writes!=0 || moves!=(mode=="approach-burst"?4:1))throw new Exception("Approach burst must make bounded confirmed moves without attacking");
                    checks++;
                }
                var combat=r.GetProperty("changes").GetProperty("combat");
                if(!combat.TryGetProperty("attacks",out _) || !combat.TryGetProperty("noHealthProgressMs",out _) || combat.GetProperty("targetId").GetInt32()!=(mode=="missing"?99:mode=="hold-blocker"?8:7))throw new Exception("Missing final combat diagnostics");
                if(mode is "kill-no-exp" or "kill-no-exp-danger")
                {
                    if(!combat.GetProperty("ownKillingBlow").GetBoolean() || combat.GetProperty("experienceDelta").GetInt64()!=0)
                        throw new Exception("Zero-EXP kill requires explicit own lethal-hit evidence and retains zero reward");
                    checks++;
                }
                if(mode is "kill" or "kill-hurt" or "kill-hurt-fast" or "low-policy")
                {
                    var expectedDamage=mode is "kill-hurt" or "kill-hurt-fast"?5:0;
                    if(combat.GetProperty("fightDamage").GetInt32()!=expectedDamage || combat.GetProperty("fightLargestHit").GetInt32()!=expectedDamage || combat.GetProperty("definitionId").GetInt32()!=1)
                        throw new Exception("Per-fight damage evidence mismatch");
                    if(mode=="kill-hurt-fast" && combat.GetProperty("lastDamageMs").GetInt64()>=3000)throw new Exception("Continuous hunting retained post-kill quiet delay");
                    if(mode=="kill-hurt" && combat.GetProperty("lastDamageMs").GetInt64()<3000)throw new Exception("Benchmark lost damage quiet period");
                    checks++;
                }

                if(mode=="hold-overrun")
                {
                    recoveryHandoffStage=-1;checks++;return;
                }
                if(mode.EndsWith("-danger"))
                {
                    if(combat.GetProperty("lastDamageMs").GetInt64()>=3000)
                        throw new Exception("Threatened hunt retained the post-kill quiet wait");
                    completedAt=Environment.TickCount64;checks++;return;
                }
                checks++;
                if(mode=="opportunity" && r.GetProperty("changes").GetProperty("opportunityTarget").GetProperty("Id").GetInt32()!=8)throw new Exception("Wrong opportunistic target");
                checks++;
                if(mode is "kill-hurt-fast" or "approach-contested-hurt"){handoffUntil=Environment.TickCount64+(newHit?500:3300);return;}
                if(mode=="contested")
                {
                    if(r.GetProperty("reasonCode").GetString()!="target-contested")throw new Exception("Contested fight must retain its explicit cause");
                    // Finishing an attacked contested target deliberately retreats
                    // and cancels queued input. Query attribution independently;
                    // do not race an observation against that safety boundary.
                    var observer=new PlaytestController(new ItemCatalog(),catalog,observation=>
                    {
                        using var snapshot=System.Text.Json.JsonDocument.Parse(observation);
                        var reply=snapshot.RootElement;
                        if(!reply.TryGetProperty("id",out _))return;
                        if(reply.GetProperty("changes").GetProperty("competitors").GetInt32()!=1)throw new Exception("Confirmed competing attacker must remain observable");
                        contestedObserved=true;checks++;
                    },()=>stop.Cancel());
                    observer.Enqueue(new(6,"observe",Section:"competition",OpportunityDefinitions:[1]));observer.Tick(world,map);return;
                }
                if(mode=="kill"){controller!.Enqueue(new(6,"observe",Section:"competition",OpportunityDefinitions:[1]));return;}
                done=true;stop.Cancel();
            },()=>stop.Cancel());
            stream.Written=bytes=>{
                var b=RechargedSession.Transform(bytes.AsSpan(2),9,false);
                if(approachOnly && b[0]==21 && b[1]==206)
                {
                    moves++;
                    if(mode=="approach-refused")Send([2,206,..N(originX,1),..N(originY,1),1],20);
                    else Send([2,206,b[4],b[5],1],20);
                    if(mode=="approach-contested-hurt")
                    {var hurt=(byte[])data.Clone();N(95,3).CopyTo(hurt,18);Send([13,224,65,255,..hurt,255],20);}
                    if(mode=="approach-contested")Send([13,220,..N(9,2),..N(1,2),11,2,1,255],20);
                    if(mode is "approach-contested" or "approach-contested-hurt")Send([46,220,..N(99,2),..N(7,2),50,..N(1,4),1,1],20);
                    return;
                }
                if(b[0]!=35 || b[1]!=102)return;
                writes++;
                if(mode=="route-blocked")Send([13,220,..N(7,2),..N(1,2),5,2,1,255],20);
                else if(mode=="hurt"){var hurt=(byte[])data.Clone();N(60,3).CopyTo(hurt,18);Send([13,224,65,255,..hurt,255],20);}
                else if(mode=="batch-progress")Send([46,220,..N(42,2),..N(7,2),50,..N(100,4),1,1],20);
                else if(mode=="contested")Send([46,220,..N(99,2),..N(7,2),100,..N(1,4),1,1],20);
                else
                {
                    // Batch authoritative observations before the controller's
                    // next tick, as a delayed presentation/owner callback can.
                    void Observe(byte[] body){if(mode.EndsWith("-danger"))batched.Add(body);else Send(body,20);}
                    if(mode is "kill-hurt" or "kill-hurt-fast" || mode.EndsWith("-danger"))
                    {var hurt=(byte[])data.Clone();N(mode=="kill-low-danger"?10:95,3).CopyTo(hurt,18);Observe([13,224,65,255,..hurt,255]);}
                    if(mode.EndsWith("-danger"))Observe([13,220,..N(8,2),..N(1,2),2,1,1,255]);
                    Observe([46,220,..N(42,2),..N(mode=="hold-blocker"?8:7,2),1,..N(100,4),1,2]);
                    if(mode is not ("kill-no-exp" or "kill-no-exp-danger"))Observe([2,232,12,1,1,1,1]);
                }
            };
            void Tick(RechargedWorldState w){foreach(var body in batched)w.Apply(body);batched.Clear();if(handoffUntil>0 && Environment.TickCount64>=handoffUntil){if(newHit)
                {
                    // Complete the caller's loot handoff before simulating a new
                    // idle hit. An active handoff tolerates damage above reserve.
                    controller.Enqueue(new(8,"loot-end"));controller.Tick(w,map);
                    handoffUntil=long.MaxValue;var hurt=(byte[])data.Clone();N(90,3).CopyTo(hurt,18);Send([13,224,65,255,..hurt,255],20);
                }else{checks++;done=true;stop.Cancel();return;}}if(!w.Entered || w.Player is null || (w.Experience is null && mode!="unknown-exp"))return;
                if(mode=="hold-overrun" && recoveryHandoffStage==1)
                {
                    recoveryHandoffStage=2;
                    controller.Enqueue(new(7,"recover",MapId:55,RecoveryIntent:"hunt",HuntContinuation:true,MinFightHp:95,CombatReserveHp:25));
                }
                if(!queued && mode.StartsWith("commit-"))
                {queued=true;controller.Enqueue(new(1,"observe",Section:"hunt-target",Target:1,PreferredTarget:7,HuntContinuation:true,OpportunityDefinitions:mode=="commit-secondary"?[2]:null));controller.Tick(w,map);return;}
                if(mode is "hold-wait" or "hold-blocker" && queued && !holdArrived && Environment.TickCount64-holdQueuedAt>=500)
                {holdArrived=true;Send([13,220,..N(mode=="hold-blocker"?8:7,2),..N(1,2),1,2,1,255],20);}
                if(!queued){holdQueuedAt=Environment.TickCount64;originX=w.Player.X;originY=w.Player.Y;queued=true;controller.Enqueue(new(1,"observe",Section:"hunt-target",Target:mode=="missing"?999:1,PrimaryDefinitions:mode=="opportunity"?[1,2]:null));controller.Enqueue(new(2,"observe",Section:mode=="low-policy"?"rest-site":"wait-site",MinFightHp:mode=="low-health"?75:null));controller.Enqueue(new(3,"observe",Section:"hunt-target",Target:999,OpportunityDefinitions:[2]));controller.Enqueue(new(4,"observe",Section:"hunt-target",Target:999,OpportunityDefinitions:[2],ExcludeTargets:[8]));controller.Enqueue(new(5,"fight",Target:mode=="missing"?99:7,MapId:55,OpportunityDefinitions:mode=="opportunity"?[2]:null,MinFightHp:mode switch {"low-policy"=>25,"kill-hurt-danger" or "kill-no-exp-danger"=>97,_=>null},CombatReserveHp:mode switch {"low-policy"=>10,"kill-hurt-danger" or "kill-no-exp-danger"=>96,_=>null},HuntContinuation:mode=="kill-hurt-fast" || mode.EndsWith("-danger") || mode.StartsWith("batch-") || mode=="hold-blocker" || approachOnly,ApproachOnly:approachOnly,HoldPosition:mode.StartsWith("hold-"),X:mode.StartsWith("hold-")?(mode=="hold-invalid-anchor"?1:w.Player.X):null,Y:mode.StartsWith("hold-")?w.Player.Y:null,AttackBatchSize:mode.StartsWith("batch-")?1:null));}controller.Tick(w,map);}
            try{await world.RunAsync(stream,session,new RechargedWelcome(1,55,1,2,100){SessionId=42},Tick,stop.Token,(_,_)=>true,tick:Tick);}
            catch(OperationCanceledException)when(stop.IsCancellationRequested){}
            if(mode=="contested" && (!contestedObserved || !contestedRetreated))throw new Exception("Contested attribution and safe retreat must both complete");
            if(!done || writes!=(approachOnly || mode.StartsWith("commit-") || mode is "hold-invalid-anchor" or "hold-overrun" or "unknown-exp" or "merchant" or "missing" or "opportunity" or "damaged" or "distant" or "low-health"?0:1))throw new Exception($"Fight bound failed {mode}: done={done}, writes={writes}, completed={completedAt}, npcs={string.Join(';',world.Npcs.Select(n=>$"{n.Id}:{n.X},{n.Y}:dead={n.DiedMilliseconds is not null}:type={catalog.Type(n.DefinitionId)}"))}");checks++;
        }
        return checks;
    }

    public static Task<int> RunStalledPlaytestAsync() => PlaytestScenario(false,refusedMove:true);
    public static async Task<int> RunRoutingAsync() =>
        await RunStalledPlaytestAsync()
        + await PlaytestScenario(false,blocked:true,quietRetreat:true)
        + await PlaytestScenario(false,handoff:true)
        + await PlaytestScenario(false,journalChange:true)
        + await PlaytestScenario(false,interiorDoor:true)
        + await PlaytestScenario(false,transientBlock:true)
        + await PlaytestScenario(false,blocked:true)
        + await PlaytestScenario(false,false,true)
        + await PlaytestScenario(false,true,true)
        + await PlaytestScenario(false)
        + await PlaytestScenario(true)
        + await PlaytestScenario(false,true)
        + await PlaytestScenario(true,true);
    public static async Task<int> RunQuestDialogueAsync()=>await QuestScenario()+await QuestScenario("multiple")+await QuestScenario("warning")
        +await QuestScenario("removed")+await QuestScenario("reused")+await QuestScenario("silent")+await QuestScenario("mismatch")+await QuestScenario("malformed")+await QuestScenario("walk")+await CurrentQuestDiagnosticScenario()+await CompletedConversationScenario(false)+await CompletedConversationScenario(true);
    public static async Task<int> RunHarvestAsync()=>await HarvestScenario(false)+await HarvestScenario(true)+await HarvestScenario(false,true)+await HarvestScenario(false,false,true);
    public static async Task<int> RunAsync()=>await RunFightAsync()+await RunRoutingAsync()+await RunRemainingAsync()+await RunPickupAsync()+await RunDeathAsync()+await RunHarvestAsync()+await RunQuestDialogueAsync();
    public static async Task<int> RunRemainingAsync() =>
        await EquipmentScenario(false)
        + await EquipmentScenario(false,false,lowHealth:true)
        + await EquipmentScenario(false,false)
        + await EquipmentScenario(true)
        + await CraftScenario(false)
        + await CraftScenario(true)
        + await AbandonQuestScenario("success")
        + await AbandonQuestScenario("refused")
        + await AbandonQuestScenario("silent")
        + await AbandonQuestScenario("changed")
        + await AbandonQuestScenario("delta")
        + await AbandonQuestScenario("delta-before")
        + await ReleasedMovementScenario(true)
        + await ReleasedMovementScenario(false)
        + await MovementRecoveryScenario(true)
        + await MovementRecoveryScenario(false)
        + await MovementRecoveryScenario(true,true)
        + await MovementRecoveryScenario(true,true,true)
        + await MovementRecoveryScenario(true,false,true)
        + await QuestStateScenario()
        + await ShopScenario(false)
        + await ShopScenario(true)
        + await ShopScenario(false,true)
        + await DoorStepScenario(true)
        + await DoorStepScenario(false)
        + await DoorStepScenario(true,true);
    private static async Task<int> PlaytestScenario(bool damaged,bool current=false,bool directionalEdge=false,bool blocked=false,bool transientBlock=false,bool handoff=false,bool quietRetreat=false,bool refusedMove=false,bool replanRefused=false,bool journalChange=false,bool interiorDoor=false)
    {
        var checks=0;
        void Check(bool ok,string why){if(!ok)throw new Exception(why);checks++;}
        byte[] N(int n,int size)=>EoWire.Number(n,size);
        var world=new RechargedWorldState(42);
        var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123, current?RechargedWireVersion.Current0458:RechargedWireVersion.Legacy0457);
        using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(replanRefused?14:refusedMove?10:quietRetreat?6:4));using var stream=new PeerStream();
        void Send(byte[] body,int key=6)
        {
            if(current)
            {
                var opcode=(body[0],body[1]) switch
                {
                    (13,224)=>(12,49), (5,30)=>(5,7), (2,206)=>(2,31), (35,220)=>(30,45),
                    _=>throw new Exception("Missing explicit 0.4.58 fixture opcode")
                };
                body[0]=(byte)opcode.Item1;
                body[1]=(byte)opcode.Item2;
            }
            stream.Receive(EoWire.Frame(RechargedSession.Transform(body,key,true)));
        }
        var map=new WorldMap("Synthetic",10,10,0,Enumerable.Range(0,14).Select(_=>(IReadOnlyList<MapTile>)Array.Empty<MapTile>()).ToArray());
        if(replanRefused)map=map with {Width=30,Height=30};
        if(directionalEdge)map=map with {TileTypes=new Dictionary<(int,int),int>{[(4,6)]=2}};
        if(interiorDoor)map=map with {Portals=[new(4,6,3)],RestrictedTiles=Enumerable.Range(0,10).SelectMany(x=>Enumerable.Range(0,10).Select(y=>(x,y))).Where(p=>p.x!=4 || p.y<5 || p.y>7).ToHashSet()};
        var writes=0;var started=false;var done=false;var safetyDisconnect=false;long obstacleAt=0,readyAt=0;var obstacleCleared=false;
        var catalog=new NpcCatalog();
        if(blocked || handoff || replanRefused)
        {
            if(blocked)map=map with {Width=30,Height=30,RestrictedTiles=new HashSet<(int,int)>{(4,7)}};
            var header=Enumerable.Repeat((byte)1,13).ToArray();"ENF"u8.CopyTo(header);header[10]=5;header[11]=58;
            var record=Enumerable.Repeat((byte)1,85).ToArray();record[11]=3;
            catalog.Append([..header,2,(byte)'G',..record]);
            Send([13,220,..N(7,2),..N(1,2),..N(replanRefused?8:5,1),..N(replanRefused?8:5,1),1,255]);
        }
        PlaytestController? followupController=null;
        (byte X,byte Y)? refusedDestination=null;
        var controller=new PlaytestController(new ItemCatalog(),catalog,line=>
        {
            using var json=System.Text.Json.JsonDocument.Parse(line);var root=json.RootElement;
            if(!root.TryGetProperty("id",out var id))
            {
                Check(!handoff,"scene-ready handoff does not trigger idle retreat before the next bounded command");
                var status=root.GetProperty("status").GetString();
                Check(status is "retreating" or "safe" or "retreat-progress" or "movement-requested" or "retreat-blocked","only documented normalized safety notices are emitted");
                Check(root.GetProperty("mapId").GetInt32()==55 && root.GetProperty("hp").GetInt32()>0,"diagnostics retain the actual living scene");
                if(status=="movement-requested")Check(root.GetProperty("direction").GetInt32() is >=0 and <=3 && root.GetProperty("cause").GetString()=="escape-step","retreat movement diagnostic has bounded direction and normalized cause");
                if(status=="retreat-blocked")Check(root.GetProperty("cause").GetString()=="no-legal-escape"
                    && root.GetProperty("retreatNoRouteCount").GetInt32()>0,"blocked escape requires an actual route failure");
                if(quietRetreat && status=="safe")
                {
                    // Current policy continues escaping during recent damage, even after its source leaves view.
                    Check(writes>1 && world.Player?.Hp==90,$"retreat settles after the single observed hit without further health loss: writes={writes}, hp={world.Player?.Hp}, issue={world.NpcCombatIssue}");
                    done=true;stop.Cancel();
                }
                return;
            }
            if(blocked && id.GetInt64()==2){Check(root.GetProperty("status").GetString()=="blocked","unreachable objective is reported before retreat");return;}
            if(id.GetInt64()==1){Check(root.GetProperty("status").GetString()=="rejected","stale map action rejected before a packet is sent");return;}
            if(replanRefused && id.GetInt64()==2)
            {
                Check(root.GetProperty("status").GetString()=="blocked" && root.GetProperty("reasonCode").GetString()=="position-refused","nearby danger does not hide a settled refusal");
                Check(writes==1,"refused first step is not blindly repeated");
                // The refusal was learned with danger nearby. Let that danger leave
                // before the next command so recovery cannot supersede this route test.
                world.Apply([13,220,..N(7,2),..N(1,2),..N(29,1),..N(29,1),1,255]);
                followupController!.Enqueue(new(3,"walk",X:4,Y:7,MapId:55));return;
            }
            if(refusedMove && !replanRefused)
            {
                Check(root.GetProperty("status").GetString()=="blocked","unreached step ends promptly after reconciliation window");
                Check(writes==1,"unreached movement is never blindly replayed");
                var movement=root.GetProperty("changes").GetProperty("movement");
                Check(movement.GetProperty("settled").GetBoolean() && movement.GetProperty("cause").GetString()=="position-refused","Refused step exposes explicit settled-position evidence");
                done=true;stop.Cancel();return;
            }
            Check(root.GetProperty("status").GetString()=="arrived","headless route reports confirmed arrival despite noncritical damage");
            done=true;stop.Cancel();
        },()=>{safetyDisconnect=true;stop.Cancel();});
        followupController=controller;
        var data=Enumerable.Repeat((byte)1,52).ToArray();N(42,2).CopyTo(data,0);data[2]=5;data[3]=6;
        N(100,3).CopyTo(data,18);N(200,3).CopyTo(data,21);
        if(journalChange)Send([38,57,2,..Enumerable.Repeat((byte)1,10)]);
        Send([13,224,.."Preview"u8.ToArray(),255,..data,255]);Send([5,30,3,4,1,254,254,1,254,254,1,255]);
        if(interiorDoor)Send([21,213,..N(4,1),..N(6,1),..N(1,1)],20);
        stream.Written=bytes=>
        {
            var body=RechargedSession.Transform(bytes.AsSpan(2),9,false);
            if(body[0]==(current?60:240) && body[1]==(current?7:30))
                Check(body.AsSpan(3).SequenceEqual(new byte[]{1,5,(byte)(current?59:58),1,1}),"world confirmation advertises negotiated version");
            if(body[0]!=(current?18:21) || body[1]!=(current?31:206))return;
            writes++;
            if(refusedMove && (!replanRefused || writes==1)){refusedDestination=(body[4],body[5]);Send([2,206,5,6,1],20);return;}
            if(replanRefused && writes==2)Check((body[4],body[5])!=refusedDestination,"normal travel detours around the refused edge even with nearby enemies");
            Send([2,206,body[4],body[5],1],20);
            if(journalChange && writes==1)Send([38,57,2,..Enumerable.Repeat((byte)1,10)],20);
            if(blocked)
            {
                Check(body[4]!=6,"retreat does not move into the adjacent guardian");
                if(quietRetreat)
                {
                    if(writes==1)
                    {
                        // Deliver the hit before the far-away appearance: otherwise an earlier safe
                        // publication legitimately precedes the still-buffered damage packet.
                        Send([35,220,..N(7,2),1,2,..N(42,2),46,2,..N(10,4),1],20);
                        Send([13,220,..N(7,2),..N(1,2),..N(29,1),..N(29,1),1,255],20);
                    }
                }
                else {done=true;stop.Cancel();}
            }
            if(damaged)
            {
                // Regeneration must not hide a later hit merely because HP remains above the starting value.
                var healed=(byte[])data.Clone();healed[3]=body[5];N(120,3).CopyTo(healed,18);
                Send([13,224,.."Preview"u8.ToArray(),255,..healed,255],20);
                Send([35,220,..N(7,2),1,2,..N(42,2),56,2,..N(10,4),1],20);
            }
        };
        void Tick(RechargedWorldState w)
        {
            if(!w.Entered || w.Player is null)return;
            if(handoff && !started)
            {
                if(readyAt==0)readyAt=Environment.TickCount64;
                if(Environment.TickCount64-readyAt<400){controller.Tick(w,map);return;}
            }
            if(!started)
            {
                started=true;
                if(transientBlock){obstacleAt=Environment.TickCount64;Send([13,220,..N(7,2),..N(1,2),..N(4,1),..N(7,1),1,255],20);}
                controller.Enqueue(new(1,"walk",X:4,Y:7,MapId:99));
                controller.Enqueue(new(2,"walk",X:4,Y:7,MapId:55));
            }
            if(transientBlock && !obstacleCleared && Environment.TickCount64-obstacleAt>=600)
            {
                Check(writes==0,"temporarily occupied destination does not cause speculative movement");
                obstacleCleared=true;Send([13,220,..N(7,2),..N(1,2),..N(8,1),..N(8,1),1,255],20);
            }
            controller.Tick(w,map);
        }
        try{await world.RunAsync(stream,session,new RechargedWelcome(1,55,1,2,100){SessionId=42},Tick,stop.Token,(_,_)=>true,tick:Tick,canStep:(a,b,x,y)=>map.CanStep(a,b,x,y,world.Doors));}
        catch(OperationCanceledException)when(stop.IsCancellationRequested){}
        Check(!safetyDisconnect,"damage never disconnects the live playtest");
        Check(done && (replanRefused?writes>=3:quietRetreat?writes>=1:writes==(blocked||refusedMove?1:directionalEdge?4:2)),"headless path uses shared confirmed steps and continues toward the objective after damage");
        return checks;
    }

    private static async Task<int> EquipmentScenario(bool malformed,bool occupied=true,bool lowHealth=false)
    {
        var checks=0;
        void Check(bool ok,string why){if(!ok)throw new Exception(why);checks++;}
        byte[] N(int n,int size)=>EoWire.Number(n,size);
        byte[] Item(int id)=>[..N(id,2),1,1,1,1,1,1,1,1];
        var weapon=ItemDescriptor.Parse(Item(2));
        var world=new RechargedWorldState(42,canEquipWeapon:id=>id is 2 or 3,equipmentType:id=>id is 2 or 3?10:null);
        var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123, RechargedWireVersion.Legacy0457);
        using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(3));using var stream=new PeerStream();
        void Send(byte[] body,int key=6)=>stream.Receive(EoWire.Frame(RechargedSession.Transform(body,key,true)));
        byte[] Appearance(int equipped)
        {
            var data=Enumerable.Repeat((byte)1,52).ToArray();N(42,2).CopyTo(data,0);
            N(lowHealth?20:100,3).CopyTo(data,18);N(100,3).CopyTo(data,21);N(equipped,2).CopyTo(data,40);
            return [13,224,.."Preview"u8.ToArray(),255,..data,255];
        }
        Send(Appearance(occupied?3:0));
        Send([241,226,..N(10,2),..N(70,2),..Item(2),..N(1,4)]);
        Send([241,227,1,..Item(occupied?3:0),..Enumerable.Range(0,22).SelectMany(_=>Item(0))]);
        Send([5,30,3,4,1,254,254,1,254,254,1,255]);
        var started=false;var done=false;var writes=0;
        var controllerConfirmed=false;
        var map=new WorldMap("Equipment",12,12,0,Enumerable.Range(0,14).Select(_=>(IReadOnlyList<MapTile>)Array.Empty<MapTile>()).ToArray());
        var controller=new PlaytestController(new ItemCatalog(),new NpcCatalog(),line=>
        {
            using var json=System.Text.Json.JsonDocument.Parse(line);
            var reply=json.RootElement;
            if(!reply.TryGetProperty("id",out _))return;
            Check(reply.GetProperty("status").GetString()=="confirmed","low-health equip must complete through controller admission and ongoing guards");
            controllerConfirmed=true;
        },()=>{});
        stream.Written=bytes=>
        {
            var body=RechargedSession.Transform(bytes.AsSpan(2),9,false);
            if(body[0]==17 && body[1]==227)
            {
                writes++;
                Check(body.Length==15 && body.AsSpan(3,10).SequenceEqual(Item(2)) && body[13]==1 && body[14]==1,"equip writes full descriptor, confirmed mode, zero sublocation");
                Check(world.Inventory!.Entries.Single().ItemId==2 && world.Equipment!.Slots[0]==(occupied?3:0),"equip send does not mutate bag or equipment");
                Check(!world.RequestEquipWeapon(weapon) && !world.RequestAttack() && !world.RequestMove(0),"pending equip prevents duplicate mutation and gameplay");
                byte[] ack=[(byte)(occupied?15:22),227,..N(42,2),..Enumerable.Repeat((byte)1,21),..Item(2),..N(0,3),1,1,..N(10,2),..(occupied?Item(3).Concat(new byte[]{1,1,1}):Array.Empty<byte>())];
                Send(malformed?ack[..^1]:ack,20);
            }
            if(body[0]==1 && body[1]==227)
            {
                Check(world.EquipmentPending,"bag acknowledgement alone does not finish equipment");
                Send(Appearance(occupied?3:0),20); // An older in-flight appearance must not fail the later matching refresh.
                var profile=Enumerable.Repeat((byte)1,301).ToArray();N(42,2).CopyTo(profile,0);Item(2).CopyTo(profile,70);
                for(var slot=1;slot<23;slot++)Item(0).CopyTo(profile,70+slot*10);
                Send([2,227,.."Preview"u8.ToArray(),255,255,255,255,255,255,255,255,..profile],20);
                Send(Appearance(2),20);
            }
        };
        try
        {
            await world.RunAsync(stream,session,new RechargedWelcome(1,55,1,2,100){SessionId=42},w=>
            {
                if(w.Entered && !started)
                {
                    started=true;Check(!w.RequestEquipWeapon(ItemDescriptor.Parse(Item(4))),"nonweapon and unowned item rejected");
                    if(lowHealth)
                        controller.Enqueue(new PlaytestCommand(1,"equip",MapId:55,Key:Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(System.Text.Json.JsonSerializer.Serialize(weapon.ToArray()))))[..16]));
                    else Check(w.RequestEquipWeapon(weapon),"owned weapon can swap");
                }
                else if(started && !w.EquipmentPending && (!lowHealth || controllerConfirmed))
                {
                    done=true;
                    if(malformed)Check(w.InventoryUnsupported && w.Inventory!.Entries.Single().ItemId==2 && w.Equipment!.Slots[0]==3,"malformed confirmation preserves all item state and blocks mutations");
                    else Check(!w.InventoryUnsupported && (occupied?w.Inventory!.Entries.Single() is {ItemId:3,Amount:1}:w.Inventory!.Entries.Count==0) && w.Equipment!.Slots[0]==2 && w.Player!.Equipment[3]==2,"swap reconciles returned weapon, profile and appearance");
                    stop.Cancel();
                }
                if(lowHealth)controller.Tick(w,map);
            },stop.Token,tick:lowHealth?w=>controller.Tick(w,map):null);
        }
        catch(OperationCanceledException)when(stop.IsCancellationRequested){}
        Check(done && writes==1,"equipment finishes after one write without retry");
        return checks;
    }

    private static async Task<int> AbandonQuestScenario(string outcome)
    {
        var checks=0;
        void Check(bool value,string message){if(!value)throw new Exception(message);checks++;}
        var clock=outcome=="silent"?new ManualTimeProvider():null;
        var world=new RechargedWorldState(42,timeProvider:clock);
        var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123, RechargedWireVersion.Legacy0457);
        using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(7));using var stream=new PeerStream();
        void Send(byte[] body,int key=6)=>stream.Receive(EoWire.Frame(RechargedSession.Transform(body,key,true)));
        byte[] empty=[38,57,2,1,1,1,1,1,1,1,1,255,255];
        byte[] active=[..empty,8,254,4,254,1,.."Talk to someone."u8.ToArray(),255,1,254,1,254,1,254,255];
        world.Apply(active);
        Send([13,224,.."Preview"u8.ToArray(),255,..LivingActor(),255]);
        Send([5,30,3,4,1,254,254,1,254,254,1,255]);
        var requested=false;var writes=0;var done=false;
        stream.Written=bytes=>
        {
            var body=RechargedSession.Transform(bytes.AsSpan(2),9,false);
            if(body[0]==45 && body[1]==57)
            {
                writes++;
                Check(body.Length==5 && EoWire.Number(body.AsSpan(3,2))==7,"abandon uses Cancel action and only the short quest ID");
                Check(world.QuestJournal!.Entries.Count==1,"sending abandonment does not remove a quest locally");
                if(outcome=="refused")Send([36,3,.."Cannot cancel this quest."u8.ToArray()],20);
            }
            if(body[0]==38 && body[1]==57 && outcome!="silent")Send(outcome is "success" or "delta-before"?empty:active,20);
        };
        try
        {
            var running=world.RunAsync(stream,session,new RechargedWelcome(1,55,1,2,100){SessionId=42},state=>
            {
                if(state.Entered && !requested)
                {
                    requested=true;
                    Check(!state.RequestAbandonQuest(99,3),"unknown quest cannot be abandoned");
                    Check(!state.RequestAbandonQuest(7,4),"confirmation for stale quest state is rejected");
                    if(outcome=="delta-before")
                    {
                        state.Apply([22,57,8,254,5,254]);
                        Check(!state.RequestAbandonQuest(7,3),"known state delta blocks abandonment from retained stale objective text");
                        state.Apply(active[..^2]);
                        Check(!state.RequestAbandonQuest(7,3),"malformed replacement cannot restore stale abandonment consent");
                        state.Apply(active);
                    }
                    Check(state.RequestAbandonQuest(7,3),"active quest abandonment queues");
                    Check(!state.RequestAbandonQuest(7,3),"duplicate abandonment is gated");
                    if(outcome=="changed")state.Apply(empty);
                    if(outcome=="delta")state.Apply([22,57,8,254,5,254]);
                }
                else if(requested && state.PendingAbandonQuestId is null)
                {
                    done=true;
                    Check(state.QuestJournal!.Entries.Count==(outcome is "success" or "changed" or "delta-before"?0:1),"only authoritative journal removes abandoned entry");
                    Check(state.Inventory is null && state.Experience is null,"abandonment never invents rewards");
                    stop.Cancel();
                }
            },stop.Token);
            if(clock is not null)
                for(var now=100;now<=6000 && !running.IsCompleted;now+=100)
                {await clock.WaitForTimerDueAsync(now,stop.Token);clock.AdvanceTo(now);}
            await running;
        }
        catch(OperationCanceledException)when(stop.IsCancellationRequested){}
        Check(done && writes==(outcome is "changed" or "delta"?0:1),"abandonment completes or times out once without automatic retry");
        if(outcome=="refused")Check(world.ServerNotice=="Cannot cancel this quest.","server cancellation refusal remains visible");
        return checks;
    }
    private static async Task<int> ReleasedMovementScenario(bool release)
    {
        var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123, RechargedWireVersion.Legacy0457);
        var world=new RechargedWorldState(42);
        using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(2));
        using var stream=new PeerStream();
        void Send(byte[] body)=>stream.Receive(EoWire.Frame(RechargedSession.Transform(body,6,true)));
        Send([13,224,.."Preview"u8.ToArray(),255,..LivingActor(),255]);
        Send([5,30,3,4,1,254,254,1,254,254,1,255]);
        var queued=false;var writes=0;bool? pendingAtStop=null;
        stream.Written=bytes=>
        {
            if(RechargedSession.Transform(bytes.AsSpan(2),9,false)[1]!=206)return;
            writes++;
            if(world.Player?.X!=4 || world.PendingMoveDestination!=(5,5))throw new Exception("In-flight presentation must not mutate authoritative player position.");
            if(world.RequestMove(3))throw new Exception("Movement admitted another step during the socket write.");
        };
        try
        {
            await world.RunAsync(stream,session,new RechargedWelcome(1,55,1,2,100){SessionId=42},state=>
            {
                if(!state.Entered || queued)return;
                queued=true;
                if(!state.RequestMove(3))throw new Exception("Release fixture did not queue movement.");
                for(var i=0;i<8;i++)
                    if(state.RequestMove(3))throw new Exception("Held input accumulated an unsent movement queue.");
                if(release)state.CancelMovementIntent();
            },stop.Token,(_,_)=>true,tick:_=>{if(queued){pendingAtStop=world.MovePending;stop.Cancel();}});
        }
        catch(OperationCanceledException) when(stop.IsCancellationRequested) { }
        if(!queued || writes!=(release?0:1) || pendingAtStop==release || world.Entered || world.MovePending)throw new Exception("Movement queue did not respect release and single-flight bounds.");
        return 1;
    }

    private static async Task<int> MovementRecoveryScenario(bool reply,bool original=false,bool cancel=false)
    {
        var checks=0;
        void Check(bool value,string message){if(!value)throw new Exception(message);checks++;}
        const int challenge=123;
        var outgoing=7+challenge%11;
        var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],challenge, RechargedWireVersion.Legacy0457);
        var world=new RechargedWorldState(42);
        using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(13));
        using var stream=new PeerStream();
        void Send(byte[] body,int key=6)=>stream.Receive(EoWire.Frame(RechargedSession.Transform(body,key,true)));
        byte[] Appearance(int x)
        {
            var data=Enumerable.Repeat((byte)1,52).ToArray();
            EoWire.Number(42,2).CopyTo(data,0);EoWire.Number(x,1).CopyTo(data,2);data[3]=6;
            EoWire.Number(100,3).CopyTo(data,18);EoWire.Number(100,3).CopyTo(data,21);
            return [13,224,.."Preview"u8.ToArray(),255,..data,255];
        }
        Send(Appearance(4));Send([5,30,3,4,1,254,254,1,254,254,1,255]);
        var queued=false;var recovery=0;var writes=0;var recovered=false;var failed=false;
        stream.Written=bytes=>
        {
            var body=RechargedSession.Transform(bytes.AsSpan(2),outgoing,false);
            if(body[1]==206)writes++;
            if(body[0]!=1 || body[1]!=218)return;
            recovery++;
            Check(world.MovePending && world.Player?.X==4,"lost acknowledgement retains origin and locks movement");
            Check(body.AsSpan(3).SequenceEqual(new byte[]{2,43,254,255}),"movement recovery requests only our appearance");
            if(cancel)world.CancelMovementIntent();
            if(reply)Send(Appearance(original?4:5),6+5+outgoing%13);
        };
        try
        {
            await world.RunAsync(stream,session,new RechargedWelcome(1,55,1,2,100){SessionId=42},state=>
            {
                if(state.Entered && !queued){queued=true;Check(state.RequestMove(3),"queue recovery fixture step");}
                if(recovery>0 && !state.MovePending){recovered=true;stop.Cancel();}
            },stop.Token,(_,_)=>true);
        }
        catch(OperationCanceledException) when(stop.IsCancellationRequested) { }
        catch(IOException){failed=true;}
        Check(recovery==1 && writes==1,$"authoritative origin, arrival and cancellation settle without replay: {reply}/{original}/{cancel}, requests={recovery}, writes={writes}");
        Check(reply ? recovered && !failed && world.Player?.X==(original?4:5) : failed && !world.Entered && !world.MovePending && world.Player?.X==4,
            "only authoritative recovery unlocks movement; absent reply remains a bounded error");
        return checks;
    }

    public static async Task<int> RunDeathAsync()
    {
        var checks=0;var deaths=0;var zeroTicks=0;var stage=0;
        void Check(bool value,string message){if(!value)throw new Exception(message);checks++;}
        byte[] N(int value,int size)=>EoWire.Number(value,size);
        var world=new RechargedWorldState(42);
        var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,RechargedWireVersion.Legacy0457);
        using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(6));using var stream=new PeerStream();
        void Send(byte[] body,int key=6)=>stream.Receive(EoWire.Frame(RechargedSession.Transform(body,key,true)));
        var data=Enumerable.Repeat((byte)1,52).ToArray();N(42,2).CopyTo(data,0);N(100,3).CopyTo(data,18);N(100,3).CopyTo(data,21);
        Send([13,224,65,255,..data,255]);
        Send([5,30,3,4,1,254,254,1,254,254,1,255]);
        var map=new WorldMap("Synthetic",10,10,0,Enumerable.Range(0,14).Select(_=>(IReadOnlyList<MapTile>)Array.Empty<MapTile>()).ToArray());
        var controller=new PlaytestController(new ItemCatalog(),new NpcCatalog(),line=>{
            using var json=System.Text.Json.JsonDocument.Parse(line);var result=json.RootElement;
            if(result.GetProperty("status").GetString()!="player-dead")return;
            deaths++;
            Check(result.GetProperty("mapId").GetInt32()==55,"Death identifies the authoritative map");
            Check(world.Player?.Hp==0,"Death notice requires observed zero HP");
            if(deaths==2)stop.Cancel();
        },()=>stop.Cancel());
        void Tick(RechargedWorldState state)
        {
            if(!state.Entered || state.Player is not {} player)return;
            controller.Tick(state,map);
            if(stage==0){stage=1;Send([21,232,..N(0,3),..N(100,3),..N(0,2)],20);}
            else if(stage==1 && player.Hp==0 && ++zeroTicks>=3)
            {
                Check(deaths==1,"Repeated zero-HP ticks emit exactly one death notice");
                stage=2;Send([21,232,..N(75,3),..N(100,3),..N(0,2)],20);
            }
            else if(stage==2 && player.Hp==75)
            {
                stage=3;Send([21,232,..N(0,3),..N(100,3),..N(0,2)],20);
            }
        }
        try{await world.RunAsync(stream,session,new RechargedWelcome(1,55,1,2,100){SessionId=42},Tick,stop.Token,(_,_)=>true,tick:Tick);}
        catch(OperationCanceledException)when(stop.IsCancellationRequested){}
        Check(deaths==2,"A positive server HP update rearms death observation for the next life");
        return checks;
    }

    public static async Task<int> RunPickupAsync()
        => await PickupControllerScenario(true)+await PickupControllerScenario(false)
            +await PickupControllerScenario(true,quest:true)+await PickupControllerScenario(false,quest:true)
            +await Scenario(true)+await Scenario(true,removeBeforeConfirmation:true)
            +await Scenario(false)+await LateConfirmationScenario();

    private static async Task<int> PickupControllerScenario(bool confirm,bool quest=false)
    {
        var checks=0;
        void Check(bool value,string message){if(!value)throw new Exception(message);checks++;}
        byte[] N(int value,int size)=>EoWire.Number(value,size);
        var world=new RechargedWorldState(42);
        var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,RechargedWireVersion.Legacy0457);
        using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(7));
        using var stream=new PeerStream();
        void Send(byte[] body,int key=6)=>stream.Receive(EoWire.Frame(RechargedSession.Transform(body,key,true)));
        var actor=Enumerable.Repeat((byte)1,52).ToArray();
        N(42,2).CopyTo(actor,0);N(100,3).CopyTo(actor,18);N(100,3).CopyTo(actor,21);
        byte[] descriptor=[..N(20,2),..Enumerable.Repeat((byte)1,8)];
        Send([13,224,65,255,..actor,255]);
        Send([241,226,11,254,71,254,..descriptor,..N(2,4)]);
        Send([5,30,3,4,1,254,254,1,254,254,1,255]);
        var map=new WorldMap("Synthetic",10,10,0,Enumerable.Range(0,14).Select(_=>(IReadOnlyList<MapTile>)Array.Empty<MapTile>()).ToArray());
        var queued=false;var groundPublished=false;var done=false;var requests=0;
        var controller=new PlaytestController(new ItemCatalog(),new NpcCatalog(),line=>{
            using var json=System.Text.Json.JsonDocument.Parse(line);
            var result=json.RootElement;
            if(!result.TryGetProperty("id",out _))return;
            Check(result.GetProperty("status").GetString()==(confirm?"confirmed":"unconfirmed"),"Controller reports the engine pickup outcome");
            if(!confirm)Check(result.GetProperty("reasonCode").GetString()=="pickup-unconfirmed","Pickup timeout has a machine-readable reason");
            Check(world.PendingPickup is null,"Reply is emitted after the engine releases pickup ownership");
            Check((world.ConfirmedPickup is not null)==confirm,"Unconfirmed pickup never fabricates a reward");
            done=true;stop.Cancel();
        },()=>stop.Cancel());
        stream.Written=bytes=>{
            var body=RechargedSession.Transform(bytes.AsSpan(2),9,false);
            if(body[0]!=(quest?90:42) || body[1]!=(quest?57:100))return;
            if(quest)Check(body.AsSpan(3).SequenceEqual(new byte[]{1,1,8,250}),"Quest pickup writes clicked X/Y and local UID63004 once");
            requests++;
            if(confirm)
            {
                if(quest)Send([41,100,..descriptor,..N(1,3),13,254],20);
                else Send([42,100,..descriptor,..N(77,2),..N(3,3),13,254,71,254],20);
            }
        };
        void Tick(RechargedWorldState state)
        {
            if(!state.Entered || state.Player is null || state.Inventory is null)return;
            if(!groundPublished)
            {
                groundPublished=true;
                if(quest)Send([13,57,..N(state.Player.X,1),..N(state.Player.Y,1),..N(20,2),255],20);
                else Send([13,100,..N(77,2),..descriptor,..N(3,3),..N(state.Player.X,1),..N(state.Player.Y,1),255],20);
            }
            if(!queued && state.GroundItems.Count>0){queued=true;controller.Enqueue(new(1,"pickup",Target:quest?63004:77,MapId:55));}
            controller.Tick(state,map);
        }
        try{await world.RunAsync(stream,session,new RechargedWelcome(1,55,1,2,100){SessionId=42},Tick,stop.Token,(_,_)=>true,tick:Tick);}
        catch(OperationCanceledException)when(stop.IsCancellationRequested){}
        Check(done && requests==1,"Exactly one pickup request ends within the shared engine timeout");
        return checks;
    }

    private static async Task<int> Scenario(bool confirm,bool removeBeforeConfirmation=false)
    {
        var count=0;
        void Check(bool value,string message){if(!value)throw new Exception(message);count++;}
        const int challenge=123;
        var outgoing=7+challenge%11;
        byte[] initial=[255,255,2,8,9,7,254,8,254,43,254,2,254,254,4];
        var session=new RechargedSession(initial,challenge, RechargedWireVersion.Legacy0457);
        var world=new RechargedWorldState(42);
        byte[] descriptor=[..EoWire.Number(20,2),..Enumerable.Repeat((byte)1,8)];
        var actor=LivingActor();
        using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(6));
        using var stream=new PeerStream();
        void Send(byte[] body,int key=6)=>stream.Receive(EoWire.Frame(RechargedSession.Transform(body,key,true)));
        Send([13,224,.."Preview"u8.ToArray(),255,..actor,255]);
        Send([241,226,11,254,71,254,..descriptor,..EoWire.Number(2,4)]);
        Send([13,100,..EoWire.Number(77,2),..descriptor,..EoWire.Number(3,3),6,6,255]);
        Send([5,30,3,4,1,254,254,1,254,254,1,255]);
        var requested=false;var sent=0;var completed=false;
        stream.Written=bytes=>
        {
            var body=RechargedSession.Transform(bytes.AsSpan(2),outgoing,false);
            if(body[0]!=42 || body[1]!=100)return;
            sent++;
            Check(EoWire.Number(body.AsSpan(3,2))==77,"pickup sends ground identity");
            Check(world.Inventory!.Entries.Single().Amount==2 && world.GroundItems.Count==1,"sending pickup must not mutate bag or ground");
            if(removeBeforeConfirmation)Send([27,100,..EoWire.Number(77,2)],6+5+outgoing%13);
            if(confirm)Send([42,100,..descriptor,..EoWire.Number(77,2),..EoWire.Number(3,3),13,254,71,254],6+5+outgoing%13);
        };
        try
        {
            await world.RunAsync(stream,session,new RechargedWelcome(1,55,1,2,100){SessionId=42},state=>
            {
                if(state.Entered && !requested)
                {
                    Check(!state.RequestPickup(999),"unknown ground identity cannot be requested");
                    requested=state.RequestPickup(77);Check(requested,"adjacent pickup accepted for sending");
                }
                if(state.PendingPickup is not null)
                    Check(!state.RequestPickup(77),"pending pickup blocks repeated requests");
                if(removeBeforeConfirmation && state.GroundItems.Count==0 && state.PendingPickup is not null)
                    Check(state.Inventory!.Entries.Single().Amount==2,"ground removal alone does not award an item before confirmation");
                if(state.ConfirmedPickup is not null)
                {
                    Check(!state.RequestPickup(77),"confirmed removal cannot be picked up again from a stale tap");
                }
                if(!confirm && state.PickupStatus?.StartsWith("Pickup not confirmed",StringComparison.Ordinal)==true)
                {
                    Check(state.Inventory!.Entries.Single().Amount==2 && state.GroundItems.Count==1,"unconfirmed pickup retains bag and ground item");
                    Check(state.PendingPickup is null,"unconfirmed pickup releases pending gate for explicit retry");
                    completed=true;stop.Cancel();
                }
                if(state.ConfirmedPickup is not null)
                {
                    Check(state.Inventory!.Entries.Single().Amount==5 && state.Inventory.Weight==12,"confirmation adds amount and sets authoritative weight");
                    Check(state.GroundItems.Count==0 && state.PendingPickup is null,"confirmation removes ground item and releases request gate");
                    completed=true;stop.Cancel();
                }
            },stop.Token,(_,_)=>true);
        }
        catch(OperationCanceledException)when(stop.IsCancellationRequested){}
        Check(completed && sent==1,"one bounded request completes without automatic retry");
        return count;
    }
    private static async Task<int> LateConfirmationScenario()
    {
        var count=0;
        void Check(bool value,string message){if(!value)throw new Exception(message);count++;}
        const int challenge=123;
        var outgoing=7+challenge%11;
        byte[] initial=[255,255,2,8,9,7,254,8,254,43,254,2,254,254,4];
        var session=new RechargedSession(initial,challenge, RechargedWireVersion.Legacy0457);
        var world=new RechargedWorldState(42);
        byte[] descriptor=[..EoWire.Number(20,2),..Enumerable.Repeat((byte)1,8)];
        var actor=LivingActor();
        using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(7));
        using var stream=new PeerStream();
        void Send(byte[] body,int key=6)=>stream.Receive(EoWire.Frame(RechargedSession.Transform(body,key,true)));
        Send([13,224,.."Preview"u8.ToArray(),255,..actor,255]);
        Send([241,226,11,254,71,254,..descriptor,..EoWire.Number(2,4)]);
        foreach(var id in new[]{77,78})
            Send([13,100,..EoWire.Number(id,2),..descriptor,..EoWire.Number(3,3),6,6,255]);
        Send([5,30,3,4,1,254,254,1,254,254,1,255]);
        var started=false;var retried=false;var completed=false;var sent=0;
        stream.Written=bytes=>
        {
            var body=RechargedSession.Transform(bytes.AsSpan(2),outgoing,false);
            if(body[0]!=42 || body[1]!=100)return;
            sent++;
            if(EoWire.Number(body.AsSpan(3,2))!=78)return;
            // The old request succeeds after an explicit attempt on the next item.
            foreach(var id in new[]{77,78})
                Send([42,100,..descriptor,..EoWire.Number(id,2),..EoWire.Number(3,3),13,254,71,254],6+5+outgoing%13);
        };
        try
        {
            await world.RunAsync(stream,session,new RechargedWelcome(1,55,1,2,100){SessionId=42},state=>
            {
                if(state.Entered && !started)
                {
                    started=true;Check(state.RequestPickup(77),"first pickup queued");
                }
                if(!retried && state.PickupStatus?.StartsWith("Pickup not confirmed",StringComparison.Ordinal)==true)
                {
                    retried=true;Check(state.RequestPickup(78),"another item can be explicitly requested after timeout");
                }
                if(state.Inventory?.Entries.Single().Amount==5)
                {
                    Check(state.PendingPickup==78,"late success preserves newer request identity");
                    Check(state.GroundItems.Count==1 && state.GroundItems.Single().Id==78,"late success removes only its ground item");
                    Check(!state.RequestPickup(78),"newer request remains gated until its own confirmation");
                }
                if(state.Inventory?.Entries.Single().Amount==8)
                {
                    Check(state.PendingPickup is null && state.GroundItems.Count==0,"both confirmations reconcile without lost items");
                    completed=true;stop.Cancel();
                }
            },stop.Token,(_,_)=>true);
        }
        catch(OperationCanceledException)when(stop.IsCancellationRequested){}
        Check(completed && sent==2,"late confirmations finish two explicit requests without retry bursts");
        return count;
    }
    private static async Task<int> HarvestScenario(bool cancel,bool held=false,bool initialZero=false)
    {
        var count=0;
        void Check(bool value,string message){if(!value)throw new Exception(message);count++;}
        const int outgoing=9;
        var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123, RechargedWireVersion.Legacy0457);
        var world=new RechargedWorldState(42);
        byte[] descriptor=[..EoWire.Number(20,2),..Enumerable.Repeat((byte)1,8)];
        var actor=LivingActor();
        // HP and max HP are positive so the action gate accepts an attack.
        EoWire.Number(10,3).CopyTo(actor,18);EoWire.Number(10,3).CopyTo(actor,21);
        using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(5));
        using var stream=new PeerStream();
        void Send(byte[] body,int key=6)=>stream.Receive(EoWire.Frame(RechargedSession.Transform(body,key,true)));
        Send([13,224,.."Preview"u8.ToArray(),255,..actor,255]);
        Send([241,226,11,254,71,254,..descriptor,..EoWire.Number(2,4)]);
        Send([13,237,..EoWire.Number(55,2),1,(byte)(initialZero?1:4),255]);
        Send([5,30,3,4,1,254,254,1,254,254,1,255]);
        var started=false;var completed=false;var acknowledgements=0;var attacks=0;long cancelAt=0;long attackAt=0;long challengeAt=0;
        stream.Written=bytes=>
        {
            var body=RechargedSession.Transform(bytes.AsSpan(2),outgoing,false);
            if(body[0]==35 && body[1]==102){attacks++;attackAt=Environment.TickCount64;}
            if(body[0]!=3 || body[1]!=237)return;
            acknowledgements++;
            Check(world.Inventory!.Entries.Single().Amount==2,"gather acknowledgements never predict a reward");
            Check(body.Length==8 && EoWire.Number(body.AsSpan(7,1))==0,"gather acknowledgement retains resource zero");
            if(acknowledgements==1)
            {
                Check(EoWire.Number(body.AsSpan(3,4))==0,"initial gathering request uses zero challenge");
                Check(Environment.TickCount64-attackAt>=1000,"session waits for initial gathering delay");
                challengeAt=Environment.TickCount64;
                Send([21,237,..EoWire.Number(1234,4),1],20);
                if(cancel){Send([46,237],20);cancelAt=Environment.TickCount64;}
            }
            else
            {
                Check(!cancel && acknowledgements==2 && EoWire.Number(body.AsSpan(3,4))==1234,"gather echoes the server challenge once");
                Check(Environment.TickCount64-challengeAt>=2000,"session waits for server challenge delay");
                Send([42,237,..descriptor,1,13,254,71,254],20);
            }
        };
        try
        {
            await world.RunAsync(stream,session,new RechargedWelcome(1,55,1,2,100){SessionId=42},state=>
            {
                if(state.Entered && !started){started=true;Check(state.RequestAttack(),"available wood node accepts explicit attack");}
                if(state.ConfirmedHarvest is not null)
                {
                    Check(!cancel && state.Inventory!.Entries.Single().Amount==3 && state.Inventory.Weight==12,"reward updates quantity and authoritative weight together");
                    Check(!state.Harvest.Pending,"reward clears active gathering attempt");
                    completed=true;stop.Cancel();
                }
            },stop.Token,tick:state=>
            {
                if(held && attacks==1 && Environment.TickCount64-attackAt>=650)
                    Check(state.RequestAttack(),"explicit held swing can replace pending initial gathering timer");
                if(cancelAt>0 && Environment.TickCount64-cancelAt>2300)
                {
                    Check(acknowledgements==1 && !state.Harvest.Pending && state.Inventory!.Entries.Single().Amount==2,"server cancellation prevents delayed challenge reply and reward");
                    completed=true;stop.Cancel();
                }
            },harvestTarget:_=>0);
        }
        catch(OperationCanceledException)when(stop.IsCancellationRequested){}
        Check(completed && attacks==(held?2:1),"bounded harvesting scenario completes after explicit tool input");
        // Same-map transitions must retain the current map when routing resource snapshots.
        world.Apply([3,216,1]);
        world.Apply([13,237,..EoWire.Number(55,2),1,3,255]);
        Check(world.ResourceAmounts.GetValueOrDefault(0)==2,"same-map warp accepts destination resource snapshot");
        world.Apply([13,237,..EoWire.Number(99,2),1,8,255]);
        Check(world.ResourceAmounts.GetValueOrDefault(0)==2,"unrelated-map resource snapshot does not alter current resources");
        world.Apply([22,216,1]);
        world.Apply([13,224,.."Preview"u8.ToArray(),255,..actor,255]);
        world.Apply([3,216,3,..EoWire.Number(56,2),..EoWire.Number(1,2),..EoWire.Number(2,2),..EoWire.Number(200,3),..EoWire.Number(42,2)]);
        world.Apply([13,237,..EoWire.Number(55,2),1,9,255]);
        Check(world.ResourceAmounts.Count==0 && world.ResourceAmount(0) is null,"cross-map transition discards amounts and snapshot zero baseline, and ignores origin snapshot");
        world.Apply([13,237,..EoWire.Number(56,2),1,5,255]);
        Check(world.ResourceAmounts.GetValueOrDefault(0)==4,"cross-map transition accepts destination resources before completion");
        return count;
    }
    private static async Task<int> CompletedConversationScenario(bool receiveAnotherQuest)
    {
        var checks=0;var asked=false;var talks=0;var histories=0;var done=false;
        void Check(bool value,string message){if(!value)throw new Exception(message);checks++;}
        var clock=new ManualTimeProvider();
        var world=new RechargedWorldState(42,definition=>definition==2,timeProvider:clock)
            {QuestNpcLinkedQuest=_=>26,QuestName=_=>"Training"};
        var historyReady=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var noticeReady=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,RechargedWireVersion.Legacy0457);
        using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(5));using var stream=new PeerStream();
        void Send(byte[] body,int key=6)=>stream.Receive(EoWire.Frame(RechargedSession.Transform(body,key,true)));
        var actor=LivingActor();
        Send([13,224,.."Preview"u8.ToArray(),255,..actor,255]);Send([13,220,6,254,3,254,31,31,1,255]);
        Send([38,57,2,1,1,1,1,1,1,1,1,255,255]);Send([5,30,3,4,1,254,254,1,254,254,1,255]);
        stream.Written=bytes=>
        {
            var body=RechargedSession.Transform(bytes.AsSpan(2),9,false);
            if(body[0]==35 && body[1]==57){talks++;Check(EoWire.Number(body.AsSpan(5,2))==0,"completion feedback never suppresses or replaces the normal opening");}
            if(body[0]==38 && body[1]==57)
            {
                if(body[3]==3){histories++;Send([38,57,3,1,1,1,1,1,1,1,1,255,255,27,254],20);}
                else Send([38,57,2,1,1,1,1,1,1,1,1,255,255],20);
            }
        };
        var running=world.RunAsync(stream,session,new RechargedWelcome(1,55,1,2,100){SessionId=42},state=>
        {
            if(state.Entered && !asked){asked=true;Check(state.RequestTalk(5),"completed NPC opening accepted");}
            if(state.QuestHistory is not null)historyReady.TrySetResult();
            if(state.DialogueStatus=="Completed: Training")noticeReady.TrySetResult();
            if(receiveAnotherQuest && state.QuestDialogue is not null)
            {Check(state.QuestDialogue.QuestId==7 && state.DialogueStatus is null,"a later different quest reply still opens immediately over historical feedback");done=true;stop.Cancel();}
            if(!receiveAnotherQuest && state.LastConversationDiagnostic?.Outcome=="timeout")
            {Check(state.DialogueNotice is null && state.DialogueStatus is null,"confirmed completion expires quietly without a misleading retry error");done=true;stop.Cancel();}
        },stop.Token);
        try
        {
            await historyReady.Task.WaitAsync(stop.Token);
            for(var now=100;now<=200;now+=100)
            {await clock.WaitForTimerDueAsync(now,stop.Token);clock.AdvanceTo(now);await clock.WaitForTimerDueAsync(now+100,stop.Token);}
            clock.AdvanceTo(249);
            Check(world.DialogueStatus is null,"completion notice honors the existing short grace period");
            clock.AdvanceTo(300);await noticeReady.Task.WaitAsync(stop.Token);await clock.WaitForTimerDueAsync(400,stop.Token);
            Check(world.DialogueStatus=="Completed: Training" && talks==1 && histories==1,"one independent history read supplies completion feedback without retrying the NPC");
            if(receiveAnotherQuest)Send([50,57,1,3,254,8,254,4,254,124,254,10,254,255,2,254,.."Another quest"u8.ToArray(),255],20);
            else
            {
                for(var now=400;now<=4900;now+=100)
                {clock.AdvanceTo(now);await clock.WaitForTimerDueAsync(now+100,stop.Token);}
                clock.AdvanceTo(4999);
                Check(world.DialogueStatus=="Completed: Training" && world.DialogueNotice is null,"pending reply remains alive just before the real production deadline");
                clock.AdvanceTo(5000);
            }
            await running;
        }
        catch(OperationCanceledException)when(done){}
        Check(done && talks==1 && histories==1,"completion feedback settles once and never sends a quest choice");
        return checks;
    }
    private static async Task<int> CurrentQuestDiagnosticScenario()
    {
        var checks=0;var asked=false;var received=false;var completions=0;
        void Check(bool value,string message){if(!value)throw new Exception(message);checks++;}
        var world=new RechargedWorldState(42,definition=>definition==2);
        world.ConversationDiagnosticCompleted+=_=>completions++;
        var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,RechargedWireVersion.Current0458);
        using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(3));using var stream=new PeerStream();
        void Send(byte[] body,int key=6)=>stream.Receive(EoWire.Frame(RechargedSession.Transform(body,key,true)));
        var actor=LivingActor();
        Send([12,49,.."Preview"u8.ToArray(),255,..actor,255]);
        Send([12,45,6,254,3,254,31,31,1,255]);
        Send([5,7,3,4,1,254,254,1,254,254,1,255]);
        stream.Written=bytes=>
        {
            var body=RechargedSession.Transform(bytes.AsSpan(2),9,false);
            if(body[0]!=30 || body[1]!=78)return;
            Check(body.AsSpan(3).SequenceEqual(new byte[]{6,254,1,254}),"current official opening wire30/78 carries NPC instance short then quest-zero short");
            Send([99,78,1],20); // Deliberately unmapped; metadata must survive normalization.
            Send([42,78,1,3,254,8,254,4,254,124,254,10,254,255,2,254,.."Private dialogue text"u8.ToArray(),255],20);
        };
        try
        {
            await world.RunAsync(stream,session,new RechargedWelcome(1,55,1,2,100){SessionId=42},state=>
            {
                if(state.Entered && !asked){asked=true;Check(state.RequestTalk(5),"current opening queued");}
                if(state.QuestDialogue is not null){received=true;stop.Cancel();}
            },stop.Token);
        }
        catch(OperationCanceledException)when(stop.IsCancellationRequested){}
        var diagnostic=world.LastConversationDiagnostic!;
        Check(received && completions==1 && diagnostic is {Outcome:"received",DialoguePackets:1},"current encoded dialogue dispatches and completes one diagnostic");
        Check(diagnostic.Headers.Any(h=>h.Action==99 && h.Family==78) && diagnostic.Headers.Any(h=>h.Action==42 && h.Family==78),"diagnostic retains actual raw unknown and recognized headers");
        Check(!System.Text.Json.JsonSerializer.Serialize(diagnostic).Contains("Private dialogue text",StringComparison.Ordinal),"diagnostic serialization excludes dialogue payload text");
        return checks;
    }
    private static async Task<int> QuestScenario(string outcome="dialogue")
    {
        var count=0;
        void Check(bool value,string message){if(!value)throw new Exception(message);count++;}
        var clock=outcome is "silent" or "mismatch" or "malformed" or "walk"?new ManualTimeProvider():null;
        var selectionReplies=new List<string>();
        var selectionController=new PlaytestController(new ItemCatalog(),new NpcCatalog(),selectionReplies.Add,()=>{},manualControl:true);
        var selectionMap=new WorldMap("Selection fixture",64,64,0,[]);
        var world=new RechargedWorldState(42,definition=>definition==2,timeProvider:clock){QuestClassName=id=>id switch {1=>"Wanderer",4=>"Magician",_=>null},QuestItemName=id=>id==10?"Logs":null,QuestNpcName=id=>id==10?"Goats":null};
        var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123, RechargedWireVersion.Legacy0457);
        using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(7));using var stream=new PeerStream();
        void Send(byte[] body,int key=6)=>stream.Receive(EoWire.Frame(RechargedSession.Transform(body,key,true)));
        var actor=LivingActor();
        Send([13,224,.."Preview"u8.ToArray(),255,..actor,255]);
        Send([13,220,6,254,3,254,31,31,1,255]);
        Send([13,220,7,254,6,254,32,31,1,255]);
        Send([5,30,3,4,1,254,254,1,254,254,1,255]);
        byte[] dialogue=[50,57,2,3,254,8,254,4,254,124,254,10,254,255,8,254,.."Example quest"u8.ToArray(),255,
            2,254,.."%NAME%, can a %CLASS% help?"u8.ToArray(),255,3,254,2,254,.."Yes"u8.ToArray(),255];
        if(outcome=="multiple")dialogue=[50,57,3,3,254,8,254,4,254,124,254,10,254,255,
            8,254,.."Example quest"u8.ToArray(),255,9,254,.."Other quest"u8.ToArray(),255,
            2,254,.."Can you help?"u8.ToArray(),255,3,254,2,254,.."Yes"u8.ToArray(),255];
        var selectedQuest=false;var walkRequested=false;
        var walkFinished=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var requested=false;var replied=false;var sentTalk=0;var sentReply=0;var walks=0;var completed=false;var dialogueVerified=false;var journalRequests=0;
        stream.Written=bytes=>
        {
            var body=RechargedSession.Transform(bytes.AsSpan(2),9,false);
            if(body[1]==206)
            {
                walks++;
                if(outcome=="walk")Send([2,206,body[4],body[5],1],20);
            }
            if(body[0]==35 && body[1]==57)
            {
                sentTalk++;
                Check(world.DialogueStatus is null,"initial dispatch does not flash a loading notice before the grace period");
                if(outcome is "removed" or "reused")
                {
                    Send([27,220,6,254],20);
                    if(outcome=="reused")Send([13,220,6,254,6,254,31,31,1,255],20);
                    Send(dialogue,20);
                }
                else if(outcome=="dialogue")Send(dialogue,20);
                else if(outcome=="multiple")
                {
                    if(sentTalk==2){Check(EoWire.Number(body.AsSpan(3,2))==5 && EoWire.Number(body.AsSpan(5,2))==8,"quest switch sends NPC instance and offered quest ID");dialogue[5]=9;}
                    Send(dialogue,20);
                }
                else if(outcome=="mismatch"){var other=(byte[])dialogue.Clone();other[3]=10;Send(other,20);}
                else if(outcome=="malformed")Send(dialogue[..12],20);
                else if(outcome=="warning")Send([36,3,.."Quest level requirement not met."u8.ToArray()],20);
            }
            if(body[0]==3 && body[1]==57){sentReply++;Send(dialogue,20);}
            if(body[0]==38 && body[1]==57){journalRequests++;Send([38,57,2,1,1,1,1,1,1,1,1,255,255],20);}
        };
        try
        {
            var running=world.RunAsync(stream,session,new RechargedWelcome(1,55,1,2,100){SessionId=42},state=>
            {
                if(state.Entered && !requested)
                {
                    Check(!state.RequestTalk(6),"creature tap is rejected before any dialogue packet or loading state");
                    requested=true;Check(state.RequestTalk(5),"distant visible NPC can be requested without approach");
                    Check(!state.RequestTalk(5),"duplicate NPC request is suppressed");
                    state.DismissDialogue();
                    Check(state.RequestTalk(5),"dialogue can be reopened after cancelling a queued request");
                }
                if(outcome=="walk" && sentTalk==1 && !walkRequested)
                {
                    walkRequested=true;
                    Check(state.RequestMove(0),"movement can proceed while waiting for an unopened conversation");
                    Check(state.DialogueStatus is null && state.DialogueNotice is null,"movement preserves a silent pending conversation without a loading banner");
                }
                if(outcome=="walk" && walks==1 && !state.MovePending && state.Player?.Y==6)
                {
                    Check(state.Apply(dialogue) && state.QuestDialogue is not null,"late initial dialogue still opens after the player moved");
                    completed=true;walkFinished.TrySetResult();stop.Cancel();
                    return;
                }
                if(outcome is not ("dialogue" or "multiple") && requested && sentTalk==1 && state.DialogueStatus is null
                    && (state.DialogueNotice is not null || state.ServerNotice is not null || outcome=="silent" && state.LastConversationDiagnostic?.Outcome=="timeout"))
                {
                    Check(state.QuestDialogue is null,"failed conversation never leaves an empty dialogue");
                    if(outcome=="warning")Check(state.ServerNotice=="Quest level requirement not met.","server refusal reason is preserved");
                    else if(outcome=="mismatch")Check(state.DialogueReplyIssue=="npc-mismatch" && state.DialogueNotice=="Received NPC dialogue, but could not match the conversation.","received mismatched reply is not reported as absent");
                    else if(outcome=="malformed")Check(state.DialogueReplyIssue=="unsupported-format" && state.DialogueNotice=="Received NPC dialogue, but could not display it.","malformed dialogue keeps session alive and explains failure");
                    else Check(state.DialogueNotice is null,"silent initial opening expires quietly without implying failure or unavailability");
                    completed=true;stop.Cancel();
                }
                if(outcome=="multiple" && state.QuestDialogue is not null && !selectedQuest)
                {
                    selectedQuest=true;Check(!state.RequestQuestSelection(999),"unoffered quest rejected");
                    var selectionKey=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(System.Text.Json.JsonSerializer.Serialize(state.QuestDialogue))))[..16];
                    Check(selectionController.Enqueue(new(1,"quest-select",Target:8,MapId:state.CurrentMapId,Key:selectionKey)),"offered quest switch queued through playtest control");
                    selectionController.Tick(state,selectionMap);
                    Check(!state.RequestQuestSelection(8),"duplicate quest switch suppressed");return;
                }
                if(outcome=="multiple")selectionController.Tick(state,selectionMap);
                if(outcome=="multiple" && sentTalk<2)return;
                if(state.QuestDialogue is not null && !replied)
                {
                    if(outcome=="removed")Check(state.Npcs.All(n=>n.Id!=5),"matched dialogue survives NPC disappearance before the reply");
                    if(outcome=="reused")Check(state.Npcs.Single(n=>n.Id==5).DefinitionId==5,"reused visible instance does not replace the dispatched conversation identity");
                    if(outcome=="dialogue")
                    {
                        var unknown=state.QuestDialogue;
                        Check(unknown.Pages.Single()=="Preview, can a %CLASS% help?" && state.ConfirmedClassId is null,"unknown class stays unknown");
                        Check(ReferenceEquals(unknown,state.QuestDialogue),"ordinary updates reuse unchanged dialogue text");
                        void Profile(int id,int classId)
                        {
                            var profile=Enumerable.Repeat((byte)1,301).ToArray();EoWire.Number(id,2).CopyTo(profile,0);profile[2]=EoWire.Number(classId,1)[0];
                            state.Apply([2,227,.."Preview"u8.ToArray(),255,255,255,255,255,255,255,255,..profile]);
                        }
                        Profile(43,4);Check(state.ConfirmedClassId is null && ReferenceEquals(unknown,state.QuestDialogue),"remote profile cannot supply local class");
                        Profile(42,1);var own=state.QuestDialogue;
                        Check(own?.Pages.Single()=="Preview, can a Wanderer help?" && state.ConfirmedClassId==1,"late own class refreshes open dialogue");
                        Check(own is {ContextId:9,SessionId:123,DialogId:3} && ReferenceEquals(own,state.QuestDialogue),"personalization preserves reply context and cached identity");
                        Profile(43,4);Check(ReferenceEquals(own,state.QuestDialogue) && state.ConfirmedClassId==1,"inspection does not replace confirmed own class");
                        Profile(42,4);Check(state.QuestDialogue?.Pages.Single()=="Preview, can a Magician help?","class changes re-expand original template");
                        var confirmed=state.QuestDialogue;state.Apply([2,227,255]);
                        Check(state.ConfirmedClassId==4 && ReferenceEquals(confirmed,state.QuestDialogue),"malformed profile cannot replace confirmed class");
                        byte[] Objective(int amount,int quest=7)=>[38,57,2,1,1,1,1,1,1,1,1,255,255,..EoWire.Number(quest,2),..EoWire.Number(3,2),2,..EoWire.Number(10,2),..EoWire.Number(amount,2),.."Collect logs"u8.ToArray(),255,1,1,1,1,1,1,255];
                        // Reuse exact current conversation header and title, replacing text records only.
                        var titleEnd=Array.IndexOf(dialogue,(byte)255,14)+1;
                        byte[] requirementDialogue=[..dialogue[..titleEnd],2,254,.."%NAME%: bring %RITEM_VALNAME%."u8.ToArray(),255,3,254,2,254,.."Use %RKILL_VALNAME%."u8.ToArray(),255];
                        state.Apply(requirementDialogue);Check(state.QuestDialogue!.Pages.Single().Contains("%RITEM_VALNAME%"),"missing objective stays unresolved");
                        state.Apply(Objective(3,8));Check(state.QuestDialogue!.Pages.Single().Contains("%RITEM_VALNAME%"),"different quest cannot supply requirement context");
                        state.Apply(Objective(3));var required=state.QuestDialogue;
                        Check(required!.Pages.Single()=="Preview: bring 3 Logs." && required.Choices[0].Text=="Use 3 Goats.","late matching objective refreshes open NPC text");
                        Check(ReferenceEquals(required,state.QuestDialogue),"unchanged requirement context uses cached text");
                        state.Apply(Objective(5));Check(state.QuestDialogue!.Pages.Single()=="Preview: bring 5 Logs.","new objective values re-expand original template");
                        var unchangedText=state.QuestDialogue;var progressOnly=Objective(5);progressOnly[^5]=2;state.Apply(progressOnly);
                        Check(ReferenceEquals(unchangedText,state.QuestDialogue),"progress-only journal changes do not rebuild unchanged dialogue text");
                        state.Apply([38,57,2,1,1,1,1,1,1,1,1,255,255]);Check(state.QuestDialogue!.Pages.Single().Contains("%RITEM_VALNAME%"),"removed objective revokes cached requirement values");
                        state.Apply(dialogue);

                    }
                    replied=true;Check(state.RequestQuestReply(1),"offered quest choice enters session queue");
                    Check(!state.RequestQuestReply(1),"duplicate queued quest choice is suppressed");
                }
                else if(state.QuestDialogue is not null && replied && sentReply==1 && !dialogueVerified)
                {
                    Check(state.Player!.X==4 && state.Player.Y==5 && walks==0,"dialogue and choices leave player coordinates unchanged");
                    Check(state.Inventory is null && state.ConfirmedHarvest is null,"choosing a quest response does not invent rewards");
                    state.DismissDialogue();state.Apply(dialogue);
                    Check(state.QuestDialogue is null,"dismissed dialogue ignores a late server reply");
                    dialogueVerified=true;
                }
                if(dialogueVerified && state.QuestJournal is not null && journalRequests>0)
                {
                    Check(state.QuestJournal.Entries.Count==0 && journalRequests==1,"quest choice automatically refreshes authoritative journal once");
                    completed=true;stop.Cancel();
                }
            },stop.Token,canWalk:(_,_)=>true);
            // Decode the queued synthetic reply before advancing its virtual
            // deadline; thread-pool contention must not turn this into a
            // silent-NPC fixture. This wait consumes no simulated game time.
            if(outcome is "mismatch" or "malformed")
                while(world.DialogueReplyIssue is null && !running.IsCompleted)await Task.Delay(1,stop.Token);
            if(clock is not null)
                for(var now=100;now<=6000 && !running.IsCompleted;now+=100)
                {
                    await clock.WaitForTimerDueAsync(now,stop.Token);
                    // Walking already queued its immediate synthetic ACK. Do
                    // not advance six seconds of conversation time while that
                    // independent reader continuation waits for a worker.
                    if(outcome=="walk" && walkRequested)
                    {await Task.WhenAny(running,walkFinished.Task).WaitAsync(stop.Token);break;}
                    clock.AdvanceTo(now);
                }
            await running;
        }
        catch(OperationCanceledException)when(stop.IsCancellationRequested){}
        var diagnostic=world.LastConversationDiagnostic;
        Check(diagnostic is {WriteStartedMilliseconds:not null,WriteCompletedMilliseconds:not null},"diagnostics distinguish queued requests from completed writes");
        if(outcome=="silent")Check(diagnostic is {Outcome:"timeout",DialoguePackets:0},"silent opening retains timeout without inventing a refusal");
        else if(outcome=="mismatch")Check(diagnostic is {Outcome:"timeout",LastDialogueDisposition:"npc-mismatch",DialoguePackets:1},"unmatched dialogue retains its identity category until timeout");
        else if(outcome=="malformed")Check(diagnostic is {Outcome:"unsupported-format",DialoguePackets:1},"unsupported dialogue is distinct from an absent reply");
        else if(outcome=="warning")Check(diagnostic is {GenericNotices:1,DialoguePackets:0},"an uncorrelated warning remains distinct from dialogue");
        else Check(diagnostic is {Outcome:"received",LastDialogueDisposition:"matched"},"matched opening remains recorded after movement, dismissal and session cleanup: "+outcome+" "+System.Text.Json.JsonSerializer.Serialize(diagnostic));
        if(outcome=="multiple")Check(selectionReplies.Any(r=>r.Contains("\"status\":\"received\"",StringComparison.Ordinal)),"playtest quest selection confirms fresh response");
        Check(completed && sentTalk==(outcome=="multiple"?2:1) && sentReply==(outcome is "dialogue" or "multiple" or "removed" or "reused"?1:0),"one NPC request and choice complete through encoded session");
        return count;
    }
    private static async Task<int> QuestStateScenario()
    {
        var world=new RechargedWorldState(42);
        var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123, RechargedWireVersion.Legacy0457);
        using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(2));using var stream=new PeerStream();
        void Send(byte[] body,int key=6)=>stream.Receive(EoWire.Frame(RechargedSession.Transform(body,key,true)));
        var actor=LivingActor();
        Send([13,224,.."Preview"u8.ToArray(),255,..actor,255]);
        Send([5,30,3,4,1,254,254,1,254,254,1,255]);
        var started=false;var refreshed=false;var requests=0;
        stream.Written=bytes=>
        {
            var body=RechargedSession.Transform(bytes.AsSpan(2),9,false);
            if(body[0]!=38 || body[1]!=57)return;
            requests++;Send([38,57,2,1,1,1,1,1,1,1,1,255,255],20);
        };
        try
        {
            await world.RunAsync(stream,session,new RechargedWelcome(1,55,1,2,100){SessionId=42},state=>
            {
                if(state.Entered && !started){started=true;Send([16,57,8,254],20);Send([16,57,8,254],20);}
                if(state.QuestJournal is not null){refreshed=true;stop.Cancel();}
            },stop.Token);
        }
        catch(OperationCanceledException)when(stop.IsCancellationRequested){}
        if(!refreshed || requests!=1 || world.LastQuestStateUpdate!=7 || world.Inventory is not null || world.Experience is not null)
            throw new Exception("Repeated quest-state notifications must refresh once without inventing rewards.");
        return 1;
    }
    private static async Task<int> CraftScenario(bool dismiss)
    {
        var checks=0;
        void Check(bool ok,string message){if(!ok)throw new Exception(message);checks++;}
        byte[] N(int n,int size)=>EoWire.Number(n,size);
        ItemDescriptor Item(int id)=>ItemDescriptor.Parse([..N(id,2),1,1,1,1,1,1,1,1]);
        var world=new RechargedWorldState(42,_=>false,id=>id==2);
        var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123, RechargedWireVersion.Legacy0457);
        using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(3));using var stream=new PeerStream();
        void Send(byte[] body,int key=6)=>stream.Receive(EoWire.Frame(RechargedSession.Transform(body,key,true)));
        Send([13,224,.."Preview"u8.ToArray(),255,..LivingActor(),255]);
        Send([13,220,6,254,3,254,31,31,1,255]);
        Send([241,226,..N(10,2),..N(70,2),..Item(1).ToArray(),..N(1000,4),..Item(2).ToArray(),..N(8,4)]);
        Send([5,30,3,4,1,254,254,1,254,254,1,255]);
        var opened=false;var requested=false;var complete=false;var writes=0;
        stream.Written=bytes=>
        {
            var body=RechargedSession.Transform(bytes.AsSpan(2),9,false);
            if(body[1]!=242)return;
            if(body[0]==36)
            {
                byte[] recipe=[..N(3,2),1,1,..N(100,3),..N(0,3),..N(0,2),1,..N(2,2),..N(8,3),..Enumerable.Repeat((byte)1,15)];
                Send([36,242,..N(52,2),1,.."Furnace"u8.ToArray(),255,255,..recipe],20);
                return;
            }
            writes++;
            Check(body[0]==16 && body.Length==10 && EoWire.Number(body.AsSpan(3,1))==0
                && EoWire.Number(body.AsSpan(4,2))==3 && EoWire.Number(body.AsSpan(6,4))==52,"craft sends raw zero-based row, output ID and session");
            Check(world.Inventory!.Entries.Single(e=>e.ItemId==2).Amount==8,"craft send preserves ingredients");
            Check(!world.RequestShopCraft(0),"duplicate craft blocked");
            if(dismiss){world.DismissShop();Check(!world.RequestShop(5),"dismiss cannot bypass in-flight crafting");}
            byte[] ack=[16,242,..Item(3).ToArray(),2,1,..N(900,4),..N(3,2)];
            if(!dismiss)Send(ack,20);
            Send([30,100,..Item(1).ToArray(),..N(900,4),..N(10,2)],20);
            Send([30,100,..Item(2).ToArray(),..N(0,4),..N(2,2)],20);
            Send([14,100,..Item(3).ToArray(),..N(1,3),..N(3,2),..N(70,2)],20);
            if(dismiss)Send(ack,20);
        };
        try
        {
            await world.RunAsync(stream,session,new RechargedWelcome(1,55,1,2,100){SessionId=42},state=>
            {
                if(state.Entered && !opened){opened=true;Check(state.RequestShop(5),"craft shop opens");}
                if(state.Shop is not null && !requested)
                {requested=true;Check(!state.RequestShopCraft(1),"unknown recipe rejected");Check(state.RequestShopCraft(0),"owned recipe ingredients permit explicit craft");}
                if(requested && !state.ShopPending && state.Inventory?.Entries.Any(e=>e.ItemId==3)==true
                    && (!dismiss || state.Shop is null) && writes==1 && state.PacketCounts.GetValueOrDefault(((byte)16,(byte)242))==1)
                {
                    Check(!state.InventoryUnsupported && state.Inventory!.Entries.Single(e=>e.ItemId==1).Amount==900
                        && !state.Inventory.Entries.Any(e=>e.ItemId==2),"craft deltas reconcile once without fabricated rewards");
                    complete=true;stop.Cancel();
                }
            },stop.Token);
        }
        catch(OperationCanceledException)when(stop.IsCancellationRequested){}
        Check(complete && writes==1,"craft encrypted session completes exactly once");return checks;
    }
    private static async Task<int> ShopScenario(bool dismiss,bool general=false)
    {
        var checks=0;
        void Check(bool ok,string message){if(!ok)throw new Exception(message);checks++;}
        byte[] N(int n,int size)=>EoWire.Number(n,size);
        var world=new RechargedWorldState(42,_=>false,id=>id==2){GeneralSellPrice=id=>general && id==2?17:0};
        var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123, RechargedWireVersion.Legacy0457);
        using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(3));using var stream=new PeerStream();
        void Send(byte[] body,int key=6)=>stream.Receive(EoWire.Frame(RechargedSession.Transform(body,key,true)));
        var actor=LivingActor();
        var gold=ItemDescriptor.Parse([..N(1,2),1,1,1,1,1,1,1,1]);
        var item=ItemDescriptor.Parse([..N(2,2),1,1,1,1,1,1,1,1]);
        Send([13,224,.."Preview"u8.ToArray(),255,..actor,255]);
        Send([13,220,6,254,3,254,31,31,1,255]);
        Send([241,226,..N(1,2),..N(70,2),..gold.ToArray(),..N(1000,4)]);
        Send([5,30,3,4,1,254,254,1,254,254,1,255]);
        var opened=false;var bought=false;var sold=false;var complete=false;var transactions=0;
        stream.Written=bytes=>
        {
            var body=RechargedSession.Transform(bytes.AsSpan(2),9,false);
            if(body[1]!=242)return;
            if(body[0]==36)
            {
                Check(body.Length==6 && EoWire.Number(body.AsSpan(3,2))==5 && body[5]==1,"merchant request uses instance and mode");
                Send([36,242,..N(52,2),1,.."Shop"u8.ToArray(),255,..N(2,2),..N(50,3),..N(20,3),21,255],20);
            }
            else
            {
                transactions++;
                Check(body.Length==21 && ItemDescriptor.Parse(body.AsSpan(3,10))==item && EoWire.Number(body.AsSpan(17,4))==52,"transaction preserves descriptor and shop session");
                world.Apply([36,3,.."Server notice"u8.ToArray()]);
                Check(!world.RequestShopTrade(true,item,1),"generic warning cannot release a pending transaction gate");
                if(body[0]==34)
                {
                    Check(world.Inventory!.Entries.Single().Amount==1000,"purchase does not optimistically deduct gold");
                    if(dismiss){world.DismissShop();Check(!world.RequestShop(5),"cannot reopen while cancelled transaction is in flight");}
                    Send([34,242,..item.ToArray(),..N(2,4),..N(900,4),..N(3,2),..N(70,2)],20);
                }
                else
                {
                    Check(body[0]==33 && EoWire.Number(body.AsSpan(13,4))==1,"sell carries chosen amount");
                    Send([33,242,..item.ToArray(),..N(1,4),..N(1,4),..N(20,4),..N(920,4),..N(2,2),..N(70,2)],20);
                }
            }
        };
        try
        {
            await world.RunAsync(stream,session,new RechargedWelcome(1,55,1,2,100){SessionId=42},state=>
            {
                if(state.Entered && !opened){opened=true;Check(!state.RequestShop(999),"unknown merchant rejected");Check(state.RequestShop(5),"visible merchant requested without walking");}
                if(state.Shop is not null && !bought)
                {
                    bought=true;Check(!state.RequestShopTrade(true,item,21),"server purchase limit enforced");
                    Check(!state.RequestShopTrade(false,item,1),"unowned stack cannot be sold");
                    Check(state.RequestShopTrade(true,item,2),"valid buy queued");
                }
                if(state.Inventory?.Entries.FirstOrDefault(e=>e.ItemId==2)?.Amount==2 && !state.ShopPending)
                {
                    if(dismiss){Check(state.Shop is null && state.ShopStatus is null,"late purchase reconciles without reopening modal");complete=true;stop.Cancel();}
                    else if(!sold)
                    {
                        sold=true;
                        if(general)state.Apply([36,242,..N(52,2),1,.."Shop"u8.ToArray(),255,255]);
                        Check(state.RequestShopTrade(false,item,1),"confirmed owned stack can be sold using a listed or published value");
                    }
                }
                if(sold && state.Inventory?.Entries.FirstOrDefault(e=>e.ItemId==2)?.Amount==1)
                {
                    Check(state.Inventory.Entries.Single(e=>e.ItemId==1).Amount==920,"round trip uses authoritative remaining item and gold");complete=true;stop.Cancel();
                }
            },stop.Token);
        }
        catch(OperationCanceledException)when(stop.IsCancellationRequested){}
        Check(complete && transactions==(dismiss?1:2),"bounded encrypted shop flow completes exactly once");return checks;
    }
    private static async Task<int> DoorStepScenario(bool confirm,bool cancel=false)
    {
        var world=new RechargedWorldState(42);
        var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123, RechargedWireVersion.Legacy0457);
        using var stop=new CancellationTokenSource(TimeSpan.FromMilliseconds(900));using var stream=new PeerStream();
        void Send(byte[] body,int key=6)=>stream.Receive(EoWire.Frame(RechargedSession.Transform(body,key,true)));
        var actor=LivingActor();
        Send([13,224,.."Preview"u8.ToArray(),255,..actor,255]);
        Send([5,30,3,4,1,254,254,1,254,254,1,255]);
        var requested=false;var opens=0;var walks=0;
        stream.Written=bytes=>
        {
            var body=RechargedSession.Transform(bytes.AsSpan(2),9,false);
            if(body[1]==213){opens++;if(cancel)world.RequestFace(1);if(confirm){Send([36,213,9,9],20);Send([36,213,5,7],20);}}
            if(body[1]==206){walks++;stop.Cancel();}
        };
        try
        {
            await world.RunAsync(stream,session,new RechargedWelcome(1,55,1,2,100){SessionId=42},state=>
            {
                if(state.Entered && !requested){requested=true;state.RequestMove(0);}
            },stop.Token,(x,y)=>(x,y)==(4,5) || (x,y)==(4,6)&&world.Doors.IsOpen(x,y),canOpenDoor:(x,y)=>(x,y)==(4,6));
        }
        catch(OperationCanceledException)when(stop.IsCancellationRequested){}
        if(opens!=1 || walks!=(confirm&&!cancel?1:0))throw new Exception("One door movement must open once and resume only after server confirmation.");
        return 1;
    }
    private sealed class PeerStream:Stream
    {
        private readonly Channel<byte> input=Channel.CreateUnbounded<byte>();
        public Action<byte[]>? Written;
        public void Receive(byte[] bytes){foreach(var b in bytes)input.Writer.TryWrite(b);}
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer,CancellationToken cancellationToken=default)
        {
            if(buffer.Length==0)return 0;
            var value=await input.Reader.ReadAsync(cancellationToken);buffer.Span[0]=value;return 1;
        }
        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer,CancellationToken cancellationToken=default)
        {cancellationToken.ThrowIfCancellationRequested();Written?.Invoke(buffer.ToArray());return ValueTask.CompletedTask;}
        public override bool CanRead=>true;public override bool CanWrite=>true;public override bool CanSeek=>false;
        public override long Length=>throw new NotSupportedException();
        public override long Position{get=>throw new NotSupportedException();set=>throw new NotSupportedException();}
        public override void Flush(){}
        public override int Read(byte[] buffer,int offset,int count)=>throw new NotSupportedException();
        public override void Write(byte[] buffer,int offset,int count)=>throw new NotSupportedException();
        public override long Seek(long offset,SeekOrigin origin)=>throw new NotSupportedException();
        public override void SetLength(long value)=>throw new NotSupportedException();
    }
}
