using Endless.Apple.Protocol;
using Endless.Apple.Playtest;
using Endless.Apple.World;
internal static class EmergencyMeleeTests
{
    public static async Task<int> RunAsync()
    {
        var checks=0;void Check(bool ok,string why){if(!ok)throw new Exception(why);checks++;}
        var threats=new[]{(X:39,Y:47),(X:38,Y:45)};
        Check(!PlaytestEmergencyMelee.ApproachHasRoom(40,46,threats,(x,y)=>(x,y) is (39,46) or (40,45)),"fatal pocket approach loses its way back to pursuing pack");
        Check(PlaytestEmergencyMelee.ApproachHasRoom(5,5,[(4,5)],(_,_)=>false),"isolated target retains intentional one-approach combat");
        (int X,int Y)[] pack=[(32,23),(31,24),(33,24)];
        Check(!PlaytestEmergencyMelee.ClearReturnStep(32,24,pack)
            && !PlaytestEmergencyMelee.ClearReturnStep(32,25,pack),
            "return avoids both the observed three-sided pocket and its closing approach");
        Check(PlaytestEmergencyMelee.ClearReturnStep(32,26,pack)
            && PlaytestEmergencyMelee.ClearReturnStep(31,26,pack),"one enemy two tiles away leaves a way out");
        bool Clear(int fx,int fy,int tx,int ty)=>PlaytestEmergencyMelee.ClearReturnStep(tx,ty,pack);
        Check(PlaytestRoute.NextDirection(44,36,32,26,32,9,Clear,(_,_)=>0) is 1 or 3,
            "a defensive return can detour to either flank without walking into a pack");
        var npcs=new[]{new WorldNpc(1,838,1,0,0){HealthPercent=80},new WorldNpc(2,838,0,1,0){HealthPercent=20},new WorldNpc(3,888,0,-1,0)};
        Check(PlaytestEmergencyMelee.Target(npcs,42,0,0,new HashSet<int>{838},1000)?.Id==2,"weak adjacent eligible blocker preferred");
        Check(PlaytestEmergencyMelee.Target(npcs,42,0,0,new HashSet<int>{838},1000,1)?.Id==1,"retain attacked blocker rather than switch swings");
        var blocker=npcs[0] with {HealthPercent=null};
        var boxed=new BoxedCombatWatch();
        for(int n=0;n<20;n++)boxed.Record(1,31,9,blocker,n*600);
        Check(boxed.Unconfirmed(1,31,9,blocker,12000,5000),"same blocker, incoming damage and no feedback require fresh combat state");
        Check(!boxed.Unconfirmed(1,31,9,blocker,11999,5000),"allow time for a normal fight");
        Check(!boxed.Unconfirmed(1,31,9,blocker,12000,-1),"quiet tile cannot trigger combat refresh");
        Check(!boxed.Unconfirmed(1,31,9,npcs[0],12000,5000),"known target HP preserves combat");
        Check(!boxed.Unconfirmed(2,31,9,blocker,12000,5000),"scene change discards old combat");
        Check(!boxed.Unconfirmed(1,31,9,npcs[1] with {HealthPercent=null},12000,5000),"new blocker starts a fresh fight");
        boxed.Record(1,31,9,blocker,16000);
        Check(!boxed.Unconfirmed(1,31,9,blocker,16600,16100),"interrupted combat starts fresh");
        checks+=await Boxed(false,heldFight:true);
        checks+=await Boxed(false,recover:true,heldEscape:true);
        checks+=await Boxed(false,recover:true,policy:true,sealedThreat:true);checks+=await Boxed(false);checks+=await Boxed(true);checks+=await Boxed(false,openRoute:true);checks+=await Boxed(false,recover:true);checks+=await Boxed(true,recover:true);checks+=await Boxed(false,recover:true,policy:true);checks+=await Boxed(false,recover:true,manual:true);return checks;
    }
    private static async Task<int> Boxed(bool wrongGear,bool openRoute=false,bool recover=false,bool policy=false,bool manual=false,bool sealedThreat=false,bool heldFight=false,bool heldEscape=false)
    {
        var checks=0;void Check(bool ok,string why){if(!ok)throw new Exception(why);checks++;}
        byte[] N(int n,int width)=>EoWire.Number(n,width);
        byte[] Item(int id)=>[..N(id,2),1,1,1,1,1,1,1,1];
        var world=new RechargedWorldState(42);using var peer=new SyntheticPeerStream();
        using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(6));
        var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,sealedThreat?RechargedWireVersion.Current0458:RechargedWireVersion.Legacy0457);
        void Send(byte[] body)
        {
            if(sealedThreat)(body[0],body[1])=RechargedIdentifiers.Outgoing(body[0],body[1]);
            peer.Receive(EoWire.Frame(RechargedSession.Transform(body,world.Entered?20:6,true)));
        }
        var actor=Enumerable.Repeat((byte)1,52).ToArray();N(42,2).CopyTo(actor,0);N(sealedThreat || heldFight || heldEscape?100:20,3).CopyTo(actor,18);N(100,3).CopyTo(actor,21);
        N(2,2).CopyTo(actor,40);N(3,2).CopyTo(actor,42);
        Send([13,224,65,255,..actor,255]);Send([13,220,..N(7,2),..N(1,2),(byte)(sealedThreat?3:2),1,1,255]);
        Send([241,226,..N(0,2),..N(70,2)]);Send([241,227,1,..Item(2),..Item(3),..Enumerable.Range(0,21).SelectMany(_=>Item(0))]);
        Send([5,30,3,4,1,254,254,1,254,254,1,255]);
        var catalog=new NpcCatalog();var header=Enumerable.Repeat((byte)1,13).ToArray();"ENF"u8.CopyTo(header);header[10]=5;header[11]=58;
        var record=Enumerable.Repeat((byte)1,85).ToArray();record[11]=3;catalog.Append([..header,2,65,..record]);
        var map=new WorldMap("Boxed",3,3,0,Enumerable.Range(0,14).Select(_=>(IReadOnlyList<MapTile>)Array.Empty<MapTile>()).ToArray())
            {RestrictedTiles=(from x in Enumerable.Range(0,3) from y in Enumerable.Range(0,3) where (x,y)!=(0,0) && (x,y)!=(sealedThreat?2:1,0) select (x,y)).ToHashSet()};
        var attacks=0;var started=false;var done=false;var repeated=false;var trace=new List<string>();PlaytestController? controller=null;
        var observedSafety=false;var cleared=false;
        controller=new(new ItemCatalog(),catalog,line=>
        {
            using var doc=System.Text.Json.JsonDocument.Parse(line);var r=doc.RootElement;
            var status=r.GetProperty("status").GetString();if(trace.Count<30)trace.Add(line);
            if(status=="held-attacker-defeated")cleared=true;
            if(heldFight && status=="confirmed")
            {
                Check(attacks==2 && world.Player?.Hp==90 && cleared,"only own confirmed held kill releases its matching damage footprint");
                controller!.Enqueue(new(90,"observe",Section:"rest-site"));
            }
            if(policy && status=="confirmed" && r.TryGetProperty("id",out var policyId) && policyId.GetInt64()==1)
                {
                    Check(attacks==0,"policy acknowledgment itself sends no attack");
                    if(sealedThreat)controller!.Enqueue(new(2,"observe",Section:"safety"));
                }
            if(sealedThreat && status=="observed" && r.TryGetProperty("id",out var safetyId) && safetyId.GetInt64()==2)
            {
                Check(!r.GetProperty("changes").GetProperty("immediateDanger").GetBoolean(),"sealed Bogoman does not veto guarded scouting or trigger idle escape");
                observedSafety=true;
            }
            if(status=="retreating")Check(world.Entered && !world.TransitionPending,"idle recovery must wait for a ready scene");
            if(sealedThreat && observedSafety && !repeated)
            {
                repeated=true;
                controller!.Enqueue(new(3,"walk",MapId:55,X:1,Y:0,DirectStep:true,MinFightHp:51,CombatReserveHp:50,
                    EmergencyMeleeDefinitions:[1],RecoveryMeleeLoadout:[2,3]));
            }
            if(sealedThreat && status=="blocked" && r.TryGetProperty("id",out var walkId) && walkId.GetInt64()==3)
            {
                Check(r.GetProperty("reasonCode").GetString()=="route-unreachable","blocked scout tile is returned to the farmer for replanning");
                controller!.Enqueue(new(4,"refresh",MapId:55));
            }
            if(sealedThreat && status=="attempted" && r.TryGetProperty("id",out var refreshId) && refreshId.GetInt64()==4)
            {
                Check(!trace.Any(l=>l.Contains("\"cause\":\"action-danger\"")),"a separated hostile does not start a scout rejection/escape loop");
                Check(world.WorldRefreshRequestsSent==1,"scouting can refresh the scene once when the only hostile is behind a wall");
                controller!.RequestSafeStop();
            }
            if(sealedThreat && status=="safe-stop-confirmed")
                {Check(attacks==0,"a separated Bogoman across a wall permits a confirmed shutdown without attacking");done=true;}
            if(manual && status=="rejected" && r.TryGetProperty("id",out var manualId) && manualId.GetInt64()==1)
            {Check(attacks==0,"manual control rejects automatic recovery instead of stranding its owner");done=true;stop.Cancel();}
            if(recover && status=="recovering" && r.TryGetProperty("id",out var recoveryId) && recoveryId.GetInt64()==1)
                Check(true,"explicit recovery is acknowledged and arms its emergency melee policy");
            if(recover && wrongGear && status=="recovering" && r.TryGetProperty("id",out var repeatedId) && repeatedId.GetInt64()==3)
            {Check(attacks==0,"recovery request is acknowledged during active retreat without bypassing gear");done=true;stop.Cancel();}
            if(wrongGear && recover && status=="cancelled" && r.TryGetProperty("id",out var staleId) && staleId.GetInt64()==2)
            {
                Check(!world.MovePending && attacks==0,"late hunt walk is cancelled before dispatch while escape owns movement");
                controller!.Enqueue(new(3,"recover",MapId:55,RecoveryIntent:"heal",MinFightHp:51,CombatReserveHp:50,
                    EmergencyMeleeDefinitions:[1],RecoveryMeleeLoadout:[9,3]));
            }
            if(openRoute && status=="movement-requested" && attacks==1)
            {Check(world.Npcs.Any(n=>n.Id==7 && n.DiedMilliseconds is null),"reopened route is taken while attacked blocker still lives");done=true;stop.Cancel();}
            if(wrongGear && status=="retreat-blocked")
            {
                if(recover)
                {
                    if(!repeated){repeated=true;controller!.Enqueue(new(2,"walk",MapId:55,X:1,Y:0,DirectStep:true,MinFightHp:51,CombatReserveHp:50,
                        EmergencyMeleeDefinitions:[1],RecoveryMeleeLoadout:[9,3]));}
                }
                else {Check(attacks==0,"wrong equipped gear prevents emergency attacks");done=true;stop.Cancel();}
            }
            if(status=="emergency-kill")controller!.Enqueue(new(90,"observe",Section:heldEscape?"rest-site":"all"));
            if(r.TryGetProperty("id",out var id) && id.GetInt64()==90)
            {
                if(heldFight || heldEscape)Check(cleared && !r.GetProperty("changes").GetProperty("safe").GetBoolean(),
                    "a cleared footprint still requires quiet time: "+string.Join(";",trace));
                else Check(r.GetProperty("changes").GetProperty("recovery-combat").GetArrayLength()==1,"own killing blow enters observable kill ledger once");
                done=true;stop.Cancel();
            }
        },()=>stop.Cancel(),manualControl:manual);
        peer.Written=frame=>
        {
            var b=RechargedSession.Transform(frame.AsSpan(2),9,false);
            if(b[0]!=35 || b[1]!=102)return;
            attacks++;
            if(heldFight && attacks==1)
            {
                Send([46,220,..N(42,2),..N(7,2),50,..N(1,4),1,1]);
                return;
            }
            Check(attacks==(heldFight?2:1),"held melee repeats a confirmed strike, emergency attack checks for a new exit");
            if(heldFight || heldEscape)Send([35,220,..N(7,2),..N(1,1),..N(1,1),..N(42,2),..N(90,1),..N(1,1),..N(10,4),1]);
            if(openRoute)
            {
                Send([46,220,..N(42,2),..N(7,2),50,..N(1,4),1,1]);
                map=map with {RestrictedTiles=new HashSet<(int,int)>()}; // Escape opens while the target is still alive.
            }
            else Send([46,220,..N(42,2),..N(7,2),1,..N(100,4),1,2]);
        };
        try
        {
            await world.RunAsync(peer,session,new RechargedWelcome(1,55,1,2,100){SessionId=42,Experience=heldFight?new(0,100,0):null},w=>
            {
                if(w.Entered && !started)
                {
                    started=true;
                    if(heldFight)controller.Enqueue(new(1,"fight",MapId:55,X:0,Y:0,Target:7,MinFightHp:51,CombatReserveHp:50,
                        HuntContinuation:true,HoldPosition:true,EmergencyMeleeDefinitions:[1],RecoveryMeleeLoadout:[2,3]));
                    else controller.Enqueue(new(1,recover?"recover":"walk",MapId:55,X:0,Y:0,MinFightHp:51,CombatReserveHp:50,RecoveryIntent:policy?"policy":null,
                    EmergencyMeleeDefinitions:[1],RecoveryMeleeLoadout:[wrongGear?9:2,3]));}
                controller.Tick(w,map);
            },stop.Token,tick:w=>controller.Tick(w,map));
        }
        catch(OperationCanceledException)when(stop.IsCancellationRequested){}
        Check(done && attacks==(wrongGear||manual||sealedThreat?0:heldFight?2:1),"bounded boxed test completes without movement or mutation replay: "+string.Join(";",trace)+" gear="+string.Join(",",world.Equipment?.Slots??[])+" entered="+world.Entered+" attack="+world.AttackStatus);
        return checks;
    }
}
