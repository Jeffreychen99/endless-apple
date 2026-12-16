using Endless.Apple.Protocol;

namespace Endless.Apple.World;

public sealed record ItemAppearance(int Graphic, int Type, int Subtype)
{
    public string Name {get;init;} = "";
    public int InventoryGraphic {get;init;}
    public int GeneralSellPrice {get;init;}
    // Official sell form uses EIF numeric byte 75, with zero/one meaning one item.
    public int AuctionLotSize {get;init;}=1;
    public int EffectTarget {get;init;}
    public WorldInstrument? Instrument {get;init;}
    public int UseCooldownGroup {get;init;}
    public int UseCooldownMilliseconds {get;init;}
    public int Weight {get;init;}
    public int Element {get;init;}
    public int? CraftGender {get;init;}
    public int ProjectileRange {get;init;}
    public int InventorySize {get;init;}
    public int EquipmentRestriction {get;init;}
    // Current client 0x735649 requires the EIF short at numeric offset 15.
    public bool LuckyCharmSelectable {get;init;}
    public string BaseStatsText {get;init;}="";
    public bool Cursed=>EquipmentRestriction==2;
    public int GroundGraphic(int amount)
    {
        if(amount<=0 || InventoryGraphic<=0)return 0;
        // Current 0x65d48c returns currency index 1..5; map sprite loader
        // 0x65c478..0x65c47f maps index to resource 101+2*index.
        if(Type==2)return 2*(amount>=100000?5:amount>=10000?4:amount>=100?3:amount>=2?2:1)+1;
        return InventoryGraphic*2-1;
    }
    public (int Width,int Height) Footprint => InventorySize is >=0 and <=7
        ? (InventorySize/4+1,InventorySize%4+1) : (1,1);
}

public sealed partial class ItemCatalog
{
    private bool frozen;
    internal ItemCatalog Freeze(){frozen=true;return this;}
    private readonly List<ItemAppearance> items = [];
    private readonly WorldTransportPayment?[] transportPayments=new WorldTransportPayment?[10];
    // 6625e0 indexes type43 items by effect target;66391c normalizes mode to1..9.
    public WorldTransportPayment? TransportPayment(int mode)=>transportPayments[mode is >=1 and <=9?mode:1];
    public int Count => items.Count;
    public ItemAppearance? Find(int id) => id > 0 && id <= items.Count ? items[id-1] : null;
    public string PickupMessage(WorldItemPickup pickup)
    {
        var name=Find(pickup.Descriptor.ItemId)?.Name;
        return $"Picked up {pickup.Amount}x {(string.IsNullOrWhiteSpace(name)?"Unknown item":name)}";
    }
    public static ItemCatalog Load(string root)
    {
        var result = new ItemCatalog();
        foreach (var path in Directory.GetFiles(Path.Combine(root,"data","pub"),"dat_items*.epf").Order(StringComparer.Ordinal))
            result.Append(File.ReadAllBytes(path));
        if (result.Count == 0) throw new InvalidDataException("Item tables are missing.");
        foreach(var file in Directory.GetFiles(Path.Combine(root,"data","pub"),"dat_itbun*.epf").Order(StringComparer.Ordinal))
            result.AppendBundles(File.ReadAllBytes(file));
        return result;
    }
    public void Append(ReadOnlySpan<byte> data)
    {
        if(frozen)throw new InvalidOperationException("Shared asset catalogs are immutable.");
        var revision=CurrentPubFormat.GameplayRevision(data);
        var records=CurrentPubFormat.Records(data,"EIF"u8,revision);
        var extendedRecord=revision==61;
        var parsed = new List<ItemAppearance>();
        var reader=new EoSpanReader(records);
        while (reader.Remaining>0)
        {
            var length=reader.ReadNumber(1);
            if (length > 50 || length+4>reader.Remaining) throw new InvalidDataException("Truncated item name.");
            var name=reader.ReadLatin1(length);
            var reserved=name=="r";
            var size = reserved ? 4 : extendedRecord ? 81 : 78;
            var record=reader.ReadBytes(size);
            var type = EoWire.Number(record.Slice(3,1));
            var graphic = reserved || type is < 10 or > 28 ? 0 : EoWire.Number(record.Slice(47,3));
            var sample=!reserved && EoWire.Number(record.Slice(4,1))==13?EoWire.Number(record.Slice(50,1)):0;
            var instrument=sample is >=1 and <=8?new WorldInstrument(sample,EoWire.Number(record.Slice(51,1))==1):null;
            var gender=!reserved && type is 12 or 22?EoWire.Number(record.Slice(50,1)):-1;
            parsed.Add(new(graphic,type,reserved?0:EoWire.Number(record.Slice(4,1)))
            {
                Instrument=instrument,
                CraftGender=gender is 0 or 1?gender:null,
                Name=reserved?"Unknown item":name,
                AuctionLotSize=reserved?1:Math.Max(1,EoWire.Number(record.Slice(extendedRecord?78:75,1))),
                GeneralSellPrice=reserved?0:EoWire.Number(record.Slice(extendedRecord?79:76,2)),
                LuckyCharmSelectable=!reserved && EoWire.Number(record.Slice(15,2))>0,
                BaseStatsText=reserved?"":ItemStatistics.Describe(record),
                EquipmentRestriction=reserved?0:EoWire.Number(record.Slice(7,1))/32,
                Element=reserved?0:Math.Min(7,EoWire.Number(record.Slice(13,1))%10),
                UseCooldownGroup=reserved?0:EoWire.Number(record.Slice(71,1)),
                UseCooldownMilliseconds=reserved?0:EoWire.Number(record.Slice(72,2))*100,
                Weight=reserved?0:EoWire.Number(record.Slice(68,1)),
                ProjectileRange=reserved?0:EoWire.Number(record.Slice(69,1)),
                EffectTarget=reserved?0:EoWire.Number(record.Slice(47,3)),
                InventoryGraphic=reserved?0:EoWire.Number(record.Slice(1,2)),
                InventorySize=reserved?0:EoWire.Number(record.Slice(extendedRecord?77:74,1))
            });
            if (items.Count+parsed.Count > 64008) throw new InvalidDataException("Too many items.");
        }
        var first=items.Count+1;
        items.AddRange(parsed);
        for(var i=0;i<parsed.Count;i++)
        {
            var item=parsed[i];
            if(item.Type==43 && item.EffectTarget is >=0 and <10)
                transportPayments[item.EffectTarget]=new(first+i,item.Name);
        }
    }
}
