using Endless.Apple.Protocol;
internal static class SkillChantTests
{
    private static byte[] N(int n,int w)=>EoWire.Number(n,w);
    private static byte[] Say(int player=42,int skill=7)=>[1,59,..N(player,2),..N(skill,2)];
    private static byte[] Actor(int id,int hp=100)
    {
        var data=Enumerable.Repeat((byte)1,52).ToArray();N(id,2).CopyTo(data,0);N(hp,3).CopyTo(data,18);N(100,3).CopyTo(data,21);
        return [13,224,.."Preview"u8.ToArray(),255,..data,255];
    }
    public static int Run()
    {
        var count=0;void Check(bool ok,string why){if(!ok)throw new Exception(why);count++;}
        var world=new RechargedWorldState(42){SkillChant=id=>id==7?"Heal!":id==8?"":null};
        world.Apply(Actor(42));world.Apply(Actor(43));
        world.Apply(Say());var own=world.Player!.Speech;
        Check(own?.Message=="Heal!" && world.Player.Hp==100 && world.ChatEntries.Count==0,"own preparation shows catalog chant without chat or damage");
        Check(world.Skills is null && world.Inventory is null && world.Points is null && world.Player.AttackStartedMilliseconds is null && world.Actors.All(a=>a.CastStartedMilliseconds is null),"preparation invents no ownership, costs, target or attack");
        world.Apply(Say(43));Check(world.Actors.Single(a=>a.Id==43).Speech?.Message=="Heal!" && ReferenceEquals(own,world.Player.Speech),"other player chant resolves its own actor");
        foreach(var packet in new[]{Say(skill:8),Say(skill:9),Say(99)}){world.Apply(packet);Check(ReferenceEquals(own,world.Player.Speech) && world.Actors.Count==2,"missing/empty skill and unknown speaker preserve state");}
        world.Apply(Actor(99));Check(world.Actors.Single(a=>a.Id==99).Speech is null,"late actor never replays an unknown chant");
        world.SkillChant=null;world.Apply(Say());Check(ReferenceEquals(own,world.Player.Speech),"missing catalog cannot fabricate a chant");
        world.SkillChant=_=>new string('x',2049);world.Apply(Say());Check(ReferenceEquals(own,world.Player.Speech),"oversized catalog text skipped");
        foreach(var packet in new[]{Say(0),Say(skill:0),Say()[..^1],new byte[]{1,59},[..Say(),1],new byte[]{1,59,0,1,8,254}})
        {world.Apply(packet);Check(world.SkillChantIssue is not null && ReferenceEquals(own,world.Player.Speech),"unsupported chant cannot alter speech");}
        world.SkillChant=_=>"Heal!";world.Apply(Say(43));Check(world.SkillChantIssue is null,"fresh valid preparation clears diagnostic");
        world.Apply(Actor(43,0));world.Apply(Say(43));Check(world.Actors.Single(a=>a.Id==43).Speech is null,"dead actor cannot chant");
        world.SkillChantPreparation=_=>20;world.Apply(Say());var timed=world.Player!.Speech!;
        Check(timed.DurationMilliseconds==8100 && timed.Active(timed.StartedMilliseconds+8099) && !timed.Active(timed.StartedMilliseconds+8100),"chant lifetime follows preparation times four and the inclusive100ms desktop countdown");
        world.SkillChantPreparation=_=>0;world.Apply(Say());Check(world.Player!.Speech!.DurationMilliseconds==100,"instant chant does not inherit a length-based chat timer");
        Check(WorldSpeech.ChantDuration(int.MinValue)==100 && WorldSpeech.ChantDuration(int.MaxValue)==13106900,"signed preparation and duration arithmetic remain bounded");
        world.Apply([3,216,..N(0,1)]);world.Apply(Say());Check(world.Actors.Count==0 && world.SkillChantIssue is null,"transition ignores old-world preparations");
        for(var i=0;i<6;i++)
        {try{WorldSkillChant.Parse(Say().AsSpan(0,i));throw new Exception("Truncated chant accepted");}catch(InvalidDataException){count++;}}
        return count;
    }
}
