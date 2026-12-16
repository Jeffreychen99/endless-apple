namespace Endless.Apple.Protocol;

/// <summary>Supported current item-use replies: wire 2/13, domain 2/100.</summary>
public sealed record WorldItemUse(int Type,ItemDescriptor Item,int Remaining,int Weight)
{
    public int? Hp {get;init;}
    public int? Tp {get;init;}
    public int? Stamina {get;init;}
    public int? Skin {get;init;}
    public int? HairColor {get;init;}
    public int? TextEffect {get;init;}
    public int? PlayerEffectId {get;init;}
    public int? MaxHp {get;init;}
    public int? MaxTp {get;init;}
    public WorldAttributes? Attributes {get;init;}
    public static bool SupportsType(int? type) => type is 3 or 4 or 5 or 6 or 8 or 30 or 31 or 32 or 33 or 34 or 35 or 36 or 37 or 38 or 41 or 47 or 40 or 42 or 44 or 45 or 46 or 48;
    public static bool SupportsItem(int? type,int? effectTarget)=>SupportsType(type) && (type!=48 || effectTarget>0) && (type!=8 || effectTarget is 0 or 1) && (type!=33 || effectTarget is 1 or 2) && (type!=34 || effectTarget is >0 and <=64008) && (type!=35 || WorldSceneSound.RelativePath(effectTarget??0) is not null) && (type!=40 || effectTarget==0) && (type!=47 || effectTarget is >0 and <=64008);
    public static WorldItemUse Parse(ReadOnlySpan<byte> packet)
    {
        // 0.4.58 0x51efac..0x51fc1c: common type1, descriptor10,
        // count4, weight2; each type has its own effect suffix.
        if(packet.Length<19 || packet[0]!=2 || packet[1]!=100)
            throw new InvalidDataException("Unsupported item-use reply.");
        var type=EoWire.Number(packet.Slice(2,1));
        // Knowledge42 uses the common acknowledgement only; its knowledge/point outcome
        // is independent. The desktop does not read a classic SkillReward suffix.
        var length=type switch {3=>33,4 or 6 or 8 or 31 or 34 or 35 or 36 or 37 or 38 or 41 or 47 or 40 or 42 or 44 or 48=>19,5 or 30 or 33=>20,45=>21,32=>53,_=>0};
        if(packet.Length!=length)throw new InvalidDataException("Unsupported item-use variant.");
        var item=ItemDescriptor.Parse(packet.Slice(3,10));
        if(item.ItemId<=0)throw new InvalidDataException("Empty item-use identity.");
        var result=new WorldItemUse(type,item,EoWire.Number(packet.Slice(13,4)),EoWire.Number(packet.Slice(17,2)));
        if(type==3)
        {
            // Recovered amounts are presentation only; vitals are absolute.
            _=EoWire.Number(packet.Slice(19,2));_=EoWire.Number(packet.Slice(21,2));_=EoWire.Number(packet.Slice(23,2));
            return result with {Hp=EoWire.Number(packet.Slice(25,3)),Tp=EoWire.Number(packet.Slice(28,3)),Stamina=EoWire.Number(packet.Slice(31,2))};
        }
        // Melt skin is clamped by the official setter 0x5b2488; hair dye
        // calls 0x5b2428. Neither changes health, equipment, or hair style.
        if(type==5)return result with {Skin=Math.Min(15,EoWire.Number(packet.Slice(19,1)))};
        if(type==30)return result with {HairColor=EoWire.Number(packet.Slice(19,1))};
        // Current51fa8b..51fb3c supplies the authoritative EME effect ID;
        // the item's effect-target metadata is not this acknowledgement ID.
        if(type==45)return result with {PlayerEffectId=EoWire.Number(packet.Slice(19,2))};
        if(type==33)
        {
            var effect=EoWire.Number(packet.Slice(19,1));
            if(effect is not (1 or 2))throw new InvalidDataException("Unsupported text-item effect.");
            return result with {TextEffect=effect};
        }
        if(type==32)
        {
            // 0x51fc1c..0x520452: max HP/TP, six attribute shorts,
            // five derived triples, opaque presentation char. No current HP/TP.
            _=EoWire.Number(packet.Slice(52,1));
            return result with {MaxHp=EoWire.Number(packet.Slice(19,3)),MaxTp=EoWire.Number(packet.Slice(22,3)),
                Attributes=WorldAttributes.Read(packet.Slice(25,12),packet.Slice(37,15))};
        }
        return result;
    }
}
