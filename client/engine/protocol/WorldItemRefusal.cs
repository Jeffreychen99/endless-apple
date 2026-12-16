namespace Endless.Apple.Protocol;

public sealed record WorldItemRefusal(int Reason,int? ItemId=null,int? Amount=null)
{
    public string Message=>Reason switch
    {
        0=>"You have reached the daily item transfer limit.",
        1=>"The recipient is not online.",
        2=>"You cannot send a love message to yourself.",
        3=>"The server is not accepting love messages right now.",
        4=>"You have reached the knowledge limit for your class.",
        5=>"There is already another speaker on this map.",
        7=>"Your inventory is overweight. Transfer some items to your locker.",
        8=>"Your inventory is overloaded.",
        _=>throw new InvalidOperationException("Unknown item refusal.")
    };
    public static WorldItemRefusal Parse(ReadOnlySpan<byte> packet)
    {
        // Current5205c4..5211b8.7 adds an item short;8 also adds a triple.
        if(packet.Length<3 || packet[0]!=31 || packet[1]!=100)throw new InvalidDataException("Invalid item refusal.");
        var reason=EoWire.Number(packet.Slice(2,1));
        var length=reason switch {0 or 1 or 2 or 3 or 4 or 5=>3,7=>5,8=>8,_=>0};
        if(packet.Length!=length)throw new InvalidDataException("Unsupported item refusal.");
        var item=length>3?EoWire.Number(packet.Slice(3,2)):(int?)null;
        var amount=length>5?EoWire.Number(packet.Slice(5,3)):(int?)null;
        if(item==0)throw new InvalidDataException("Empty refusal item identity.");
        return new(reason,item,amount);
    }
}
