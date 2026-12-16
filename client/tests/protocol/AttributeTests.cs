using Endless.Apple.Protocol;

internal static class AttributeTests
{
    public static int Run()
    {
        var count=0;
        void Check(bool ok,string why){if(!ok)throw new Exception(why);count++;}
        var values=new WorldAttributes(11,22,33,44,55,66,101,202,303,404,505);
        byte[] Packet()=>[242,227,..new[]{11,22,33,44,55,66}.SelectMany(v=>EoWire.Number(v,2)),
            ..new[]{71,172,73,174,101,202,303,404,505}.SelectMany(v=>EoWire.Number(v,3)),1];
        var packet=Packet();var update=WorldAttributeUpdate.Parse(packet);
        Check(update.Attributes==values && update is {Hp:71,MaxHp:172,Tp:73,MaxTp:174},"current full attribute field widths and order");
        var welcome=Enumerable.Repeat((byte)1,94).ToArray();
        packet.AsSpan(2,12).CopyTo(welcome.AsSpan(55));packet.AsSpan(26,15).CopyTo(welcome.AsSpan(39));
        Check(WorldAttributes.FromWelcome(welcome)==values,"welcome attributes match refresh fields");
        var world=new RechargedWorldState(42);
        var actor=Enumerable.Repeat((byte)1,52).ToArray();EoWire.Number(42,2).CopyTo(actor,0);
        world.Apply([13,224,.."Preview"u8.ToArray(),255,..actor,255]);world.Apply(packet);
        Check(world.Attributes==values && world.Player is {Hp:71,MaxHp:172,Tp:73,MaxTp:174},"refresh updates own vitals and attributes atomically");
        for(var length=0;length<packet.Length;length++)
        {
            try{WorldAttributeUpdate.Parse(packet.AsSpan(0,length));throw new Exception("truncated attributes accepted");}
            catch(InvalidDataException){count++;}
        }
        foreach(var offset in new[]{2,13,14,25,26,40,41})
        {
            var invalid=Packet();invalid[offset]=255;world.Apply(invalid);
            Check(world.Attributes==values && world.Player is {Hp:71,MaxHp:172} && world.AttributeIssue is not null,"malformed attributes preserve the entire last confirmation");
        }
        world.Apply([242,227,..Enumerable.Repeat((byte)1,40)]);
        Check(world.Attributes is {Strength:0,Armor:0} && world.AttributeIssue is null,"confirmed zeros remain distinct from unavailable values");
        return count;
    }
}
