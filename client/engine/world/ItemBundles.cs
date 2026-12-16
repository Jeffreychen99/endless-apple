using Endless.Apple.Protocol;
namespace Endless.Apple.World;

public sealed record BundleReward(int ItemId,int Amount);
public sealed partial class ItemCatalog
{
    private readonly Dictionary<int,List<BundleReward>> bundles=[];
    internal void AppendBundles(ReadOnlySpan<byte> data)
    {
        if(frozen)throw new InvalidOperationException("Shared asset catalogs are immutable.");
        var records=CurrentPubFormat.Records(data,"EIB"u8,56);
        if(records.Length!=EoWire.Number(data.Slice(7,2))*6)throw new InvalidDataException("Invalid item bundle record count.");
        var reader=new EoSpanReader(records);var parsed=new List<(int Group,BundleReward Reward)>();
        while(reader.Remaining>0)
        {
            int group=reader.ReadNumber(2),id=reader.ReadNumber(2),amount=reader.ReadNumber(2);
            if(group<1 || Find(id) is null || amount<1)throw new InvalidDataException("Invalid item bundle reward.");
            parsed.Add((group,new(id,amount)));
        }
        foreach(var row in parsed)
        {
            if(!bundles.TryGetValue(row.Group,out var rewards))bundles.Add(row.Group,rewards=[]);
            rewards.Add(row.Reward);
        }
    }
    public IReadOnlyList<BundleReward>? BundleContents(int itemId)=>Find(itemId) is {Type:48} item &&
        bundles.TryGetValue(item.EffectTarget,out var rewards)?rewards.AsReadOnly():null;

    public string? BundleSummary(int id)=>BundleContents(id) is {} contents
        ?string.Join(", ",contents.Select(r=>$"{r.Amount} × {Find(r.ItemId)!.Name}")):null;

    // The Windows preflight at 668e50 visits all the rewards before sending
    // a use request. Its simulated bag has three 17-by-4 pages (670bf2).
    public bool CanOpenBundle(int itemId,WorldInventory bag)=>CanOpenBundle(itemId,bag,null);
    public bool CanOpenBundle(int itemId,WorldInventory bag,IReadOnlyList<DesktopBagSlot>? slots)
    {
        if(BundleContents(itemId) is not {} contents)return false;
        var reusable=bag.Entries.Where(e=>e.Descriptor?.IsPlain==true).Select(e=>e.ItemId).ToHashSet();
        var newStacks=contents.Select(r=>r.ItemId).Distinct().Where(id=>!reusable.Contains(id)).ToArray();
        if(newStacks.Length==0)return true;
        var existing=bag.Entries.Select(e=>Find(e.ItemId)?.Footprint??(1,1)).ToArray();
        var incoming=newStacks.Select(id=>Find(id)?.Footprint??(1,1)).ToArray();
        return DesktopBagLayout.CanAdd(slots??DesktopBagLayout.Place(existing),existing,incoming);
    }
}
