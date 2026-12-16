using Endless.Apple.Protocol;
using Endless.Apple.World;
using Endless.Apple.Playtest;

internal static class NpcCombatOutcomeTests
{
    private static byte[] N(int n,int width)=>EoWire.Number(n,width);
    private static byte[] Appearance(int id)=>[13,220,..N(id,2),..N(2,2),4,5,1,255];
    private static byte[] Outcome(int id,int health,int flags=0,int damage=12,int killed=0)=>[46,220,..N(42,2),..N(id,2),..N(health,1),..N(damage,4),..N(flags,1),..N(killed,1)];
    public static int Run()
    {
        var checks=0;void Check(bool ok,string why){if(!ok)throw new Exception("NPC combat outcomes: "+why);checks++;}
        var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,RechargedWireVersion.Current0458);
        var normalized=Outcome(0,60);
        Check(session.Decode(RechargedSession.Transform([39,45,..normalized[2..]],6,true)).SequenceEqual(normalized),"current raw39/45 maps to the established outcome handler");
        foreach(var id in new[]{0,1,64008})
        {
            var world=new RechargedWorldState(42);world.Apply(Appearance(id));
            Check(world.Apply(Outcome(id,60)) && world.Npcs.Single() is {HealthPercent:60} npc && npc.Id==id && npc.Hits.Single() is {Damage:12,AttackerId:42},"full opaque NPC keys, including zero, receive authoritative outcomes");
            Check(!world.Npcs.Single().Hits.Single().KillingBlow,"ordinary damage does not assert kill credit");
            var original=world.Npcs.Single();
            for(var health=0;health<=252;health++)
            {
                var parsed=NpcCombat.Parse(Outcome(id,health)).Outcomes.Single();
                Check(parsed.NpcId==id && parsed.HealthPercent==Math.Min(100,health),"current6382f8 clamps every valid health char to0..100");
            }
            for(var flags=0;flags<=252;flags++)
            {
                world.Apply(Outcome(id,60,flags));
                Check(world.Npcs.Single().Hits.Last().Critical==((flags%8)/4==1),"current513ba3..513c71 tests only packed bit2 for critical feedback");
            }
            Check(world.Npcs.Single().Hits.Count==8,"repeated outcomes retain bounded feedback");
            world.Apply(Outcome(id,252));Check(world.Npcs.Single().HealthPercent==100,"clamping applies through actual world state, not only parsing");
            var before=world.Npcs.Single();
            foreach(var bad in new byte[][]{Outcome(id,50)[..^1],[..Outcome(id,50),255],[..Outcome(id,50),..new byte[]{1,254,255,1,254,254,254,1,1}]})
            {
                try{world.Apply(bad);throw new Exception("Malformed combat accepted.");}catch(InvalidDataException){checks++;}
                Check(ReferenceEquals(before,world.Npcs.Single()),"malformed later outcome preserves all prior state atomically");
            }
            world.Apply(Outcome(100,50));Check(world.Npcs.Count==1,"unknown NPC does not materialize from damage");
            world.Apply(Outcome(id,0,killed:1));var dead=world.Npcs.Single();
            Check(dead.Hits.Last().KillingBlow && dead.Hits.Last().AttackerId==42,"explicit lethal packet retains the actual killing player independently of EXP");
            Check(dead.DiedMilliseconds is not null && !world.IsOccupied(3,4),"zero or positive key death releases collision immediately");
            world.Apply(Outcome(id,90));Check(ReferenceEquals(dead,world.Npcs.Single()),"late damage cannot revive a dying NPC");
            Check(world.PurgeDeadNpcs(dead.DiedMilliseconds!.Value+700) && world.Npcs.Count==0,"known death purges after the existing fade");
        }
        foreach(var action in new byte[]{7,17})
        {
            byte[] wire=[action,46,..N(60002,2),..N(872,2),..N(8,1),..N(44,1),..N(12,1)];
            RechargedIdentifiers0459.NormalizeIncoming(wire);
            Check(wire[0]==WorldNpc.SingleAppearanceAction && wire[1]==220,"single appearance incoming identity");
            var spawned=new RechargedWorldState(42);Check(spawned.Apply(wire) && spawned.Npcs.Single() is {Id:60002,DefinitionId:872,X:8,Y:44,Direction:2,StatusMode:1},"single quest actor created without terminator");
            var moved=(byte[])wire.Clone();moved[6]=N(9,1)[0];Check(spawned.Apply(moved) && spawned.Npcs.Single() is {X:9} && spawned.Npcs.Count==1,"single creation refreshes an existing network instance without duplicating it");
            Check(spawned.Apply(Outcome(60002,75)) && spawned.Npcs.Single().HealthPercent==75,"single actor receives normal authoritative combat feedback");
            var retained=spawned.Npcs.Single();
            foreach(var bad in new[]{wire[..^1],(byte[])[..wire,255],(byte[])[..wire[..6],..N(250,1),..wire[7..]]})
            {try{spawned.Apply(bad);throw new Exception("Malformed single appearance accepted.");}catch(InvalidDataException){checks++;}Check(ReferenceEquals(retained,spawned.Npcs.Single()),"bad spawn is atomic");}
        }
        var questAttacker=new WorldNpc(1,872,7,46,0){AttackTargetKind=1,AttackTargetId=42,AttackObservedMilliseconds=1000};
        var questStats=new NpcReferenceStats(1,0,1800,0,1,3,20,12,12,false);
        Check(PlaytestFightEligibility.CanTarget(15,questStats,questAttacker,42,1001),"observed hostile quest NPC can be fought");
        Check(!PlaytestFightEligibility.CanTarget(15,questStats,questAttacker,43,1001),"another player's quest fight is not admitted");
        Check(!PlaytestFightEligibility.CanTarget(15,questStats,questAttacker,42,16001) && !PlaytestFightEligibility.CanTarget(15,questStats,questAttacker,42,999),"stale or future retaliation evidence is not admitted");
        Check(!PlaytestFightEligibility.CanTarget(15,questStats with {Hp=0},questAttacker,42,1001) && !PlaytestFightEligibility.CanTarget(6,questStats,questAttacker,42,1001),"noncombat services stay excluded");
        Check(!PlaytestFightEligibility.CanTarget(15,questStats,questAttacker with {AttackObservedMilliseconds=null},42,1001),"quest HP alone is not hostility evidence");
        var crowded=new RechargedWorldState(42);
        var fullScene=new List<byte>{13,220};
        for(var id=0;id<1024;id++)fullScene.AddRange(Appearance(id)[2..]);
        Check(crowded.Apply(fullScene.ToArray()) && crowded.Npcs.Count==1024,"exactly 1024 nearby creatures fit");
        Check(crowded.Apply(Appearance(1023)) && crowded.Npcs.Count==1024,"capacity allows refreshing an existing creature");
        try{crowded.Apply(Appearance(1024));throw new Exception("Overflowing NPC capacity accepted.");}
        catch(InvalidDataException){Check(crowded.Npcs.Count==1024,"capacity rejects a new actor without changing the scene");}
        var desktop=new RechargedWorldState(42){DesktopActorTiming=true};
        desktop.Apply(Appearance(7));desktop.Apply(Outcome(7,65));
        var damaged=desktop.Npcs.Single();
        Check(damaged.HealthBarUntilMilliseconds==RechargedWorldState.ActorTickDeadline(damaged.Hits.Single().StartedMilliseconds,400),
            "player strikes use the four-tick Mac health meter");
        desktop.Apply(Outcome(7,0,killed:1));
        var desktopDeath=desktop.Npcs.Single();
        var start=RechargedWorldState.ActorTickDeadline(desktopDeath.DiedMilliseconds!.Value,0);
        Check(desktopDeath.DeathOpacity(start+499)==255 && desktopDeath.DeathOpacity(start+500)==226,
            "desktop corpse stays opaque until the remaining counter reaches nine");
        Check(desktopDeath.DeathSoundDeadline(desktopDeath.DiedMilliseconds.Value)==start+700,"desktop sound triggers before the seventh decrement");
        Check(desktopDeath.DeathOpacity(start+1399)==26 && desktopDeath.DeathOpacity(start+1400)==0,"desktop opacity follows discrete timer phases");
        Check(!desktop.PurgeDeadNpcs(start+1399) && desktop.PurgeDeadNpcs(start+1400),"desktop death expires on the fourteenth actor tick");
        return checks;
    }
}
