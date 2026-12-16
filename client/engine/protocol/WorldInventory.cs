namespace Endless.Apple.Protocol;

public sealed record InventoryEntry(int ItemId,int Amount)
{
    // Null only for synthetic previews; never infer an actionable identity from an item ID.
    public ItemDescriptor? Descriptor {get;init;}
}
public sealed record WorldInventory(int Weight,int Capacity,IReadOnlyList<InventoryEntry> Entries)
{
    public bool WeightConfirmed {get;init;}=true;
    public WorldInventory Add(ItemDescriptor descriptor,int amount,int weight,int capacity)
    {
        if(descriptor.ItemId<=0 || amount<=0 || weight<0 || capacity<0)throw new InvalidDataException("Invalid inventory addition.");
        var entries=Entries.ToList();
        var index=entries.FindIndex(e=>e.Descriptor==descriptor);
        if(index>=0)
        {
            var total=(long)entries[index].Amount+amount;
            if(total>int.MaxValue)throw new InvalidDataException("Inventory stack overflow.");
            entries[index]=entries[index] with {Amount=(int)total};
        }
        else
        {
            if(entries.Count>=1024)throw new InvalidDataException("Too many inventory entries.");
            entries.Add(new(descriptor.ItemId,amount){Descriptor=descriptor});
        }
        return new(weight,capacity,entries.AsReadOnly());
    }
    public WorldInventory SetAmount(WorldInventoryUpdate update)
    {
        if(update.Descriptor.ItemId<=0 || update.Amount<0 || update.Weight<0)
            throw new InvalidDataException("Invalid inventory quantity update.");
        var entries=Entries.ToList();
        var index=entries.FindIndex(e=>e.Descriptor==update.Descriptor);
        if(index<0)
        {
            // A zero for an already-removed stack is harmless; a positive count
            // for an unknown identity needs a fresh snapshot, not an invented item.
            if(update.Amount>0)throw new InvalidDataException("Inventory update has no matching stack.");
        }
        else if(update.Amount==0 && update.Descriptor.ItemId!=1)entries.RemoveAt(index);
        else entries[index]=entries[index] with {Amount=update.Amount};
        return new(update.Weight,Capacity,entries.AsReadOnly());
    }
    internal WorldInventory WithEons(int balance)=>WithCurrency(WorldBank.Eons,balance);
    internal WorldInventory WithCurrency(ItemDescriptor fallback,int balance)
    {
        var id=fallback.ItemId;
        var descriptor=Entries.FirstOrDefault(entry=>entry.ItemId==id)?.Descriptor??fallback;
        var entries=Entries.Where(entry=>entry.ItemId!=id).ToList();
        if(balance>0)entries.Add(new InventoryEntry(id,balance){Descriptor=descriptor});
        return this with {Entries=entries.AsReadOnly()};
    }
    public static WorldInventory Parse(ReadOnlySpan<byte> packet)
    {
        // Official 241/226 -> 0x5a085c: two weight shorts followed by
        // 14-byte records: ten-byte item descriptor and four-byte amount.
        if(packet.Length<6 || packet[0]!=241 || packet[1]!=226)
            throw new InvalidDataException("Truncated inventory snapshot.");
        var body=packet[2..];
        if((body.Length-4)%14!=0 || (body.Length-4)/14>1024)
            throw new InvalidDataException("Unsupported inventory snapshot length.");
        var weight=EoWire.Number(body[..2]);
        var capacity=EoWire.Number(body.Slice(2,2));
        var entries=new List<InventoryEntry>();
        var identities=new HashSet<ItemDescriptor>();
        for(var offset=4;offset<body.Length;offset+=14)
        {
            // Descriptor ID is the standard short decoder at 0x66bcdc.
            var descriptor=ItemDescriptor.Parse(body.Slice(offset,10));
            var id=descriptor.ItemId;
            var amount=EoWire.Number(body.Slice(offset+10,4));
            if(id<=0 || (amount==0 && id!=1))throw new InvalidDataException("Invalid inventory entry.");
            if(!identities.Add(descriptor))throw new InvalidDataException("Duplicate inventory identity.");
            entries.Add(new(id,amount){Descriptor=descriptor});
        }
        return new(weight,capacity,entries.AsReadOnly());
    }
}
