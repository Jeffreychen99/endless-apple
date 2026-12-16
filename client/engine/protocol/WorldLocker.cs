namespace Endless.Apple.Protocol;

public sealed record LockerEntry(ItemDescriptor Descriptor,int Amount);

/// <summary>Current-server personal locker contents from a remote view or physical vault.</summary>
public sealed record WorldLocker(int X,int Y,int BankEons,int Slots,int Weight,int Capacity,IReadOnlyList<LockerEntry> Entries)
{
    public static WorldLocker ParseOpen(ReadOnlySpan<byte> packet)
    {
        if(packet.Length<13 || packet[1]!=241 || packet[0] is not (36 or 38))
            throw new InvalidDataException("Invalid locker opening.");
        var entries=ParseEntries(packet[13..]);
        return new(EoWire.Number(packet.Slice(2,1)),EoWire.Number(packet.Slice(3,1)),
            EoWire.Number(packet.Slice(4,3)),EoWire.Number(packet.Slice(7,2)),
            EoWire.Number(packet.Slice(9,2)),EoWire.Number(packet.Slice(11,2)),entries);
    }
    public static LockerDepositResult ParseDeposit(ReadOnlySpan<byte> packet)
    {
        if(packet.Length<20 || packet[0]!=2 || packet[1]!=241)
            throw new InvalidDataException("Invalid locker deposit reply.");
        var item=ItemDescriptor.Parse(packet.Slice(2,10));
        return new(item,EoWire.Number(packet.Slice(12,4)),EoWire.Number(packet.Slice(16,2)),
            EoWire.Number(packet.Slice(18,2)),ParseEntries(packet[20..]));
    }
    public static LockerWithdrawResult ParseWithdraw(ReadOnlySpan<byte> packet)
    {
        if(packet.Length<19 || packet[0]!=42 || packet[1]!=241)
            throw new InvalidDataException("Invalid locker withdrawal reply.");
        var item=ItemDescriptor.Parse(packet.Slice(2,10));
        return new(item,EoWire.Number(packet.Slice(12,3)),EoWire.Number(packet.Slice(15,2)),
            EoWire.Number(packet.Slice(17,2)),ParseEntries(packet[19..]));
    }
    private static IReadOnlyList<LockerEntry> ParseEntries(ReadOnlySpan<byte> data)
    {
        if(data.Length%13!=0 || data.Length/13>1024)throw new InvalidDataException("Unsupported locker contents.");
        var items=new List<LockerEntry>();var identities=new HashSet<ItemDescriptor>();
        for(var offset=0;offset<data.Length;offset+=13)
        {
            var item=ItemDescriptor.Parse(data.Slice(offset,10));
            var amount=EoWire.Number(data.Slice(offset+10,3));
            if(item.ItemId<=0 || amount<=0 || !identities.Add(item))throw new InvalidDataException("Invalid locker entry.");
            items.Add(new(item,amount));
        }
        return items.AsReadOnly();
    }
}

public sealed record LockerDepositResult(ItemDescriptor Item,int Remaining,int Weight,int Capacity,IReadOnlyList<LockerEntry> Entries);
public sealed record LockerWithdrawResult(ItemDescriptor Item,int Received,int Weight,int Capacity,IReadOnlyList<LockerEntry> Entries);
