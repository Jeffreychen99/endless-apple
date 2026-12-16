using Endless.Apple.Protocol;
namespace Endless.Apple.World;

/// <summary>Local presentation groups for confirmed descriptor identities, never separate bags.</summary>
public sealed class InventoryPages
{
    public const int Count=3;
    private readonly Dictionary<ItemDescriptor,int> pages=[];
    public int PageOf(ItemDescriptor? item)=>item is null?0:pages.GetValueOrDefault(item);
    public void Reconcile(IEnumerable<ItemDescriptor> items)
    {
        var present=items as IReadOnlySet<ItemDescriptor>??items.ToHashSet();
        foreach(var item in pages.Keys.Where(i=>!present.Contains(i)).ToArray())pages.Remove(item);
        foreach(var item in present)pages.TryAdd(item,0);
    }
    public bool Move(ItemDescriptor item,int page)
    {
        if(page is <0 or >=Count || !pages.ContainsKey(item))return false;
        pages[item]=page;return true;
    }
}
