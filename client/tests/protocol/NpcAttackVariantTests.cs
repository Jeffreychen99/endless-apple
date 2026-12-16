using Endless.Apple.Protocol;
using Endless.Apple.World;
internal static class NpcAttackVariantTests
{
    private static byte[] N(int value,int width)=>EoWire.Number(value,width);
    private static byte[] Strike(int source,int target,int kind=1,int animate=1,int health=50)=>[35,220,..N(source,2),..N(3,1),..N(kind,1),..N(target,2),..N(health,1),..N(animate,1),..N(10,4),1];
    public static int Run()
    {
        var checks=0;void Check(bool ok,string why){if(!ok)throw new Exception(why);checks++;}
        var world=new RechargedWorldState(42);
        var actor=Enumerable.Repeat((byte)1,52).ToArray();N(42,2).CopyTo(actor,0);N(100,3).CopyTo(actor,18);N(100,3).CopyTo(actor,21);
        world.Apply([13,224,.."Preview"u8.ToArray(),255,..actor,255]);world.Apply([13,220,..N(0,2),..N(1,2),..N(5,1),..N(5,1),..N(0,1),255]);
        Check(world.Npcs.Single().Id==0,"existing appearance cache supports opaque NPC key zero");
        var row=NpcAttack.Parse(Strike(0,42)).Single();Check(row.NpcId==0 && row.Animate && row.TargetId==42,"zero source parses with verified shape");
        world.Apply(Strike(0,42));Check(world.Player!.Hp==90 && world.NpcCombatIssue is null && world.Npcs.Single().AttackStartedMilliseconds is not null,"zero source animates and applies exact own damage");
        Check(world.Npcs.Single() is {AttackTargetKind:1,AttackTargetId:42,AttackObservedMilliseconds:not null},"server attack recipient is retained for passive retaliation");
        Check(world.Player!.Hits.Last() is {NpcSourceId:0,AttackerId:null,Damage:10},"incoming attacker key zero is distinct from player and environmental damage");
        var paired=new RechargedWorldState(42);
        paired.Apply([13,224,.."Preview"u8.ToArray(),255,..actor,255]);
        byte[] Vitals(int hp)=>[21,232,..N(hp,3),..N(20,3),..N(50,2)];
        paired.Apply(Strike(0,42));
        var original=paired.Player!.Hits.Single();
        paired.Apply(Vitals(87));
        Check(ReferenceEquals(paired.NpcHitBeforeVitals,original) && paired.Player!.Hp==87
            && paired.Player.Hits.Single().Damage==10,"absolute HP preserves its preceding hit without duplicating it");
        paired.Apply(Vitals(84));
        Check(paired.NpcHitBeforeVitals is null,"a second correction cannot reuse an attack");
        paired.Apply(Strike(0,42));paired.Apply(Strike(0,43));paired.Apply(Vitals(71));
        Check(paired.NpcHitBeforeVitals is null,"intervening packets break the pair");
        var pose=world.Npcs.Single().AttackStartedMilliseconds;
        foreach(var flag in new[]{0,2,7,252})
        {row=NpcAttack.Parse(Strike(0,42,animate:flag)).Single();Check(!row.Animate && row.Damage==10,"only exact animation1 starts pose");world.Apply(Strike(0,42,animate:flag));Check(world.Npcs.Single().AttackTargetId==42 && world.Npcs.Single().AttackObservedMilliseconds is not null && world.Npcs.Single().AttackStartedMilliseconds==pose && world.NpcCombatIssue is null,"other valid encoded animation does not discard damage or restart pose");}
        Check(world.Player!.Hp==50,"non-animating outcomes apply each confirmed damage once");
        world.Apply(Strike(7,0,kind:2));Check(world.Npcs.Single().HealthPercent==50 && world.Npcs.Single().Hits.Single().Damage==10,"zero NPC victim identity resolves separately from players");
        var before=world.Player;var bad=Strike(0,42);bad[5]=255;
        world.Apply([..Strike(0,42),..bad[2..]]);Check(ReferenceEquals(before,world.Player) && world.NpcCombatIssue is not null,"malformed later row preserves atomic batch containment");
        foreach(var invalid in new[]{Strike(0,0),Strike(0,42)[..^1]})
        {try{NpcAttack.Parse(invalid);throw new Exception("Invalid NPC attack accepted");}catch(InvalidDataException){checks++;}}
        var malformed=Strike(0,42);malformed[9]=255;try{NpcAttack.Parse(malformed);throw new Exception("Invalid animation digit accepted");}catch(InvalidDataException){checks++;}
        for(var health=0;health<=252;health++)
        {
            var player=new RechargedWorldState(42);player.Apply([13,224,.."Preview"u8.ToArray(),255,..actor,255]);
            var playerStrike=Strike(0,42,health:health);
            Check(NpcAttack.Parse(playerStrike).Single().HealthPercent==health,"all valid encoded health chars survive decoding without dropping damage");
            player.Apply(playerStrike);
            Check(player.NpcCombatIssue is null && player.Player is {Hp:90} hit && hit.HealthPercent==health && hit.Hits.Single().Damage==10,"player bar preserves the current byte and exact damage independently");
            var creature=new RechargedWorldState(42);creature.Apply([13,220,..N(0,2),..N(1,2),..N(5,1),..N(5,1),..N(0,1),255]);
            creature.Apply(Strike(7,0,kind:2,health:health));var victim=creature.Npcs.Single();
            Check(creature.NpcCombatIssue is null && victim.HealthPercent==Math.Min(100,health) && (victim.DiedMilliseconds is not null)==(health==0) && victim.Hits.Single().Damage==10,"NPC bar clamps independently of exact damage and zero-health death");
        }
        var invalidHealth=Strike(0,42);invalidHealth[8]=255;
        try{NpcAttack.Parse(invalidHealth);throw new Exception("Malformed health digit accepted");}catch(InvalidDataException){checks++;}
        var atomic=new RechargedWorldState(42);atomic.Apply([13,224,.."Preview"u8.ToArray(),255,..actor,255]);
        atomic.Apply([..Strike(0,42,health:252),..invalidHealth[2..]]);
        Check(atomic.Player!.Hp==100 && atomic.NpcCombatIssue is not null,"invalid later health digit still prevents partial damage mutation");
        byte[] Bar(int health)
        {
            var raster=new Raster(120,70,new byte[120*70*4]);
            CombatOverlay.Draw(raster,atomic.Player! with {HealthPercent=health,Hits=[new CombatHit(10,0,false)]},60,45,100);
            return raster.Rgba;
        }
        Check(Bar(100).SequenceEqual(Bar(252)),"fallback player bars remain bounded like original-art bars for a high valid indicator");
        foreach(var direction in new[]{4,10,40,252})
        foreach(var animate in new[]{0,1})
        {
            var state=new RechargedWorldState(42);state.Apply([13,224,.."Preview"u8.ToArray(),255,..actor,255]);
            state.Apply([13,220,..N(7,2),..N(1,2),5,5,..N(2,1),255]);
            var strike=Strike(7,42,animate:animate);strike[4]=N(direction,1)[0];
            state.Apply(strike);Check(state.Player is {Hp:90} && state.NpcCombatIssue is null,"opaque facing cannot hide an independent own-player hit");
            Check(state.Npcs.Single() is {Direction:2,AttackStartedMilliseconds:null},"unknown visual direction never invents a mapped pose or corrupts facing");
        }
        foreach(var kind in new[]{0,3,7,252})
        foreach(var first in new[]{true,false})
        {
            var state=new RechargedWorldState(42);state.Apply([13,224,.."Preview"u8.ToArray(),255,..actor,255]);
            state.Apply([13,220,..N(7,2),..N(1,2),5,5,..N(2,1),255]);
            var opaque=Strike(7,42,kind:kind,health:0);var known=Strike(8,42);
            var mixed=first?opaque.Concat(known[2..]).ToArray():known.Concat(opaque[2..]).ToArray();
            Check(NpcAttack.Parse(mixed).Count==2,"opaque target kind retains the validated fixed-width batch");
            state.Apply(mixed);
            Check(state.Player is {Hp:90,HealthPercent:50} && state.Player.Hits.Count==1 && state.NpcCombatIssue is null,"opaque target effect cannot invent death or suppress a known player's independent damage");
            Check(state.Npcs.Single() is {Direction:3,AttackStartedMilliseconds:not null,HealthPercent:null} && state.Npcs.Single().AttackTargetKind==kind,"original source animation is independent of an opaque target's effects");
        }
        foreach(var completionFirst in new[]{false,true})
        {
            var state=new RechargedWorldState(42);state.Apply([13,224,.."Preview"u8.ToArray(),255,..actor,255]);
            state.Apply([3,216,1]);if(completionFirst)state.Apply([22,216,1]);
            state.Apply(Strike(7,42));
            Check(state.TransitionPending && state.Player is null && state.Actors.Count==0 && state.DisplayPlayer is {Hp:90,HealthPercent:50},"known own damage updates retained loading vitals without inventing a destination actor");
            state.Apply(Strike(7,43,health:0));Check(state.DisplayPlayer!.Hp==90,"unknown remote target cannot change loading own HP");
            var refreshed=actor.ToArray();N(75,3).CopyTo(refreshed,18);
            state.Apply([13,224,.."Preview"u8.ToArray(),255,..refreshed,255]);
            if(!completionFirst)state.Apply([22,216,1]);
            Check(!state.TransitionPending && state.Player is {Hp:75} && state.Player.Hits.Count==0,"destination appearance supersedes loading vitals without replaying damage");
        }
        var desktop=new RechargedWorldState(42){DesktopActorTiming=true};
        desktop.Apply([13,224,.."Preview"u8.ToArray(),255,..actor,255]);
        desktop.Apply([13,220,..N(7,2),..N(1,2),6,6,1,255]);desktop.Apply(Strike(7,42));
        var desktopVictim=desktop.Player!;
        Check(desktopVictim.Hp==90 && desktopVictim.HealthBarUntilMilliseconds==
            RechargedWorldState.ActorTickDeadline(desktopVictim.Hits.Single().StartedMilliseconds,800),
            "NPC attacks update HP immediately and use the eight-tick Mac meter");
        return checks;
    }
}
