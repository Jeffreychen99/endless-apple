using Endless.Apple.Protocol;

internal static class ProgressionTests
{
    public static int Run()
    {
        var count=0;
        void Check(bool ok,string why){if(!ok)throw new Exception(why);count++;}
        void Reject(Action parse,string why)
        {
            try{parse();}catch(InvalidDataException){count++;return;}
            throw new Exception(why);
        }
        var world=new RechargedWorldState(42);
        var actor=Enumerable.Repeat((byte)1,52).ToArray();EoWire.Number(42,2).CopyTo(actor,0);
        byte[] Appearance()=>[13,224,.."Preview"u8.ToArray(),255,..actor,255];
        world.Apply(Appearance());
        // Distinct values at each boundary make swapped widths/order observable.
        byte[] snapshot=[38,232,..EoWire.Number(18,2),2,3,4,5,6,
            ..EoWire.Number(17,2),..EoWire.Number(19,2),
            ..EoWire.Number(1200,3),..EoWire.Number(1300,3),..EoWire.Number(1400,2),
            ..EoWire.Number(701,3),..EoWire.Number(702,3),..EoWire.Number(703,2),
            ..EoWire.Number(31,2),..EoWire.Number(32,2),
            ..new[]{11,22,33,44,55,66}.SelectMany(v=>EoWire.Number(v,2)),
            ..new[]{101,202,303,404,505}.SelectMany(v=>EoWire.Number(v,3)),1,2,3];
        var expectedExp=1L+2L*253+3L*253*253+4L*253*253*253+5L*253*253*253*253;
        var update=WorldProgressionUpdate.Parse(snapshot);
        Check(update.Level==18 && update.Experience==expectedExp && expectedExp>int.MaxValue,"wide absolute EXP and independent level");
        Check(update.Points==new WorldPointBalances(17,19) && update.Attributes==new WorldAttributes(11,22,33,44,55,66,101,202,303,404,505),"progression point/attribute boundaries");
        world.Apply(snapshot);
        Check(world.ConfirmedLevel==18 && world.Experience is {Award:0} && world.Experience.Total==expectedExp,"snapshot replaces EXP without a duplicate award");
        Check(world.Player is {Hp:701,MaxHp:1200,Tp:702,MaxTp:1300,Stamina:703,MaxStamina:1400},"all progression vitals applied together");
        var confirmed=world.Player;
        for(var i=0;i<snapshot.Length;i++)Reject(()=>WorldProgressionUpdate.Parse(snapshot.AsSpan(0,i)),"truncated progression accepted");
        Reject(()=>WorldProgressionUpdate.Parse([..snapshot,1]),"unknown progression suffix accepted");
        for(var i=2;i<snapshot.Length;i++)
        {
            var malformed=snapshot.ToArray();malformed[i]=255;world.Apply(malformed);
            Check(world.Player==confirmed && world.Attributes==update.Attributes && world.Points==update.Points && world.Experience?.Total==expectedExp && world.ProgressionIssue!=null,"malformed field changed a partial snapshot");
        }
        var wrongFamily=snapshot.ToArray();wrongFamily[1]=227;
        Reject(()=>WorldProgressionUpdate.Parse(wrongFamily),"wrong family accepted");
        world.Apply(snapshot);world.Apply(snapshot);
        Check(world.Player==confirmed && world.ProgressionIssue==null && world.Experience?.Total==expectedExp,"duplicate absolute snapshot is idempotent and clears issue");
        byte[] Points(int hp,int tp,int sp)=>[100,232,..EoWire.Number(0,2),..EoWire.Number(2,2),
            ..EoWire.Number(hp,3),..EoWire.Number(tp,3),..EoWire.Number(sp,2)];
        world.Apply(Points(0,0,0));
        Check(world.Points==new WorldPointBalances(0,2) && world.Player==confirmed,"zero points are real; zero optional limits preserve maxima");
        world.Apply(Points(1500,1600,1700));
        Check(world.Player is {Hp:701,MaxHp:1500,Tp:702,MaxTp:1600,Stamina:703,MaxStamina:1700} && world.Attributes==update.Attributes,"point update changes maxima without healing or replacing attributes");
        var points=Points(1800,1900,2000);confirmed=world.Player;
        for(var i=0;i<points.Length;i++)Reject(()=>WorldPointUpdate.Parse(points.AsSpan(0,i)),"truncated point update accepted");
        for(var i=2;i<points.Length;i++)
        {
            var malformed=points.ToArray();malformed[i]=255;world.Apply(malformed);
            Check(world.Player==confirmed && world.Points==new WorldPointBalances(0,2),"malformed point update changed state");
        }
        foreach(var action in new byte[]{241,242,243})
        {
            var width=action==243?2:3;
            byte[] current=[action,232,..EoWire.Number(42,width)];
            world.Apply(current);world.Apply(current);
            Check((action==241?world.Player!.Hp:action==242?world.Player!.Tp:world.Player!.Stamina)==42,"single vital is absolute, not added");
            confirmed=world.Player;
            for(var length=2;length<current.Length;length++)
            {
                world.Apply(current.AsSpan(0,length));
                Check(world.Player==confirmed && world.ProgressionIssue!=null,"truncated single vital preserves state");
            }
            world.Apply([..current,1]);Check(world.Player==confirmed,"unknown vital suffix preserves state");
            world.Apply([action,232,..EoWire.Number(0,width)]);
            Check((action==241?world.Player!.Hp:action==242?world.Player!.Tp:world.Player!.Stamina)==0,"zero absolute vital is retained");
        }
        world.Apply(Appearance());
        Check(world.Player is {Stamina:0,MaxStamina:1700},"stamina survives actor refresh");
        // Verify current wire identifiers dispatch to these domain handlers.
        foreach(var pair in new[]{(33,38),(53,100),(61,241),(62,242),(63,243)})
        {
            byte[] wire=[(byte)pair.Item1,55];RechargedIdentifiers.NormalizeIncoming(wire);
            Check(wire.SequenceEqual(new byte[]{(byte)pair.Item2,232}),"current progression opcode mapping");
        }
        var header=Enumerable.Repeat((byte)1,19).ToArray();
        EoWire.Number(1,1).CopyTo(header,0);EoWire.Number(42,4).CopyTo(header,5);EoWire.Number(15,2).CopyTo(header,9);
        var numeric=Enumerable.Repeat((byte)1,94).ToArray();
        EoWire.Number(37,2).CopyTo(numeric,33);EoWire.Number(41,2).CopyTo(numeric,35);
        var welcome=RechargedWelcome.Parse([2,30,..header,255,.."Preview"u8.ToArray(),255,255,..numeric,255],42);
        Check(welcome.Points==new WorldPointBalances(37,41),"initial point balances use current welcome offsets");
        return count;
    }
}
