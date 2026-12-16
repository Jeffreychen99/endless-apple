using Endless.Apple.Protocol;
internal static class NpcAttackMotionTests
{
    private static byte[] N(int value,int width)=>EoWire.Number(value,width);
    private static byte[] Pose(int id=0,int direction=3)=>[WorldNpcAttackMotion.DomainAction,220,..N(id,2),..N(direction,1)];
    private static byte[] Appearance(int id=0)=>[13,220,..N(id,2),..N(2,2),..N(3,1),..N(4,1),..N(40,1),255];
    public static int Run()
    {
        var checks=0;void Check(bool ok,string why){if(!ok)throw new Exception("NPC attack motion: "+why);checks++;}
        var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,RechargedWireVersion.Current0458);
        var decoded=session.Decode(RechargedSession.Transform([41,45,..N(0,2),..N(3,1)],6,true));
        Check(decoded.SequenceEqual(Pose()) && WorldNpcAttackMotion.Parse(decoded) is {NpcId:0,Direction:3},"incoming-only current identifiers preserve exact NPC key/direction");
        var other=session.Decode(RechargedSession.Transform([41,26,..N(0,2),..N(3,1)],6,true));Check(other[0]==255 && other[1]==255,"family-specific adaptation cannot reinterpret unrelated unknown actions");
        try{RechargedIdentifiers.Outgoing(WorldNpcAttackMotion.DomainAction,220);throw new Exception("incoming-only ID enabled a write");}catch(InvalidDataException){checks++;}
        var world=new RechargedWorldState(42);world.Apply(Appearance());
        var actor=Enumerable.Repeat((byte)1,52).ToArray();N(42,2).CopyTo(actor,0);N(100,3).CopyTo(actor,18);N(100,3).CopyTo(actor,21);world.Apply([13,224,.."Preview"u8.ToArray(),255,..actor,255]);var player=world.Player;
        foreach(var direction in Enumerable.Range(0,4))
        {
            Check(world.Apply(Pose(direction:direction)) && world.Npcs.Single() is {StatusMode:2,AttackStartedMilliseconds:not null,X:3,Y:4} npc && npc.Direction==direction,"attack motion wakes/turns only its existing NPC");
            Check(ReferenceEquals(player,world.Player) && world.Npcs.Single().HealthPercent is null && world.Npcs.Single().Hits.Count==0 && world.Inventory is null && world.Experience is null,"pose-only packet cannot fabricate damage, health, hits or rewards");
        }
        var before=world.Npcs.Single();
        foreach(var packet in new byte[][]{Pose()[..2],Pose()[..3],Pose()[..4],[..Pose(),1],Pose(direction:4),[252,220,255,1,1],[252,220,1,254,255]})
            Check(world.Apply(packet) && ReferenceEquals(before,world.Npcs.Single()) && world.NpcStatusIssue is not null,"malformed complete motion leaves prior actor untouched");
        world.Apply(Pose(99));Check(world.Npcs.Count==1 && world.NpcStatusIssue is null,"unknown source never materializes or queues a future pose");
        world.Apply(Appearance(99));Check(world.Npcs.Single(n=>n.Id==99).AttackStartedMilliseconds is null,"later appearance cannot replay earlier unknown motion");
        world.Apply([35,220,..N(0,2),..N(0,1),..N(2,1),..N(99,2),..N(0,1),..N(0,1),..N(0,4),..N(0,1)]);
        var dead=world.Npcs.Single(n=>n.Id==99);world.Apply(Pose(99));Check(dead.DiedMilliseconds is not null && ReferenceEquals(dead,world.Npcs.Single(n=>n.Id==99)),"motion cannot resurrect a dying NPC");
        world.Apply([35,220,1]);var damageIssue=world.NpcCombatIssue;world.Apply(Pose());
        Check(damageIssue is not null && world.NpcCombatIssue==damageIssue,"animation-only update cannot clear an unresolved damage-parser failure");
        world.Apply([3,216,1]);world.Apply(Pose());Check(world.Npcs.Count==0 && ReferenceEquals(player,world.Player)==false,"transition discards old NPC and cannot replay the motion");
        var desktop=new RechargedWorldState(42){DesktopActorTiming=true,NpcAttackSoundId=_=>2};
        desktop.Apply(Appearance());desktop.Apply([13,224,.."Preview"u8.ToArray(),255,..actor,255]);desktop.Apply(Pose());
        var attack=desktop.Npcs.Single();
        var tick=RechargedWorldState.ActorTickDeadline(attack.AttackStartedMilliseconds!.Value,0);
        Check(attack.AttackPhase(tick+99)==-1 && attack.AttackPhase(tick+100)==0,
            "desktop attack waits for the actor tick and starts on its first frame");
        Check(attack.AttackPhase(tick+200)==1 && attack.AttackPhase(tick+499)==1 && attack.AttackPhase(tick+500)==-1,
            "desktop attack holds the contact frame for three ticks");
        Check(!desktop.TickNpcAttackSounds(tick+199) && desktop.TakeNpcAttackSoundCues().Length==0,"desktop cue waits for contact");
        Check(desktop.TickNpcAttackSounds(tick+200) && desktop.TakeNpcAttackSoundCues() is [{Id:2,Bank:WorldSoundBank.Attack}],
            "desktop contact plays its original sound once");
        Check(!desktop.TickNpcAttackSounds(tick+201),"desktop contact does not replay the cue");
        return checks;
    }
}
