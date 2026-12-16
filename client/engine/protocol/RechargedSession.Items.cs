namespace Endless.Apple.Protocol;

public sealed partial class RechargedSession
{
    // Current 0x504800: descriptor serializer 0x66d630, wire action30/family13.
    public byte[] ConfigureLuckyCharm(int itemId=0)
    {
        if(wireVersion is not (RechargedWireVersion.Current0458 or RechargedWireVersion.Current0459) || itemId is <0 or >64008)throw new ArgumentOutOfRangeException(nameof(itemId));
        // Current4fdee8 query(char1);4fdf68 selection(short). Neither consumes an inventory descriptor.
        return Packet(itemId==0?(byte)1:(byte)21,230,EoWire.Number(itemId==0?1:itemId,itemId==0?1:2));
    }
    public byte[] UseItem(ItemDescriptor item)
    {
        if(item.ItemId<=0)throw new ArgumentException("Empty item identity.",nameof(item));
        return Packet(35,100,item.ToArray());
    }
    public byte[] ResetClass(ItemDescriptor item,int classId)
    {
        // Current710120 -> 504744: exact descriptor plus chosen class short.
        if(item.ItemId<=0 || classId is <1 or >252)throw new ArgumentException("Invalid class reset selection.");
        return Packet(35,100,[..item.ToArray(),..EoWire.Number(classId,2)]);
    }
    public byte[] UseTextItem(ItemDescriptor item,string text)
    {
        // Official50469c: descriptor followed by raw text, no delimiter.
        if(item.ItemId<=0 || WorldTextItem.Validate(text) is not null)throw new ArgumentException("Invalid text-item input.");
        return Packet(35,100,[..item.ToArray(),..System.Text.Encoding.Latin1.GetBytes(text)]);
    }

    public byte[] EquipWeapon(ItemDescriptor item,int mode) => ChangeEquipment(item,mode,0,false);

    public byte[] ChangeEquipment(ItemDescriptor item,int mode,int subLocation,bool remove)
    {
        if(item.ItemId<=0 || mode is <0 or >5 || subLocation is <0 or >1)throw new ArgumentOutOfRangeException(nameof(mode));
        // Current 0x4fe340 / 0x4fe498: descriptor, mode, sublocation.
        return Packet(remove?(byte)27:(byte)17,227,[..item.ToArray(),..EoWire.Number(mode,1),..EoWire.Number(subLocation,1)]);
    }

    public byte[] DiscardItem(ItemDescriptor item,int amount)
    {
        if(item.ItemId<=1 || amount is <=0 or >16194276)throw new ArgumentOutOfRangeException(nameof(amount));
        // Official0458 50455c ->0459 506188: descriptor + three-byte quantity.
        // Domain45/100 maps to0458 raw38/13 and0459 raw35/14.
        return Packet(45,100,[..item.ToArray(),..EoWire.Number(amount,3)]);
    }

    public byte[] DropItem(ItemDescriptor item,int amount,int x,int y)
    {
        if(item.ItemId<=0 || amount is <=0 or >16194276 || x is <0 or >249 || y is <0 or >249)
            throw new ArgumentOutOfRangeException(nameof(amount));
        // Current 0x5042cd..0x50452d: descriptor, three-byte amount, X/Y chars.
        return Packet(44,100,[..item.ToArray(),..EoWire.Number(amount,3),..EoWire.Number(x,1),..EoWire.Number(y,1)]);
    }

    public byte[] PickUpQuestMapItem(int localId,int x,int y)
    {
        if(localId is <63003 or >64000 || x is <0 or >249 || y is <0 or >249)throw new ArgumentOutOfRangeException(nameof(localId));
        // Official0458 4adc92..4adcf3 ->503cc4: clicked X/Y chars,
        // synthetic map UID short; current raw51/78. Quest dialogue mode2
        // (4fe8b4) belongs to a different, quest-bound item class.
        return Packet(90,57,[..EoWire.Number(x,1),..EoWire.Number(y,1),..EoWire.Number(localId,2)]);
    }

    public byte[] PickUpItem(int groundId)
    {
        if(groundId is <0 or >64008)throw new ArgumentOutOfRangeException(nameof(groundId));
        // Official map-item click 0x4ae489 -> 0x504ce0: ground UID short.
        return Packet(42,100,EoWire.Number(groundId,2));
    }

}
