#if MACCATALYST
using Endless.Apple.Protocol;
using Endless.Apple.World;
namespace Endless.Apple.iOS;

internal sealed partial class InventoryGridView
{
    private sealed record DesktopBag(IReadOnlyList<InventoryEntry> Entries,DesktopBagSlot[] Slots,(int Width,int Height)[] Sizes);
    private DesktopBag desktopBag=new([],[],[]);

    private void ReflowDesktopBag()
    {
        var sizes=entries.Select(entry=>catalog.Find(entry.ItemId)?.Footprint??(1,1)).ToArray();
        var saved=new Dictionary<int,DesktopBagSlot>();
        for(var i=0;i<entries.Count;i++)
            if(entries[i].Descriptor is {} key && preferred.TryGetValue(key,out var point))
                saved[i]=new(pages.PageOf(key),point.X,point.Y);
        var slots=DesktopBagLayout.Place(sizes,saved);
        for(var i=0;i<entries.Count;i++)
            if(entries[i].Descriptor is {} key)
            {
                pages.Move(key,slots[i].Page);
                preferred[key]=(slots[i].X,slots[i].Y);
            }
        desktopBag=new(entries,slots,sizes);
    }

    private IReadOnlyList<InventoryPlacement> DesktopBagPage(int page)
    {
        var visible=new List<InventoryPlacement>();
        for(var i=0;i<entries.Count;i++)
        {
            var slot=desktopBag.Slots[i];
            if(slot.Page!=page)continue;
            var size=desktopBag.Sizes[i];
            visible.Add(new(i,slot.X,slot.Y,size.Width,size.Height));
        }
        return visible;
    }

    private bool MoveDesktopBagPage(ItemDescriptor item,int page)
    {
        var index=0;
        while(index<entries.Count && entries[index].Descriptor!=item)index++;
        if(index==entries.Count || DesktopBagLayout.FindSpace(desktopBag.Slots,desktopBag.Sizes,desktopBag.Sizes[index],page) is not {} slot
            || !pages.Move(item,page))return false;
        preferred[item]=(slot.X,slot.Y);
        ReflowDesktopBag();
        return true;
    }

#if DEBUG
    internal void MeasureDesktopBagQuantity(IReadOnlyList<InventoryEntry> first)
    {
        var second=first.Select(entry=>entry with {Amount=8}).ToArray();
        Update(first);Update(second);
        var original=buttons[0].Handle;
        var allocation=GC.GetAllocatedBytesForCurrentThread();
        var start=System.Diagnostics.Stopwatch.GetTimestamp();
        for(var i=0;i<30;i++)Update(i%2==0?first:second);
        var elapsed=System.Diagnostics.Stopwatch.GetElapsedTime(start);
        var bytes=GC.GetAllocatedBytesForCurrentThread()-allocation;
        var selected=0;
        void OnSelection(InventoryEntry entry,string _) => selected=entry.Amount;
        SelectionChanged+=OnSelection;
        buttons[0].SendActionForControlEvents(UIKit.UIControlEvent.TouchUpInside);
        SelectionChanged-=OnSelection;
        if(selected!=8 || (buttons[0].ViewWithTag(2) as UIKit.UILabel)?.Text!="8")
            throw new InvalidOperationException("Selection did not use the latest confirmed quantity.");
        Console.WriteLine($"Bag quantity benchmark: 30 updates, {bytes} allocated bytes, {elapsed.TotalMilliseconds:F2} ms, reused={buttons[0].Handle==original}.");
    }
    internal void VerifyDesktopBagPages(IReadOnlyList<InventoryEntry> original)
    {
        if(!ReferenceEquals(entries,original) || VisibleItemCount!=68 ||
            desktopBag.Slots[67]!=new DesktopBagSlot(0,16,3) || desktopBag.Slots[68]!=new DesktopBagSlot(1,0,0))
            throw new InvalidOperationException("The native desktop bag did not fill the first 17 by 4 page.");
        if(buttons[67].Frame.GetMaxY()>Bounds.Height || buttons[67].Frame.GetMaxX()>Bounds.Width)
            throw new InvalidOperationException("The last visible desktop slot is clipped.");
        var item=original[0].Descriptor??throw new InvalidOperationException("Missing fixture descriptor.");
        SelectPage(1);LayoutIfNeeded();
        if(VisibleItemCount!=1 || placements.Single().Index!=68)
            throw new InvalidOperationException("The second page did not retain its item.");
        if(!MoveDesktopBagPage(item,2))throw new InvalidOperationException("Could not move the item to an empty page.");
        SelectPage(2);LayoutIfNeeded();
        if(VisibleItemCount!=1 || placements.Single().Index!=0 || desktopBag.Slots[1]!=new DesktopBagSlot(0,1,0))
            throw new InvalidOperationException("Moving a stack repacked another slot.");
    }
#endif

    internal bool CanOpenDesktopBundle(int id,WorldInventory bag)
    {
        var displayed=desktopBag;
        return ReferenceEquals(displayed.Entries,bag.Entries) && catalog.CanOpenBundle(id,bag,displayed.Slots);
    }
}

public sealed partial class GameHudView
{
    internal bool CanOpenDesktopBundle(int id,WorldInventory bag)=>inventory.CanOpenDesktopBundle(id,bag);
#if DEBUG
    private InventoryEntry[] DesktopBagFixture(int count)=>Enumerable.Range(1,itemCatalog.Count)
        .Where(id=>itemCatalog.Find(id) is {InventoryGraphic:>0,Footprint:(1,1)})
        .Take(count).Select(id=>new InventoryEntry(id,1){Descriptor=ItemDescriptor.Parse([..EoWire.Number(id,2),1,1,1,1,1,1,1,1])}).ToArray();
    internal void MeasureDesktopBagQuantity()=>inventory.MeasureDesktopBagQuantity(DesktopBagFixture(64));

    internal void VerifyDesktopBagLayout()
    {
        var entries=DesktopBagFixture(69);
        expanded=true;selected="Bag";UpdateInventory(new WorldInventory(20,70,entries));
        LayoutIfNeeded();inventory.SelectPage(0);inventory.LayoutIfNeeded();
        CaptureDesktopPreview("eo-desktop-bag-page-one-offline");
        inventory.VerifyDesktopBagPages(entries);
        CaptureDesktopPreview("eo-desktop-bag-page-three-offline");
        Console.WriteLine("PASS: desktop bag slot geometry, spillover and page movement preserve the other items.");
    }
#endif
}
#endif
