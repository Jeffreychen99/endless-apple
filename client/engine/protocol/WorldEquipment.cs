namespace Endless.Apple.Protocol;

// Current official order (0x662f66–0x664061), unlike the classic EquipLocation enum.
public enum EquipmentSlot
{
    Weapon, Shield, Armor, Hat, Boots, Gloves, Accessory, Belt, Necklace,
    Ring1, Ring2, Armlet1, Armlet2, Bracer1, Bracer2,
    CosmeticArmor, CosmeticHat, CosmeticWings, CosmeticShoulderPet, CosmeticPet, CosmeticMount, CosmeticBoots=22
}

/// <summary>Server-confirmed paperdoll slots, separate from visible actor appearance.</summary>
public sealed record WorldEquipment(int Mode, IReadOnlyList<int> Slots, IReadOnlyList<int> CosmeticSlots)
{
    public IReadOnlyList<ItemDescriptor>? SlotDescriptors {get;init;}
    public IReadOnlyList<ItemDescriptor>? CosmeticDescriptors {get;init;}
    public ItemDescriptor? Descriptor(EquipmentSlot slot)
    {
        var index=(int)slot;
        return index<15?SlotDescriptors?.ElementAtOrDefault(index):CosmeticDescriptors?.ElementAtOrDefault(index-15);
    }
    public int ItemId(EquipmentSlot slot)=>Descriptor(slot)?.ItemId ?? ((int)slot<15?Slots.ElementAtOrDefault((int)slot):CosmeticSlots.ElementAtOrDefault((int)slot-15));
    internal WorldEquipment WithConfirmedSlot(EquipmentSlot slot,ItemDescriptor item)
    {
        var index=(int)slot;
        var cosmetic=index>=15;
        if(cosmetic)index-=15;
        var ids=(cosmetic?CosmeticSlots:Slots).ToArray();
        var descriptors=(cosmetic?CosmeticDescriptors:SlotDescriptors)!.ToArray();
        ids[index]=item.ItemId;descriptors[index]=item;
        return cosmetic
            ?this with {CosmeticSlots=Array.AsReadOnly(ids),CosmeticDescriptors=Array.AsReadOnly(descriptors)}
            :this with {Slots=Array.AsReadOnly(ids),SlotDescriptors=Array.AsReadOnly(descriptors)};
    }
    public static WorldEquipment Parse(ReadOnlySpan<byte> packet)
    {
        // Official 0x51a841: mode char, fifteen ten-byte descriptors,
        // then eight cosmetic descriptors (0x66e654 / 0x66e734).
        if (packet.Length != 233 || packet[0] != 241 || packet[1] != 227)
            throw new InvalidDataException("Unsupported equipment snapshot.");
        var mode = EoWire.Number(packet.Slice(2, 1));
        var ids = new int[23];
        var descriptors=new ItemDescriptor[23];
        for (var i = 0; i < ids.Length; i++)
        {
            descriptors[i]=ItemDescriptor.Parse(packet.Slice(3+i*10,10));
            ids[i]=descriptors[i].ItemId;
        }
        return new(mode, Array.AsReadOnly(ids[..15]), Array.AsReadOnly(ids[15..]))
        {SlotDescriptors=Array.AsReadOnly(descriptors[..15]),CosmeticDescriptors=Array.AsReadOnly(descriptors[15..])};
    }
}
