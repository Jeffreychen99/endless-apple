using System.Text;
using System.Text.Json.Serialization;

namespace Endless.Apple.Protocol;

// Official 0.4.58 service listing: 0x547ee7..0x548705.
// Unknown option fields remain explicitly unnamed until their semantics are verified.
public sealed record WorldTransportPayment(int ItemId,string Name);
public sealed record WorldTransportOption(string Name,int[] Fields)
{
    public int BannerId => Fields[0];
    public int Cost => Fields[7];
}
public sealed record WorldTransport(int ServiceId,int Mode,string Title,IReadOnlyList<WorldTransportOption> Options)
{
    [JsonIgnore] public int SessionId {get;init;}
    public WorldTransportPayment? Payment {get;init;}
    public bool CanSelect(int index,WorldInventory? inventory)
    {
        if(Mode==5 || index<0 || index>=Options.Count)return false;
        var cost=Options[index].Cost;
        if(cost==0)return true;
        if(cost<0 || Payment is not {ItemId:>0} payment || inventory is null)return false;
        long amount=0;
        foreach(var entry in inventory.Entries)if(entry.ItemId==payment.ItemId)amount+=entry.Amount;
        return amount>=cost;
    }
    public static WorldTransport Parse(ReadOnlySpan<byte> packet)
    {
        if(packet.Length<10 || packet[0]!=36 || packet[1]!=214)throw new InvalidDataException("Invalid transport listing.");
        var data=packet[2..];var split=data.IndexOf((byte)255);
        if(split<6 || split>262)throw new InvalidDataException("Invalid transport header.");
        var npc=EoWire.Number(data[..2]);var session=EoWire.Number(data.Slice(2,3));var mode=EoWire.Number(data.Slice(5,1));
        var title=Text(data[6..split]);data=data[(split+1)..];
        if(data.IsEmpty)throw new InvalidDataException("Missing transport options.");
        var count=EoWire.Number(data[..1]);data=data[1..];
        if(count>32)throw new InvalidDataException("Too many transport options.");
        var options=new List<WorldTransportOption>();
        for(var i=0;i<count;i++)
        {
            if(data.IsEmpty)throw new InvalidDataException("Truncated transport name.");
            var length=EoWire.Number(data[..1]);data=data[1..];
            if(length>128 || data.Length<length+12)throw new InvalidDataException("Truncated transport option.");
            var name=Text(data[..length]);data=data[length..];var fields=new List<int>();
            foreach(var width in new[]{2,2,1,1,2,1,1,2}){fields.Add(EoWire.Number(data[..width]));data=data[width..];}
            options.Add(new(name,fields.ToArray()));
        }
        if(!data.IsEmpty && !(data.Length==1 && data[0]==255))throw new InvalidDataException("Unexpected transport suffix.");
        if(npc<=0 || session<=0)throw new InvalidDataException("Invalid transport identity.");
        return new(npc,mode,title,options){SessionId=session};
    }
    private static string Text(ReadOnlySpan<byte> bytes)
    {
        foreach(var b in bytes)if(b<32 || b==255)throw new InvalidDataException("Invalid transport text.");
        return Encoding.Latin1.GetString(bytes);
    }
}
