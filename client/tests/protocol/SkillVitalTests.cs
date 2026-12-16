using Endless.Apple.Protocol;
internal static class SkillVitalTests
{
    public static int Run()
    {
        var checks=0;void Check(bool ok,string why){if(!ok)throw new Exception(why);checks++;}
        byte[] Packet(int kind,int current,int max,int context=9)=>[2,59,..EoWire.Number(kind,1),..EoWire.Number(context,2),..EoWire.Number(current,3),..EoWire.Number(max,3)];
        var valid=Packet(0,75,125);Check(WorldSkillVitals.Parse(valid)==new WorldSkillVitals(0,9,75,125),"current/maximum TP and opaque context");
        var world=new RechargedWorldState(42);Check(!world.Apply(valid) && world.Player is null,"skill effect cannot fabricate own actor");
        void Actor(int id){var a=Enumerable.Repeat((byte)1,52).ToArray();EoWire.Number(id,2).CopyTo(a,0);EoWire.Number(100,3).CopyTo(a,18);EoWire.Number(100,3).CopyTo(a,21);world.Apply([13,224,.."Preview"u8.ToArray(),255,..a,255]);}
        Check(world.Apply(Packet(1,35,100)) && world.Player is null,"SP update is retained before its world actor exists");
        Actor(42);Check(world.Player is {Stamina:35,MaxStamina:100},"first appearance uses the latest confirmed SP, not an old welcome value");Actor(43);var before=world.Player!;var other=world.Actors.Single(a=>a.Id==43);
        Check(world.Apply(valid) && world.Player is {Hp:100,MaxHp:100,Tp:75,MaxTp:125} && world.Player.Stamina==before.Stamina,"TP variant preserves HP and stamina");
        Check(world.Apply(Packet(1,20,70)) && world.Player is {Hp:100,MaxHp:100,Tp:75,MaxTp:125,Stamina:20,MaxStamina:70},"SP variant preserves HP and TP");
        Check(ReferenceEquals(other,world.Actors.Single(a=>a.Id==43)) && world.Inventory is null && !world.InventoryUnsupported && world.Skills is null,"vital context is not an actor, bag or skill acknowledgement");
        var confirmed=world.Player;
        foreach(var bad in Enumerable.Range(0,valid.Length).Select(n=>valid[..n]).Concat(new byte[][]{[..valid,1],Packet(2,1,2),[2,59,255,..valid[3..]],[2,59,1,0,..valid[4..]],[2,59,1,..valid[3..5],0,..valid[6..]]}))
        {
            try{WorldSkillVitals.Parse(bad);throw new Exception("Invalid skill vital accepted");}catch(InvalidDataException){checks++;}
            if(bad.Length>=2 && bad[0]==2 && bad[1]==59){world.Apply(bad);Check(ReferenceEquals(confirmed,world.Player) && world.SkillVitalIssue is not null,"malformed update is atomic and contains no mutation");}
        }
        world.Apply(valid);Check(world.SkillVitalIssue is null && world.Player is {Hp:100,MaxHp:100,Tp:75,MaxTp:125},"valid update clears read issue without changing health");
        Actor(42);Check(world.Player is {Stamina:20,MaxStamina:70},"confirmed stamina pair survives an ordinary own appearance refresh");
        world.Apply(Packet(1,0,0,0));Check(world.Player is {Hp:100,MaxHp:100,Stamina:0,MaxStamina:0},"zero SP maximum is authoritative in this variant, not unchanged");
        Actor(42);Check(world.Player is {Stamina:0,MaxStamina:0},"confirmed zero SP values are retained through appearance refresh");
        world.Apply(Packet(0,150,125));Check(world.Player is {Hp:100,MaxHp:100,Tp:150,MaxTp:125,Stamina:0,MaxStamina:0},"server TP values are not locally clamped or assigned to HP");
        world.Apply(Packet(1,16000000,15000000));Check(world.Player is {Stamina:16000000,MaxStamina:15000000,Tp:150,MaxTp:125},"this SP variant retains its full three-byte values independently of other pairs");
        world.Apply([3,216,..EoWire.Number(0,1)]);var travelling=world.Player;Check(!world.Apply(valid) && ReferenceEquals(travelling,world.Player),"transition does not apply source actor's effect to a destination actor");
        world.Apply(Packet(1,45,100));Actor(42);Check(world.Player is {Stamina:45,MaxStamina:100},"map transition cannot discard character-owned SP updates");
        return checks;
    }
}
