using System.Text.Json;
using Endless.Apple.Protocol;
using Endless.Apple.Playtest;
using Endless.Apple.World;

internal static class PlaytestTests
{
    public static int Run()
    {
        var checks=0;
        void Check(bool ok,string why){if(!ok)throw new Exception(why);checks++;}
        Check(PlaytestRoute.DirectDirection(5,5,6,5,(_,_,_,_)=>true)==3,"planned adjacent step remains direct");
        Check(PlaytestRoute.DirectDirection(5,5,6,5,(_,_,_,_)=>false) is null,"direct step cannot bypass occupied or blocked edge");
        Check(PlaytestRoute.DirectDirection(5,5,7,5,(_,_,_,_)=>true) is null,"direct step cannot hide a multi-step route or dash");
        Check(PlaytestFightIsolation.Clear(5,5,6,5,[],8),"isolated target permits clearing");
        Check(!PlaytestFightIsolation.Clear(5,5,6,5,[(5,12)],8),"new creature near player interrupts clearing");
        Check(!PlaytestFightIsolation.Clear(5,5,12,5,[(19,5)],8),"new creature near target interrupts approach");
        Check(!PlaytestFightIsolation.Clear(5,5,6,5,[(14,5)],8),"isolation includes radius boundary");
        Check(PlaytestFightIsolation.Clear(5,5,6,5,[(20,20)],8),"distant monsters do not prevent clearing");
        Check(!PlaytestFightIsolation.Clear(5,5,6,5,[],0),"missing isolation margin cannot authorize combat");
        Check(PlaytestGatherCadence.Interval(null)==1500,"existing gather cadence remains default");
        var minimumCadence=RechargedWorldState.AttackIntervalMilliseconds;
        Check(PlaytestGatherCadence.Valid(minimumCadence) && PlaytestGatherCadence.Valid(3000),"bounded comparison respects shared attack interval");
        Check(!PlaytestGatherCadence.Valid(minimumCadence-1) && !PlaytestGatherCadence.Valid(3001),"comparison cannot request faster than shared readiness or unbounded delay");
        try{PlaytestGatherCadence.Interval(minimumCadence-1);throw new Exception("invalid cadence accepted");}catch(ArgumentOutOfRangeException){checks++;}
        Check(!PlaytestMovementRecovery.ShouldEscapeIdle(false,true,true,true),"proximity alone does not cancel an explicit NPC dialogue");
        Check(PlaytestMovementRecovery.ShouldEscapeIdle(true,true,true,true),"incoming damage still interrupts dialogue for safety");
        Check(PlaytestMovementRecovery.ShouldEscapeIdle(false,true,true,false),"ordinary idle proximity still retreats");
        Check(!PlaytestMovementRecovery.ShouldEscapeIdle(false,false,true,false),"idle handoff grace remains effective");
        Check(PlaytestMovementRecovery.CanResumeTravel(true,false,false,true,694,710,75,3000),"healthy settled travel can reclaim idle retreat");
        Check(!PlaytestMovementRecovery.CanResumeTravel(true,true,false,true,694,710,75,3000),"required healing cannot be bypassed by queued travel");
        Check(!PlaytestMovementRecovery.CanResumeTravel(true,false,true,true,694,710,75,3000),"safe stop never yields back to travel");
        Check(!PlaytestMovementRecovery.CanResumeTravel(true,false,false,false,694,710,75,3000),"unconfirmed movement prevents handoff");
        Check(!PlaytestMovementRecovery.CanResumeTravel(true,false,false,true,496,710,75,3000),"low health keeps native recovery");
        Check(!PlaytestMovementRecovery.CanResumeTravel(true,false,false,true,694,710,350,3000),"two known hits must fit before travel resumes");
        Check(!PlaytestMovementRecovery.CanResumeTravel(true,false,false,true,694,710,75,2999),"new damage keeps retreat ownership");
        Check(PlaytestMovementRecovery.CanResumeTravel(true,false,false,true,694,710,75,0,true),"healthy direct continuation can leave a new hit rather than wait in place");
        Check(!PlaytestMovementRecovery.CanResumeTravel(true,false,false,true,400,710,75,0,true),"direct continuation retains health reserve");
        Check(!PlaytestMovementRecovery.CanResumeTravel(true,true,false,true,694,710,75,0,true),"direct continuation cannot bypass required rest");
        Check(!PlaytestMovementRecovery.CanResumeTravel(false,false,false,true,694,710,75,3000),"combat and harvesting cannot claim travel handoff");
        Check(!PlaytestMovementRecovery.CombatTile(20) && !PlaytestMovementRecovery.CombatTile(24),"combat never selects a belt firing or escape tile");
        Check(PlaytestMovementRecovery.CombatTile(0) && PlaytestMovementRecovery.CombatTile(90),"ordinary and marker combat tiles remain eligible");
        Check(!PlaytestMovementRecovery.SettledConveyorDisplacement(26,8,26,10,26,9,false,300,0,20),"intermediate dash progress is not conveyor displacement");
        Check(PlaytestMovementRecovery.SettledConveyorDisplacement(42,23,42,22,54,15,false,300,24,22),"conveyor confirms a displaced position without replay");
        Check(!PlaytestMovementRecovery.SettledConveyorDisplacement(42,23,42,22,54,15,true,300,24,22),"pending conveyor movement remains uncertain");
        Check(!PlaytestMovementRecovery.SettledConveyorDisplacement(42,23,42,22,54,15,false,299,24,22),"conveyor displacement waits a settlement interval");
        Check(!PlaytestMovementRecovery.SettledConveyorDisplacement(42,23,42,22,42,23,false,300,24,22),"unchanged origin remains refusal evidence");
        Check(!PlaytestMovementRecovery.SettledConveyorDisplacement(42,23,42,22,42,22,false,300,24,22),"requested arrival remains normal completion");
        Check(!PlaytestMovementRecovery.SettledConveyorDisplacement(42,23,42,22,54,15,false,300,0,0),"ordinary correction is not relabeled as conveyor movement");
        Check(PlaytestMovementRecovery.SettledAtOrigin(4,5,4,6,4,5,false),"settled origin is refusal evidence");
        Check(!PlaytestMovementRecovery.SettledAtOrigin(4,5,4,6,4,5,true),"pending movement cannot establish refusal");
        Check(!PlaytestMovementRecovery.SettledAtOrigin(4,5,4,6,3,5,false),"correction elsewhere is not the attempted edge");
        var sharedRetreat=new PlaytestRetreat();sharedRetreat.Navigation.Block(4,5,4,6,1000,60000);
        Check(sharedRetreat.Direction(new WorldMap("Shared",10,10,0,Enumerable.Range(0,14).Select(_=>(IReadOnlyList<MapTile>)Array.Empty<MapTile>()).ToArray()),
            new(),4,5,(_,_)=>false,(x,y)=>(x,y)==(4,6)?0:10,1001)!=0,"emergency escape shares travel refusal memory");
        Check(PlaytestMiningDamage.Phase(true,true,false,"gather")=="escape","observed escape phase takes precedence");
        Check(PlaytestMiningDamage.Phase(false,true,false,"gather")=="mining","gather damage belongs to mining");
        Check(PlaytestMiningDamage.Phase(false,true,false,"walk")=="approach","mine travel damage belongs to approach");
        var damageNpc=new WorldNpc(7,510,4,6,0){AttackTargetKind=1,AttackTargetId=42,AttackObservedMilliseconds=1000};
        Check(PlaytestMiningDamage.Candidates([damageNpc],42,1200).Length==1,"recent server target evidence identifies a candidate");
        Check(PlaytestMiningDamage.Candidates([damageNpc],99,1200).Length==0,"another player's hit cannot explain our damage");
        Check(PlaytestMiningDamage.Candidates([damageNpc],42,2000).Length==0,"old attacks cannot attribute later damage");
        var closeSide=new PlaytestMiningSide(1,2,3,2,4);
        Check(new PlaytestMiningSide(2,1,4,3,2).Improves(closeSide),"safer shorter mining side replaces old destination");
        Check(new PlaytestMiningSide(2,1,3,3,2).Improves(closeSide),"standing clearance breaks equal guardian reach");
        Check(!new PlaytestMiningSide(2,1,4,3,5).Improves(closeSide),"moving guardians do not cause longer approach detours");
        Check(!new PlaytestMiningSide(2,1,3,2,2).Improves(closeSide),"equal safety does not flip a committed side");
        Check(!new PlaytestMiningSide(2,1,2,5,2).Improves(closeSide),"apparent distance never overrides shorter legal attack reach");
        bool EscapeStep(int fx,int fy,int x,int y)=>x>=0 && y>=0 && x<20 && y<20;
        Check(PlaytestMiningRecovery.DirectEscape(64,67,26,27,[(27,27),(24,29)],
            (_,_,x,y)=>x>2 && y>7 && x<60 && y<60 && (x,y)!=(26,26) && (x,y)!=(25,26))==1,
            "quest escape leaves the adjacent gnome west instead of following a stale route east");
        Check(PlaytestMiningRecovery.DirectEscape(20,20,5,5,[(3,5)],EscapeStep)==3,"open retreat takes the direct shortest path away");
        Check(PlaytestMiningRecovery.DirectEscape(20,20,5,5,[(3,5)],(fx,fy,x,y)=>EscapeStep(fx,fy,x,y) && x!=6) is {} directDetour && directDetour!=3,"retreat respects a wall on the direct exit");
        Check(PlaytestMiningRecovery.DirectEscape(20,20,5,5,[(3,5)],(_,_,_,_)=>false) is null,"blocked escape falls back without inventing a move");
        var pace=PlaytestMiningLure.Choose(20,20,10,10,5,10,"pace",[(7,10)],EscapeStep,(_,_)=>true);
        Check(pace is {Steps:1,GuardianDistance:>=3 and <=5},"pacing moves one legal tile while preserving chase range");
        Check(PlaytestMiningRestSafety.CanRestOnLearnedTile(90,5,4,true,true),"low HP can recover at learned separated ground with exits");
        Check(!PlaytestMiningRestSafety.CanRestOnLearnedTile(90,4,4,true,true),"an approaching threat invalidates learned rest immediately");
        Check(!PlaytestMiningRestSafety.CanRestOnLearnedTile(90,5,4,false,true),"unknown ground cannot use learned-rest recovery");
        Check(!PlaytestMiningRestSafety.CanRestOnLearnedTile(90,5,4,true,false),"a learned dead end cannot hold a low-health miner");
        bool CloseExit(int fx,int fy,int x,int y)=>EscapeStep(fx,fy,x,y) && ((fx,fy)!=(5,5) || (x,y)==(5,4));
        Check(PlaytestMiningRecovery.DirectEscape(20,20,5,5,[(5,3)],CloseExit) is null,"conservative escape retains melee clearance");
        Check(PlaytestMiningRecovery.DirectEscape(20,20,5,5,[(5,3)],CloseExit,true)==2,"healthy escape can take its shortest one-square adjacent pass");
        Check(PlaytestMiningRecovery.DirectEscape(20,20,5,5,[(5,3),(4,4)],CloseExit,true) is null,"close pass cannot cross a square exposed to two attackers");
        Check(PlaytestMiningRecovery.CanPassClose(221,430,113),"one known hit can leave exactly quarter health during travel");
        Check(!PlaytestMiningRecovery.CanPassClose(220,430,113),"insufficient close-pass reserve keeps conservative retreat");
        Check(!PlaytestMiningRecovery.CanPassClose(430,430,0),"unknown hit size cannot authorize an adjacent pass");
        var marker=new Raster(128,96,new byte[128*96*4]);
        PlaytestNavigationOverlay.Draw(marker,new WorldCamera(5,5,128,96),(6,5));
        var gold=(64*128+126)*4;var blue=(64*128+2)*4;
        Check(marker.Rgba[gold]==244 && marker.Rgba[gold+1]==194 && marker.Rgba[blue]==0 && marker.Rgba[blue+2]==0,"only the destination has a yellow tile-aligned outline");
        var idleMarker=new Raster(128,96,new byte[128*96*4]);
        PlaytestNavigationOverlay.Draw(idleMarker,new WorldCamera(5,5,128,96),null);
        Check(idleMarker.Rgba.All(b=>b==0),"idle spectator does not invent a routing marker");
        var postureRecovery=new PlaytestPostureRecovery();
        Check(!postureRecovery.Refused(368,4,4,4,5),"one refused edge remains an ordinary routing obstruction");
        Check(!postureRecovery.Refused(368,4,4,4,5),"repeating one edge cannot imply posture mismatch");
        Check(postureRecovery.Refused(368,4,4,5,4),"distinct settled refusals permit standing reconciliation");
        postureRecovery.Requested();
        Check(!postureRecovery.Refused(368,4,4,3,4),"standing reconciliation is sent once per stationary cell");
        postureRecovery.Observe(368,4,5);
        Check(!postureRecovery.Refused(368,4,5,5,5),"actual movement clears refusal evidence");
        var routeMemory=new PlaytestMiningRoute();
        var movingThreats=new[]{(X:3,Y:3)};
        routeMemory.Begin(movingThreats);
        var initialCost=routeMemory.Cost(3,4);
        movingThreats[0]=(9,9);
        Check(routeMemory.Cost(3,4)==initialCost,"moving threat input cannot flip committed route costs");
        routeMemory.Depart(3,4);
        Check(routeMemory.Cost(3,4)>initialCost,"revisiting a departed tile is discouraged within the current trip");
        routeMemory.Begin(movingThreats);
        Check(routeMemory.Cost(3,4)==0,"new trip uses fresh enemies and clears visit costs");
        Check(PlaytestRoute.NextDirection(5,5,1,1,3,1,(_,_,x,y)=>(x,y)!=(2,1),routeMemory.Cost)!=3,"committed cost does not ignore new occupied tiles");
        var evidence=new MiningGuardianEvidence();
        var miner=new WorldActor(42,"Fixture",0,0,0,0,0,0,0,430,430,[]);
        var guardian=new WorldNpc(7,510,1,0,0){AttackTargetKind=1,AttackTargetId=42,AttackObservedMilliseconds=1000};
        evidence.Observe(1,miner,[guardian],_=>true);
        evidence.Observe(1,miner,[guardian],_=>true);
        Check(evidence.Samples.Count==1 && evidence.Samples[0].Distance==1,"guardian evidence deduplicates one observed attack");
        evidence.Observe(1,miner,[guardian with {AttackObservedMilliseconds=2300}],_=>true);
        Check(evidence.Samples[^1].IntervalMs==1300,"guardian evidence measures server-observed repeat timing");
        evidence.Observe(1,miner,[guardian with {AttackTargetId=99,AttackObservedMilliseconds=3600}],_=>true);
        Check(evidence.Samples.Count==2,"another player's fight cannot tune our guardian boundary");
        evidence.Observe(2,miner,[guardian],_=>true);
        Check(evidence.Samples.Count==1 && evidence.Samples[0].IntervalMs is null,"scene changes reset guardian evidence");
        for(var i=1;i<=40;i++)evidence.Observe(2,miner,[guardian with {AttackObservedMilliseconds=1000+i*1300}],_=>true);
        Check(evidence.Samples.Count==32,"guardian observations retain a bounded recent window");
        var directMiningRoute=WorldPathfinder.RouteWithCost(12,12,0,0,10,0,(_,_,_,_)=>true);
        Check(directMiningRoute is {Cost:10,Path.Steps:10},"unexposed mining route cost is its actual step count");
        var saferMiningRoute=WorldPathfinder.RouteWithCost(12,12,0,0,10,0,(_,_,_,_)=>true,
            (x,y)=>Math.Max(0,7-Math.Abs(5-x)-y)*8);
        Check(saferMiningRoute?.Path.Direction==0,"mining cost search prefers a safer detour");
        Check(saferMiningRoute is {} planned && planned.Cost>=planned.Path.Steps,"route risk remains distinct from physical distance");
        var narrowMiningRoute=WorldPathfinder.RouteWithCost(11,1,0,0,10,0,(_,_,_,_)=>true,
            (x,y)=>Math.Max(0,7-Math.Abs(5-x)-y)*8);
        Check(narrowMiningRoute is {Path.Steps:10} && narrowMiningRoute.Value.Cost>10,"guarded choke point remains reachable with explicit risk instead of an idle deadlock");
        var lines=new List<string>();var stopped=false;
        var controller=new PlaytestController(new ItemCatalog(),new NpcCatalog(),lines.Add,()=>stopped=true);
        var world=new RechargedWorldState(1);
        var map=new WorldMap("Synthetic",10,10,0,Enumerable.Range(0,14).Select(_=>(IReadOnlyList<MapTile>)Array.Empty<MapTile>()).ToArray());
        Check(PlaytestRestSite.IsTerrain(map,2,2),"ordinary floor permits safe recovery terrain");
        var restPortal=map with {Portals=[new(2,2,0)]};
        Check(!PlaytestRestSite.IsTerrain(restPortal,2,3),"recovery avoids portal-adjacent floor");
        var restSpecial=map with {TileTypes=new Dictionary<(int,int),int>{[(2,2)]=20}};
        Check(!PlaytestRestSite.IsTerrain(restSpecial,2,2),"special terrain is not a rest destination");
        Check(PlaytestRestSite.Departure(restSpecial,2,2,(_,_,_,_)=>true,(_,_)=>true) is not null,
            "recovery leaves a special tile for reachable ordinary ground instead of waiting forever");
        Check(PlaytestRestSite.Departure(restSpecial,2,2,(_,_,_,_)=>true,(_,_)=>false) is null,
            "rest relocation cannot fabricate safety when all ground is threatened");
        var arrivalMap=map with {RestrictedTiles=new HashSet<(int,int)>{(2,2),(3,2)}};
        Check(arrivalMap.CanLeave(2,2),"server-placed character can leave restricted arrival terrain");
        Check(arrivalMap.CanStep(2,2,2,3,new WorldDoors()),"legal exit from restricted arrival remains available");
        Check(!arrivalMap.CanStep(2,2,3,2,new WorldDoors()),"restricted destination is still blocked");
        Check(!arrivalMap.CanLeave(-1,2) && !arrivalMap.CanLeave(10,2),"out-of-map origins remain invalid");
        void Command(PlaytestCommand c){Check(controller.Enqueue(c),"playtest queue accepts bounded command");controller.Tick(world,map);}
        controller.RequestSafeStop();controller.Tick(world,map);
        Check(!stopped && !lines.Any(line=>line.Contains("safe-stop-confirmed")),"unentered world cannot confirm safe shutdown");
        Command(new(1,"observe"));
        using(var result=JsonDocument.Parse(lines[^1]))Check(result.RootElement.GetProperty("changes").GetProperty("player").ValueKind==JsonValueKind.Null,"unknown player is null, not fabricated state");
        using(var result=JsonDocument.Parse(lines[^1]))
        {
            var changes=result.RootElement.GetProperty("changes");
            Check(changes.GetProperty("attributes").ValueKind==JsonValueKind.Null,"unknown combat attributes remain null");
            Check(changes.GetProperty("progression").GetProperty("level").ValueKind==JsonValueKind.Null,"unknown confirmed level is not inferred from EXP");
            Check(changes.GetProperty("progression").GetProperty("points").ValueKind==JsonValueKind.Null,"unknown unspent points are not zero");
        }
        var firstBytes=lines[^1].Length;
        Command(new(2,"observe"));
        Check(lines[^1].Length<firstBytes && lines[^1].Length<100,"unchanged observation remains compact");
        using(var result=JsonDocument.Parse(lines[^1]))Check(!result.RootElement.GetProperty("changes").EnumerateObject().Any(),"unchanged observation emits no repeated state");
        Command(new(2,"attack"));
        Check(lines[^1].Contains("rejected"),"duplicate IDs cannot replay actions");
        Command(new(3,"walk",X:1,Y:1));
        Check(lines[^1].Contains("World is not ready"),"headless cannot bypass world-entry gate");
        Command(new(4,"observe",Section:"map"));
        Check(lines[^1].Contains("Synthetic") && !lines[^1].Contains("SessionId"),"map observation exposes geometry without connection identity");
        Command(new(5,"observe",Section:"wait-site"));
        using(var result=JsonDocument.Parse(lines[^1]))Check(!result.RootElement.GetProperty("changes").GetProperty("safe").GetBoolean(),"unentered world never permits local resting");
        for(var i=0;i<8;i++)Check(controller.Enqueue(new(10+i,"observe")),"bounded queue accepts its capacity");
        Check(!controller.Enqueue(new(19,"attack")),"full input queue rejects further work");
        Check(controller.Enqueue(new(20,"stop")),"stop is accepted even while input queue is full");
        controller.Tick(world,map);Check(stopped,"stop bypasses pending work");
        WorldMap ThreatMap(IReadOnlySet<(int,int)>? walls=null)=>new("Guardian path test",20,12,0,Enumerable.Range(0,14).Select(_=>(IReadOnlyList<MapTile>)Array.Empty<MapTile>()).ToArray()) {RestrictedTiles=walls??new HashSet<(int,int)>()};
        var openThreatMap=ThreatMap();
        Check(PlaytestMiningThreats.AttackSteps(openThreatMap,new WorldDoors(),4,4,[(6,4)])==1,"open guardian needs one move to reach melee");
        Check(PlaytestMiningThreats.AttackSteps(openThreatMap,new WorldDoors(),4,4,[(10,4)])==5,"mining-side position determines guardian reach");
        var barrier=Enumerable.Range(0,10).Select(y=>(5,y)).ToHashSet();
        Check(PlaytestMiningThreats.AttackSteps(ThreatMap(barrier),new WorldDoors(),4,4,[(6,4)])>=10,"near guardian behind a barrier is judged by legal path, not radius");
        Check(PlaytestMiningThreats.AttackSteps(openThreatMap,new WorldDoors(),4,4,[(5,4)])==0,"already-adjacent guardian is immediately in attack range");
        Check(PlaytestMiningThreats.AttackSteps(openThreatMap,new WorldDoors(),4,4,[(8,4)])==3,"cached terrain still responds to changed guardian positions");
        Check(!PlaytestMiningThreats.ClearOfMelee(4,4,[(5,4)]),"mining approach refuses a live guardian melee tile");
        Check(!PlaytestMiningThreats.ClearOfMelee(4,4,[(8,8),(4,3)]),"third-party imp melee exposure also blocks an approach step");
        Check(PlaytestMiningThreats.ClearOfMelee(4,4,[(6,4)]),"bait may still enter aggro range without stepping into melee");
        Check(PlaytestMiningThreats.ClearOfMelee(4,4,[]),"empty approach remains available");
        bool OpenEscape(int fx,int fy,int tx,int ty)=>tx>=0 && ty>=0 && tx<12 && ty<12;
        Check(PlaytestMiningEscape.HasRoom(12,12,5,5,3,OpenEscape),"open ground has three independent escape paths");
        var pocket=new HashSet<(int,int)>{(1,1),(2,1),(1,2),(2,2),(3,2)};
        bool PocketStep(int fx,int fy,int tx,int ty)=>pocket.Contains((tx,ty)) || tx>=4 && tx<10 && ty>=1 && ty<7;
        Check(PlaytestKiting.HasRoom(1,1,PocketStep),"corner regression has two immediate neighbors");
        Check(!PlaytestMiningEscape.HasRoom(12,12,1,1,2,PocketStep),"two neighbors merging into one choke are not independent escape routes");
        Check(!PlaytestMiningEscape.HasRoom(12,12,1,1,3,PocketStep),"multiple guardians cannot be drawn into a two-exit corner");
        bool ChokeStep(int fx,int fy,int tx,int ty)=>tx>=0 && ty>=0 && tx<12 && ty<10
            && !(tx==5 && ty>=2 && ty<=6 && ty!=4);
        var chokeGuards=new[]{(X:7,Y:8),(X:9,Y:8)};
        Check(PlaytestRoute.NextDirection(12,10,1,4,10,4,ChokeStep,(_,_)=>0)==3,"unfiltered approach initially chooses the narrow choke");
        var chaseX=1;var chaseY=4;int? previousDirection=null;var turnsBack=0;var filteredTotal=0;
        for(var i=0;i<40 && (chaseX,chaseY)!=(10,4);i++)
        {
            var direction=PlaytestMiningRoute.NextDirection(12,10,chaseX,chaseY,10,4,ChokeStep,(_,_)=>0,chokeGuards,out var filtered);
            Check(direction is not null,"whole-route escape filter preserves the open detour");
            filteredTotal+=filtered;
            if(previousDirection is {} before && (before+2)%4==direction)turnsBack++;
            previousDirection=direction;
            chaseX+=direction==1?-1:direction==3?1:0;chaseY+=direction==2?-1:direction==0?1:0;
        }
        Check((chaseX,chaseY)==(10,4) && turnsBack==0 && filteredTotal>0,"escape-valid route reaches ore without approaching and reversing out of the same choke");
        Check(!PlaytestMiningEscape.HasRoom(1,1,0,0,2,(_,_,_,_)=>true),"escape fast path respects map bounds");
        Check(PlaytestMiningRestSafety.CanRestLocally(334,430,99,2,8,true),"healthy mining recovery may rest eight legal attack steps from two threats");
        Check(!PlaytestMiningRestSafety.CanRestLocally(300,430,99,2,8,true),"local rest cannot spend the two-hit quarter-health reserve");
        Check(!PlaytestMiningRestSafety.CanRestLocally(334,430,99,2,7,true),"local rest requires eight terrain-legal steps before melee");
        Check(!PlaytestMiningRestSafety.CanRestLocally(334,430,99,3,8,true),"a third nearby attacker raises the burst reserve");
        Check(!PlaytestMiningRestSafety.CanRestLocally(334,430,125,2,8,true),"larger actual hits override the quarter-health hit estimate");
        Check(!PlaytestMiningRestSafety.CanRestLocally(334,430,99,2,8,false),"recent damage prevents local rest");
        Check(!PlaytestMiningRestSafety.CanRestLocally(334,430,99,2,null,true),"unknown attack separation cannot permit local rest");
        var restMemory=new PlaytestMiningRestMemory();
        var restBits=new byte[(20*12+7)/8];var restIndex=4*20+4;
        restBits[restIndex/8]|=(byte)(1<<(restIndex%8));
        var restHex=Convert.ToHexString(restBits);
        restMemory.Load(368,20,12,new Dictionary<int,string>{{510,restHex},{511,restHex}});
        Check(restMemory.Prefers(368,20,12,4,4,[510,511]),"rest preference requires both guardian and imp evidence");
        Check(!restMemory.Prefers(368,20,12,5,4,[510,511]),"unmarked neighboring squares do not inherit rest evidence");
        Check(!restMemory.Prefers(368,20,12,4,4,[510,999]),"unknown threat type cannot be assumed excluded");
        Check(!restMemory.Prefers(15,20,12,4,4,[510]),"rest bitmap cannot transfer to another map");
        Check(!restMemory.Prefers(368,21,12,4,4,[510]),"rest bitmap cannot survive changed map dimensions");
        restMemory.Load(368,20,12,new Dictionary<int,string>{{510,new string('x',restHex.Length)}});
        Check(!restMemory.Prefers(368,20,12,4,4,[510]),"malformed bitmap cannot create a safe rest preference");
        bool OpenStep(int fx,int fy,int x,int y)=>x>=0 && y>=0 && x<50 && y<50;
        Check(PlaytestMiningLure.CanHandoff(326,430,258,99,10000),"bait handoff accepts the same quiet-health budget as its completed walk");
        Check(!PlaytestMiningLure.CanHandoff(257,430,258,99,10000),"bait below its movement reserve cannot hold near danger");
        Check(!PlaytestMiningLure.CanHandoff(326,430,258,99,1000),"recent damage retains the movement hit margin");
        Check(!PlaytestMiningLure.CanHandoff(326,430,null,0,10000),"ordinary walk never receives an implicit bait exemption");
        var baitDeadline=1000+PlaytestMiningLure.FollowHandoffMilliseconds;
        Check(PlaytestMiningLure.ArrivalIdleDeadline(1000,baitDeadline)==baitDeadline,"generic arrival cannot overwrite bait follow observation window");
        Check(baitDeadline<=2000,"moving bait has no multi-second idle exemption");
        Check(PlaytestMiningLure.ArrivalIdleDeadline(1000,0)==1750,"ordinary arrival keeps its existing brief grace");
        Check(PlaytestMiningLure.UseDefensiveDraw("approach",2),"nearby pursuer switches acquisition to drawing");
        Check(!PlaytestMiningLure.UseDefensiveDraw("circle",1),"a separated pursuer does not reset every circle step back to draw");
        Check(PlaytestMiningLure.UseDefensiveDraw("circle",0),"an already-adjacent attacker still interrupts circle movement");
        Check(PlaytestMiningLure.UrgentPursuer(9,[(9,5),(10,0)])==10,"adjacent pursuer overrides a farther pinned node guardian");
        Check(PlaytestMiningLure.UrgentPursuer(9,[(9,2),(10,1)])==9,"near-equal urgent pursuers retain stable identity");
        Check(PlaytestMiningLure.UrgentPursuer(9,[(9,5),(13,2)])==13,"an approaching imp can take defensive bait priority");
        Check(PlaytestMiningLure.UrgentPursuer(9,[(9,5),(13,6)]) is null,"distant guardians do not force defensive draw");
        var lureApproach=PlaytestMiningLure.Choose(50,50,25,22,25,25,"approach",[(25,25)],OpenStep,(_,_)=>true);
        Check(lureApproach is {GuardianDistance:>=1 and <=2,Steps:1},"bait approaches use a single legal step before observing again");
        var allLureGuards=new[]{(X:25,Y:25),(X:26,Y:23)};
        var guardedLure=PlaytestMiningLure.Choose(50,50,25,22,25,25,"approach",[(25,25)],
            (fx,fy,x,y)=>OpenStep(fx,fy,x,y) && PlaytestMiningThreats.ClearOfMelee(x,y,allLureGuards),(_,_)=>true);
        Check(guardedLure is not null && PlaytestMiningThreats.ClearOfMelee(guardedLure.X,guardedLure.Y,allLureGuards),"bait point selection uses the same third-party melee restriction as execution");
        var lureDraw=PlaytestMiningLure.Choose(50,50,25,22,25,25,"draw",[(25,25)],OpenStep,(_,_)=>true);
        Check(lureDraw is {Steps:1,GuardianDistance:<=4},"bait draw observes pursuit after each short step");
        var avoidedDraw=PlaytestMiningLure.Choose(50,50,25,22,25,25,"draw",[(25,25)],
            (fx,fy,x,y)=>OpenStep(fx,fy,x,y) && (x,y)!=(lureDraw!.X,lureDraw.Y),(_,_)=>true);
        Check(avoidedDraw is null || (avoidedDraw.X,avoidedDraw.Y)!=(lureDraw!.X,lureDraw.Y),"failed-follow draw endpoint is not selected again");
        var lureCircle=PlaytestMiningLure.Choose(50,50,25,11,25,25,"circle",[(25,13)],OpenStep,(_,_)=>true);
        Check(lureCircle is {Steps:1,GuardianDistance:>=3},"circle return observes guardian positions after every tile");
        var multiCircle=PlaytestMiningLure.Choose(50,50,25,11,25,25,"circle",[(25,13),(25,25)],OpenStep,(_,_)=>true);
        Check(multiCircle is {Steps:1,GuardianDistance:>=3},"another guardian at the node does not make circling a drawn pursuer impossible");
        bool DrawDetour(int fx,int fy,int tx,int ty)=>OpenStep(fx,fy,tx,ty) && !(tx==25 && ty==21);
        var detour=PlaytestMiningLure.Choose(50,50,25,22,25,25,"draw",[(25,25)],DrawDetour,(_,_)=>true);
        Check(detour is {Steps:1} && detour.X!=25,"draw can take a lateral step around a blocked outward tile");
        Check(PlaytestMiningLure.Choose(50,50,25,22,25,25,"draw",[(25,25)],(_,_,_,_)=>false,(_,_)=>true) is null,"boxed-in lure never bypasses terrain");
        Check(PlaytestMiningLure.Choose(50,50,25,22,25,25,"unknown",[(25,25)],OpenStep,(_,_)=>true) is null,"unknown lure stages cannot generate movement");
        Check(PlaytestMiningLure.Choose(50,50,25,22,25,25,"draw",[(25,25)],OpenStep,(_,_)=>true,(_,_)=>false) is null,"player-walkable bait ground is refused when guardians cannot reach it");
        Check(PlaytestMiningThreats.MinimumStartSteps==2,"two guardian steps allow a mining approach");
        Check(PlaytestMiningThreats.CanReplan(423,430,108,99,true),"healthy mining rejection replans locally instead of a twelve-tile retreat");
        Check(PlaytestMiningThreats.CanReplan(200,430,108,99,true),"actual quarter-health rule permits healthy replanning");
        Check(PlaytestMiningThreats.CanReplan(331,430,108,99,true),"healthy quiet blocked approach can hand off to immediate local bait");
        Check(PlaytestMiningThreats.CanReplan(208,430,108,99,true),"local bait handoff honors actual health without a three-quarter gate");
        Check(!PlaytestMiningThreats.CanReplan(423,430,108,99,false),"new damage prevents a safe replan handoff");
        bool RecoveryStep(int fx,int fy,int x,int y)=>x>=0 && y>=0 && x<12 && y<12;
        var restRoute=PlaytestMiningRecovery.Route(12,12,4,4,RecoveryStep,(x,y)=>(x,y)==(6,4) || (x,y)==(4,8),(x,y)=>y==8);
        Check(restRoute is {X:4,Y:8,Direction:0,Steps:4},"nearby live-safe learned rest takes priority");
        Check(PlaytestMiningRecovery.Route(12,12,4,4,RecoveryStep,(x,y)=>(x,y)==(6,4) || (x,y)==(4,8),(x,y)=>y==8,preferredDetour:0) is {X:6,Y:4,Steps:2},"healthy recovery can avoid a learned-site detour");
        restRoute=new MiningRestRoute(6,4,3,2);
        restRoute=PlaytestMiningRecovery.Route(12,12,4,5,RecoveryStep,(x,y)=>(x,y)==(6,4) || (x,y)==(4,6),(_,_)=>false,restRoute);
        Check(restRoute is {X:6,Y:4},"recovery retains a still-safe goal instead of oscillating toward a new nearer tile");
        Check(PlaytestMiningRecovery.Route(12,12,4,5,RecoveryStep,(x,y)=>(x,y)==(4,6),(_,_)=>false,
            restRoute,retainSafe:(x,y)=>(x,y)==(6,4)) is {X:6,Y:4},
            "a moving threat can consume the planning margin while the actual destination stays safe");
        Check(PlaytestMiningRecovery.Route(12,12,4,5,(fx,fy,x,y)=>RecoveryStep(fx,fy,x,y) && (x,y)!=(6,4),
            (x,y)=>(x,y)==(4,6),(_,_)=>false,restRoute,retainSafe:(_,_)=>true) is {X:4,Y:6},
            "a blocked route invalidates the goal even within the safety margin");
        restRoute=PlaytestMiningRecovery.Route(12,12,4,5,RecoveryStep,(x,y)=>(x,y)==(4,6),(_,_)=>false,restRoute);
        Check(restRoute is {X:4,Y:6,Direction:0},"new threat evidence invalidates a retained resting target");
        Check(PlaytestMiningRecovery.Route(12,12,4,4,(_,_,_,_)=>false,(_,_)=>true,(_,_)=>true) is null,"occupied or blocked recovery falls back without inventing a route");
        Check(PlaytestMiningRecovery.Route(12,12,4,4,RecoveryStep,(_,_)=>false,(_,_)=>true) is null,"learned preference cannot turn unsafe ground into a resting target");
        Check(PlaytestMiningRecovery.CanResumeWork(244,430,222,113,5,true,false,false),"healthy quiet escape can resume work");
        Check(!PlaytestMiningRecovery.CanResumeWork(221,430,222,113,5,true,false,false),"work resume preserves entry health");
        Check(!PlaytestMiningRecovery.CanResumeWork(244,430,222,113,4,true,false,false),"close pursuer prevents work handoff");
        Check(!PlaytestMiningRecovery.CanResumeWork(244,430,222,113,5,false,false,false),"new damage prevents work handoff");
        Check(!PlaytestMiningRecovery.CanResumeWork(244,430,222,113,5,true,true,false),"requested recovery cannot be bypassed");
        Check(!PlaytestMiningRecovery.CanResumeWork(244,430,222,113,5,true,false,true),"safe shutdown cannot be bypassed");
        var held=PlaytestMiningRecovery.Route(12,12,4,4,RecoveryStep,(_,_)=>false,(_,_)=>false,new(6,4,3,2),(x,y)=>(x,y)==(6,4));
        Check(held is {X:6,Y:4},"rest target hysteresis preserves a still-safe destination");
        Check(PlaytestMiningRecovery.DepartAfterHarvest(0,0),"exhausted ore beside an attacker departs without idle grace");
        Check(PlaytestMiningRecovery.DepartAfterHarvest(0,3),"exhausted ore departs before a closing guardian reaches melee");
        Check(!PlaytestMiningRecovery.DepartAfterHarvest(1,0),"remaining ore retains ordinary budgeted continuation");
        Check(!PlaytestMiningRecovery.DepartAfterHarvest(null,0),"unknown availability is not inferred depletion");
        Check(!PlaytestMiningRecovery.DepartAfterHarvest(0,8),"distant guardians do not force unnecessary post-harvest retreat");
        var acuteGuards=new[]{(X:2,Y:4),(X:7,Y:0),(X:1,Y:6)};
        var escapeBlocks=new HashSet<(int,int)>{(2,5),(5,2),(1,2),(0,1),(1,7),(1,1),(4,5),(5,3)};
        var acuteMap=new WorldMap("Escape fixture",8,8,0,Enumerable.Range(0,14).Select(_=>(IReadOnlyList<MapTile>)Array.Empty<MapTile>()).ToArray());
        bool EscapeOccupied(int x,int y)=>escapeBlocks.Contains((x,y)) || acuteGuards.Contains((x,y));
        int BroadExposure(int x,int y)=>acuteGuards.Sum(g=>Math.Max(0,13-Math.Abs(g.X-x)-Math.Abs(g.Y-y))*8);
        Check(new PlaytestRetreat().Direction(acuteMap,new(),3,3,EscapeOccupied,BroadExposure)==0,"broad exposure regression enters a guardian melee tile");
        Check(PlaytestMiningRecovery.EmergencyDirection(new(),acuteMap,new(),3,3,EscapeOccupied,acuteGuards)==3,
            "acute escape exposure chooses immediate three-tile separation");
        Check(PlaytestMiningRecovery.EmergencyDirection(new(),acuteMap,new(),3,3,(x,y)=>(x,y)!=(3,4),[(2,4),(7,0),(7,1)])==0,
            "acute risk falls back when only the original exposure route can progress");
        Check(PlaytestMiningRecovery.EscapeExposure(3,3,[])==0,"no threats add no emergency cost");
        var retreat=new PlaytestRetreat();
        retreat.Observe(1,2,2,true);retreat.Observe(2,4,4,false);
        var escapeMap=map with {Portals=[new(4,3,0,DestinationMapId:1),new(5,4,0,DestinationMapId:99)]};
        Check(retreat.Direction(escapeMap,new WorldDoors(),4,4,(_,_)=>false,(_,_)=>10)==2,
            "blocked objective retreats through the observed return portal, never an unknown exit");
        retreat.Observe(1,4,4,false);
        Check(retreat.Direction(map,new WorldDoors(),4,4,(_,_)=>false,(x,y)=>x==2&&y==2?0:10) is 1 or 2,
            "retreat continues toward an earlier safe anchor after returning across a map");
        var trapped=new PlaytestRetreat();trapped.Observe(2,4,4,false);
        Check(trapped.Direction(escapeMap,new WorldDoors(),4,4,(_,_)=>false,(x,y)=>x==3&&y==4?0:10)==1,
            "without an observed return, move to reachable low-exposure ground");
        Check(trapped.Direction(escapeMap,new WorldDoors(),4,4,(_,_)=>true,(_,_)=>10) is null,
            "retreat does not bypass occupancy when boxed in");
        var passive=new WorldNpc(7,202,4,4,0){AttackTargetKind=1,AttackTargetId=42,AttackObservedMilliseconds=1000};
        Check(RetreatThreatRules.IsThreat(passive,42,1100,false),"passive retaliation is a retreat threat");
        Check(!RetreatThreatRules.IsThreat(passive,99,1100,false),"another player's fight is not our passive threat");
        Check(!RetreatThreatRules.IsThreat(passive,42,17000,false),"old passive attack evidence expires");
        Check(!RetreatThreatRules.IsThreat(passive with {DiedMilliseconds=1100},42,1200,true),"dead creature cannot chase");
        Check(RetreatThreatRules.IsThreat(new WorldNpc(0,202,4,4,0),42,1100,false,0),"committed retreat target includes opaque key zero");
        var sharedHit=passive with {Hits=[new CombatHit(100,1050,false,99)]};
        Check(!RetreatThreatRules.IsContested(sharedHit,42,1100,allowRetaliation:true),
            "A third-party hit cannot veto a hunt when the creature is attacking us");
        Check(RetreatThreatRules.IsContested(sharedHit,42,17000,allowRetaliation:true)
            && RetreatThreatRules.IsContested(sharedHit with {AttackTargetId=99},42,1100,allowRetaliation:true),
            "Stale retaliation or an attack aimed at someone else keeps the target contested");
        Check(RetreatThreatRules.IsContested(sharedHit,42,1100),
            "The retaliation exception does not apply to ordinary contention checks");
        var kitePlayer=new WorldActor(42,"",7,4,0,0,0,0,0,100,100,[]);
        var otherPlayer=kitePlayer with {Id=99,X=8,Y=5};
        var closing=passive with {X=5,Y=4};
        Check(RetreatThreatRules.ClosesOnPlayer(closing,(4,4),kitePlayer,[kitePlayer]),
            "A cardinal NPC step toward the kiter is pursuit evidence without an attack");
        Check(!RetreatThreatRules.ClosesOnPlayer(closing,(4,4),kitePlayer,[kitePlayer,otherPlayer]),
            "An NPC step that closes on both players does not identify a pursuer");
        Check(RetreatThreatRules.HealthFloor(118,60)==178,"retreat starts before the next hit spends the reserve");
        Check(RetreatThreatRules.HealthFloor(10,int.MaxValue)==int.MaxValue,"retreat budget cannot overflow");
        Check(RetreatThreatRules.ActiveHealthFloor(105,0,251,4000)==105,"old travel hit cannot permanently block a full-health hunt");
        Check(RetreatThreatRules.ActiveHealthFloor(105,0,251,100)==502,"recent heavy damage retains immediate escape margin");
        Check(RetreatThreatRules.ActiveHealthFloor(105,20,251,4000)==125,"current fight damage supplies its own reserve margin");
        Check(RetreatThreatRules.ActiveHealthFloor(105,80,20,100)==185,"a smaller recent hit never lowers the current fight margin");
        var local=new PlaytestRetreat();local.Observe(1,4,4,true);local.Observe(2,4,4,false);
        Check(local.Direction(map with {Portals=[new(4,3,0,DestinationMapId:1)]},new WorldDoors(),4,4,(_,_)=>false,(x,y)=>x==6&&y==4?0:10)==3,
            "local escape wins over leaving through a return portal");
        Check(new PlaytestRetreat().Direction(map,new WorldDoors(),4,4,(_,_)=>false,(x,y)=>100-x)==3,
            "retreat makes lower-exposure progress even if no tile has zero exposure");
        var refused=new PlaytestRetreat();refused.RefusedStep(4,4,5,4,1000);
        Check(refused.Direction(map,new WorldDoors(),4,4,(_,_)=>false,(x,y)=>x==6&&y==4?0:10,1001)!=3,
            "settled refused escape edge selects a different first step");
        Check(refused.Direction(map,new WorldDoors(),4,4,(_,_)=>false,(x,y)=>x==6&&y==4?0:10,17000)==3,
            "temporary escape edge exclusions expire");
        Check(PlaytestGatherSafety.IsBudgetedHand("collect",[0,1,2],100),"explicit hand resources can use a health budget");
        Check(!PlaytestGatherSafety.IsBudgetedHand("collect",[3],100),"hand reserve cannot admit ore as collection");
        Check(!PlaytestGatherSafety.IsBudgetedHand("attack",[0],100),"hand reserve cannot authorize attacks");
        Check(!PlaytestGatherSafety.IsBudgetedHand("collect",[0],null),"hand collection requires an explicit reserve");
        Check(!PlaytestGatherSafety.CanStartHand(5) && PlaytestGatherSafety.CanStartHand(6),"hand challenge requires arrival-time clearance");
        Check(PlaytestGatherSafety.CanStartHand(null),"unguarded collection does not require lure");
        Check(PlaytestGatherSafety.HandGuardianClosing(2) && !PlaytestGatherSafety.HandGuardianClosing(3),"closing guardian cancels before melee");
        Check(PlaytestGatherSafety.HandInterrupted(362,510),"hand collection retreats on first hit before another burst");
        Check(!PlaytestGatherSafety.HandInterrupted(510,510),"healthy hand collection is uninterrupted");
        var damageArea=new PlaytestDamageArea();damageArea.Observe(409,2,44,3,1000);
        Check(damageArea.Contains(409,2,44,4,1200),"unseen attack invalidates adjacent recovery target");
        Check(!damageArea.Contains(409,2,39,3,1200),"recovery can leave the damage footprint");
        Check(!damageArea.Contains(409,3,44,3,1200),"new scene does not inherit old damage coordinates");
        Check(!damageArea.Contains(409,2,44,3,17000),"old damage footprint expires");
        var incoming=new CombatHit(12,18000,false){NpcSourceId=0};
        Check(PlaytestDamageArea.Source([incoming],12,18100)==0,"exact incoming hit identifies its NPC");
        Check(PlaytestDamageArea.Source([incoming],12,18100,incoming)==null,
            "a health correction cannot reuse an already observed hit");
        Check(PlaytestDamageArea.Source([incoming,incoming with {NpcSourceId=null}],12,18100)==null,
            "a second hit from another source cannot clear the footprint");
        Check(PlaytestDamageArea.Source([incoming],13,18100)==null
            && PlaytestDamageArea.Source([incoming],12,19000)==null,"mismatched or stale damage keeps the guard");
        Check(PlaytestDamageArea.Source([incoming,incoming with {NpcSourceId=null}],24,18100)==null,
            "combined damage is not assigned to the last attacker");
        bool PairedKill(int loss=4,int delay=1,int x=31,int scene=3,bool mixed=false,bool exact=true)
        {
            var local=new PlaytestDamageArea();
            if(mixed)local.Observe(1178,3,31,9,17900,1);
            local.ObserveLoss(1178,3,31,9,18000,[incoming],12,null);
            local.ObserveLoss(1178,scene,x,9,18000+delay,[incoming],loss,incoming,exact?incoming:incoming with {});
            return local.ConfirmHeldKill(1178,scene,x,9,0,18400);
        }
        Check(PairedKill() && PairedKill(loss:3) && !PairedKill(loss:2),
            "immediate corrections in the observed rounding band preserve the defeated attacker's identity");
        Check(!PairedKill(loss:9) && !PairedKill(delay:51) && !PairedKill(exact:false),
            "unrelated, delayed and copied hit evidence keep the damage guard");
        Check(!PairedKill(x:32) && !PairedKill(scene:4) && !PairedKill(mixed:true),
            "movement, new scene and multiple attackers cannot clear the damage guard");
        var guard=new PlaytestDamageArea();
        guard.ObserveLoss(1178,3,31,9,18100,[],12,null);
        Check(guard.GuardReason(31,9)=="no-new-hit" && !guard.ConfirmHeldKill(1178,3,31,9,0,18400),
            "HP loss without a new hit keeps the rest exclusion");
        damageArea.ObserveLoss(1178,3,31,9,18100,[incoming],12,null);
        Check(damageArea.GuardReason(31,10)=="different-tile" && damageArea.GuardReason(31,9)=="different-attacker",
            "rest diagnostics distinguish displacement from a surviving attacker");
        Check(!damageArea.ConfirmHeldKill(1178,4,31,9,0,18400)
            && !damageArea.ConfirmHeldKill(1178,3,31,10,0,18400)
            && !damageArea.ConfirmHeldKill(1178,3,31,9,1,18400),"scene, location and attacker must all match");
        Check(damageArea.ConfirmHeldKill(1178,3,31,9,0,18400)
            && !damageArea.Contains(1178,3,31,9,18401),"defeated attacker's hold can pass independent safety checks");
        damageArea.Observe(1178,3,31,9,18500);
        damageArea.Observe(1178,3,31,9,19500,0);
        Check(!damageArea.ConfirmHeldKill(1178,3,31,9,0,20000)
            && damageArea.Contains(1178,3,31,9,20001),"an unknown hit survives a subsequent known kill");
        Check(PlaytestGatherSafety.ShouldStop(399,400,410,null,10),"ordinary gathering still cancels on a one-HP hit");
        Check(!PlaytestGatherSafety.ShouldStop(390,400,410,250,20),"explicit mining budget tolerates a bounded hit");
        Check(!PlaytestGatherSafety.ShouldStop(246,300,410,1,20),"a safe active harvest may finish below the old sixty-percent floor");
        Check(PlaytestGatherSafety.ShouldStop(102,150,410,1,0),"requested reserve cannot weaken the quarter-health floor");
        Check(!PlaytestGatherSafety.ShouldStop(120,150,410,1,20),"predicted next hit does not cancel budgeted mining");
        Check(!PlaytestGatherSafety.ShouldStop(300,390,410,250,160),"historical damage does not raise the active reserve");
        Check(!PlaytestGatherSafety.ShouldStop(350,390,410,350,20),"mining continues at reserve equality");
        Check(PlaytestGatherSafety.ShouldStop(349,390,410,350,20),"mining stops only after crossing the explicit reserve");
        Check(!PlaytestGatherSafety.ShouldStop(100,150,400,100,200),"exactly25percent continues mining");
        Check(PlaytestGatherSafety.ShouldStop(99,150,400,100,200),"below25percent stops mining");
        Check(!PlaytestGatherSafety.ShouldStop(400,410,410,250,int.MaxValue),"extreme historical hit cannot cancel healthy mining");
        Check(ObservedHealthLoss.Between(470,470,410,410)==0,"equipment HP clamp is not an incoming hit");
        Check(ObservedHealthLoss.Between(470,470,390,410)==20,"damage beyond an equipment clamp still counts");
        Check(ObservedHealthLoss.Between(380,470,370,410)==10,"max HP reduction below prior missing health cannot hide damage");
        Check(ObservedHealthLoss.Between(380,410,370,470)==10,"max HP increase cannot hide damage");
        Check(ObservedHealthLoss.Between(380,410,390,410)==0,"healing is not negative damage");
        Check(PlaytestKiting.Direction(10,10,5,5,4,5,(_,_,_,_)=>true)==3,
            "adjacent bow user backs away to aligned range two");
        Check(PlaytestKiting.Direction(10,10,6,5,4,5,(_,_,_,_)=>true) is null,
            "already aligned range two needs no kite movement");
        Check(PlaytestKiting.Direction(10,10,5,5,4,5,(_,_,_,_)=>false) is null,
            "boxed-in kiting does not bypass collision");
        var enteredMelee=false;
        Check(!PlaytestKiting.HasRoom(5,56,(fx,fy,x,y)=>x==4 && y==56),
            "kiting rejects the one-exit Moon Frog trap geometry");
        Check(PlaytestKiting.HasRoom(5,56,(fx,fy,x,y)=>x==4 && y==56 || x==6 && y==56),
            "kiting permits terrain with two confirmed open exits");
        Check(PlaytestKiting.OtherThreatNear(12,35,[(12,36)]),
            "ranged firing position detects adjacent unrelated threat before another shot");
        Check(PlaytestKiting.OtherThreatNear(12,35,[(12,37)]),
            "ranged threat guard includes two-tile early separation margin");
        Check(!PlaytestKiting.OtherThreatNear(12,35,[(12,38)]),
            "distant unrelated threat does not force ranged disengagement");
        Check(!PlaytestKiting.CanFire(1,0,2,true),"Kiting never degrades into point-blank damage trading");
        Check(PlaytestKiting.CanFire(2,0,2,true),"Kiting permits a confirmed two-tile firing lane");
        Check(!PlaytestKiting.CanFire(1,1,2,true),"Kiting does not invent diagonal shots");
        Check(!PlaytestKiting.CanFire(3,0,2,true),"Kiting respects weapon range");
        Check(PlaytestKiting.BowRange(1124)==2 && PlaytestKiting.CanFire(2,0,2,true)
            && !PlaytestKiting.CanFire(3,0,2,true),"Frost Bow kites at two tiles without Lotus range");
        Check(PlaytestKiting.BowRange(1123)==3 && PlaytestKiting.CanFire(3,0,3,true),
            "Lotus Longbow admits three-tile attacks");
        Check(PlaytestKiting.Approach(10,10,7,4,4,4,(_,_,_,_)=>true,range:3)?.Steps==0,
            "Lotus Longbow keeps an available three-tile firing position");

        Check(PlaytestKiting.CanFire(1,0,2,false),"Ordinary combat retains adjacent bow use");
        Check(!PlaytestKiting.CanFire(0,0,2,true),"Kiting never attacks its own tile");
        var firing=PlaytestKiting.Approach(20,20,10,5,8,5,
            (fx,fy,x,y)=>!PlaytestKiting.OtherThreatNear(x,y,[(4,5)]));
        Check(firing is {Steps:0},"A guardian near the enemy does not exclude an already safe opposite-side firing position");
        Check(PlaytestKiting.Approach(20,20,10,5,8,5,(_,_,_,_)=>false) is {Steps:0},
            "An existing firing position needs no invented movement");
        Check(PlaytestKiting.Approach(20,20,15,5,8,5,(_,_,_,_)=>false) is null,
            "Ranged approach cannot invent a route through blocked terrain");
        Check(PlaytestKiting.Approach(20,20,10,5,8,5,(_,_,_,_)=>true,0,(_,_)=>false) is null,
            "Standing on a firing tile does not bypass its danger check");
        bool CrewClear(int x,int y)=>!PlaytestKiting.OtherThreatNear(x,y,[(8,12)]);
        var crewEscape=PlaytestKiting.Approach(14,17,9,13,9,11,
            (_,_,x,y)=>CrewClear(x,y),0,CrewClear);
        Check(crewEscape is {Direction:3,Steps:>0},
            "Shady crew geometry leaves an unsafe range-two firing tile toward safe east separation");
        Check(PlaytestKiting.Approach(14,17,9,13,9,11,
            (_,_,_,_)=>false,0,CrewClear) is null,
            "A second crew member with blocked exits cannot bypass separation or collision");
        Check(PlaytestKiting.Approach(12,12,6,4,5,5,(_,_,_,_)=>true,
            targetId:9,nearbyThreats:[(9,5)]) is {TargetId:9,Steps:2,Direction:2},
            "Kiting chooses the quieter reachable firing tile when both are two steps away");
        var edgeThreats=new[]{(10,13),(11,11),(7,15)};
        bool EdgeTile(int x,int y)=>x>=0 && y>=0 && x<14 && y<15 && (x,y)!=(13,13);
        Check(PlaytestKiting.SeparationStep(14,17,11,14,11,13,edgeThreats,
            (_,_,x,y)=>EdgeTile(x,y),EdgeTile)==3,
            "Crew edge geometry escapes east without requiring an already reachable firing tile");
        Check(PlaytestKiting.SeparationStep(14,17,11,14,11,13,edgeThreats,
            (_,_,_,_)=>false,EdgeTile) is null,
            "Blocked escape never invents a step");
        Check(PlaytestKiting.SeparationStep(14,17,11,14,11,13,edgeThreats,
            (_,_,x,y)=>EdgeTile(x,y),(_,_)=>false) is null,
            "Escape cannot bypass portal or room exclusions");
        Check(PlaytestKiting.SeparationStep(14,17,11,14,11,13,
            edgeThreats.Append((12,13)).ToArray(),(_,_,x,y)=>EdgeTile(x,y),EdgeTile) is null,
            "Escape cannot step into a second crew member's separation margin");
        var kiteDirection=PlaytestKiting.Direction(10,10,5,5,4,4,(fx,fy,x,y)=>{
            enteredMelee|=Math.Abs(x-4)+Math.Abs(y-4)<2;return true;});
        Check(kiteDirection is not null && !enteredMelee,
            "diagonal approach chooses ranged alignment without entering melee");
        return checks;
    }
}
