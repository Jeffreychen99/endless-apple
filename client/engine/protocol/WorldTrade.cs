using System.Text;

namespace Endless.Apple.Protocol;

public sealed record TradeParticipant(int Id,string Name);
public sealed record TradeOffer(int PlayerId,IReadOnlyList<InventoryEntry> Items);
public abstract record TradeEvent;
public sealed record TradeInvitation(int Kind,int PlayerId,string Name):TradeEvent;
public sealed record TradeOpened(TradeParticipant First,TradeParticipant Second,int ContextValue):TradeEvent;
public sealed record TradeOffersChanged(TradeOffer First,TradeOffer Second,bool Revised):TradeEvent;
public sealed record TradeAgreement(int PlayerId,int Stage):TradeEvent;
public sealed record TradeOwnAgreement(int Stage):TradeEvent;
public sealed record TradeNotice(int Action,int? Code):TradeEvent;
public sealed record TradeCompleted(TradeOffer First,TradeOffer Second):TradeEvent;
public sealed record TradeClosed(int PlayerId):TradeEvent;

/// <summary>Current family 236; distinct from the classic desktop trade packet schema.</summary>
public static class WorldTrade
{
    public static TradeEvent Parse(ReadOnlySpan<byte> packet)
    {
        if(packet.Length<2 || packet[1]!=236)throw new InvalidDataException("Invalid trade packet.");
        var body=packet[2..];
        switch(packet[0])
        {
            case 1: // 0x536c95: kind char, player short, remainder name.
                if(body.Length<4)throw new InvalidDataException("Truncated trade invitation.");
                return new TradeInvitation(EoWire.Number(body[..1]),PlayerId(body.Slice(1,2)),Name(body[3..]));
            case 36: // 0x539a15: two id/name segments, then an additional short context value.
                var first=Segment(ref body);var second=Segment(ref body);
                if(body.Length==3 && body[^1]==255)body=body[..^1];
                if(first.Length<3 || second.Length<3 || body.Length!=2)throw new InvalidDataException("Invalid trade participants.");
                var left=new TradeParticipant(PlayerId(first[..2]),Name(first[2..]));
                var right=new TradeParticipant(PlayerId(second[..2]),Name(second[2..]));
                Distinct(left.Id,right.Id);
                return new TradeOpened(left,right,EoWire.Number(body));
            case 2:
            case 70:
            case 35: // 0x53700f completion; 0x537dcc / 0x538040 offer snapshots.
                var one=Offer(Segment(ref body));
                if(body.Length>0 && body[^1]==255)body=body[..^1];
                var two=Offer(body);Distinct(one.PlayerId,two.PlayerId);
                return packet[0]==35?new TradeCompleted(one,two):new TradeOffersChanged(one,two,packet[0]==70);
            case 22: // 0x538fd4: participant short and stage char (0,1,2).
                if(body.Length!=3)throw new InvalidDataException("Invalid trade agreement.");
                var stage=EoWire.Number(body[2..]);
                if(stage>2)throw new InvalidDataException("Unsupported trade agreement stage.");
                return new TradeAgreement(PlayerId(body[..2]),stage);
            case 46: // 0x5396d0..0x5398c2 acknowledges our stage, independently of the partner.
                if(body.Length!=1 || EoWire.Number(body)>2)throw new InvalidDataException("Invalid own trade agreement.");
                return new TradeOwnAgreement(EoWire.Number(body));
            case 32: // Request status; retain unknown status codes without implying acceptance.
                if(body.Length!=1)throw new InvalidDataException("Invalid trade request status.");
                return new TradeNotice(32,EoWire.Number(body));
            case 31: // 0x5398ce displays a rejection; no state-changing payload.
                if(body.Length!=0)throw new InvalidDataException("Unsupported trade rejection.");
                return new TradeNotice(31,null);
            case 37: // 0x53a242: participant who closed the trade.
                if(body.Length!=2)throw new InvalidDataException("Invalid trade close.");
                return new TradeClosed(PlayerId(body));
            default:throw new InvalidDataException("Unsupported trade event.");
        }
    }
    private static TradeOffer Offer(ReadOnlySpan<byte> bytes)
    {
        if(bytes.Length<2 || (bytes.Length-2)%14!=0 || bytes.Length>2+14*100)
            throw new InvalidDataException("Invalid trade offer length.");
        var id=PlayerId(bytes[..2]);var items=new List<InventoryEntry>();
        for(var offset=2;offset<bytes.Length;offset+=14)
        {
            var descriptor=ItemDescriptor.Parse(bytes.Slice(offset,10));
            var amount=EoWire.Number(bytes.Slice(offset+10,4));
            if(descriptor.ItemId==0 || amount==0 || items.Any(i=>i.Descriptor==descriptor))
                throw new InvalidDataException("Invalid trade item.");
            items.Add(new(descriptor.ItemId,amount){Descriptor=descriptor});
        }
        return new(id,items.AsReadOnly());
    }
    private static ReadOnlySpan<byte> Segment(ref ReadOnlySpan<byte> body)
    {
        var end=body.IndexOf((byte)255);
        if(end<0)throw new InvalidDataException("Missing trade separator.");
        var result=body[..end];body=body[(end+1)..];return result;
    }
    private static string Name(ReadOnlySpan<byte> bytes)
    {
        if(bytes.Length is <1 or >64)throw new InvalidDataException("Invalid trade name length.");
        foreach(var b in bytes)if(b<32 || b==127 || b==255)throw new InvalidDataException("Invalid trade name.");
        return Encoding.Latin1.GetString(bytes);
    }
    private static int PlayerId(ReadOnlySpan<byte> bytes)
    {var id=EoWire.Number(bytes);return id>0?id:throw new InvalidDataException("Invalid trade participant.");}
    private static void Distinct(int first,int second)
    {if(first==second)throw new InvalidDataException("Duplicate trade participant.");}
}
