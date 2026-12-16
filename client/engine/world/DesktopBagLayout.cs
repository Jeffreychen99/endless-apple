namespace Endless.Apple.World;

public readonly record struct DesktopBagSlot(int Page,int X,int Y);

/// <summary>The original desktop bag holds three 17 by 4 pages.</summary>
public static class DesktopBagLayout
{
    public const int Columns=17,Rows=4;

    public static DesktopBagSlot[] Place(IReadOnlyList<(int Width,int Height)> sizes,
        IReadOnlyDictionary<int,DesktopBagSlot>? preferred=null)
    {
        var result=new DesktopBagSlot[sizes.Count];
        Array.Fill(result,new(-1,0,0));
        Span<uint> cells=stackalloc uint[InventoryPages.Count*Rows];
        cells.Clear();
        if(preferred is not null)
        {
            for(var i=0;i<sizes.Count;i++)
                if(preferred.TryGetValue(i,out var slot) && Reserve(cells,slot,sizes[i]))result[i]=slot;
        }
        List<int>? overflow=null;
        for(var i=0;i<sizes.Count;i++)
        {
            if(result[i].Page>=0)continue;
            if(FirstFit(cells,sizes[i]) is {} slot)result[i]=slot;
            else (overflow??=[]).Add(i);
        }
        // Keep every server-confirmed stack accessible even if the snapshot
        // cannot fit the desktop bag. These rows never count as capacity.
        if(overflow is not null)
        {
            var sizesOutside=overflow.Select(i=>sizes[i]).ToArray();
            foreach(var placed in InventoryLayout.Pack(sizesOutside,Columns))
                result[overflow[placed.Index]]=new(InventoryPages.Count-1,placed.X,placed.Y+Rows);
        }
        return result;
    }

    public static DesktopBagSlot? FindSpace(IReadOnlyList<DesktopBagSlot> slots,
        IReadOnlyList<(int Width,int Height)> sizes,(int Width,int Height) incoming,int page)
    {
        if(page is <0 or >=InventoryPages.Count || slots.Count!=sizes.Count)return null;
        Span<uint> cells=stackalloc uint[InventoryPages.Count*Rows];
        cells.Clear();
        for(var i=0;i<slots.Count;i++)
            if(slots[i].Page==page && slots[i].Y<Rows && !Reserve(cells,slots[i],sizes[i]))return null;
        return FirstFit(cells,incoming,page);
    }

    internal static bool CanAdd(IReadOnlyList<DesktopBagSlot> slots,IReadOnlyList<(int Width,int Height)> existing,
        IReadOnlyList<(int Width,int Height)> incoming)
    {
        if(slots.Count!=existing.Count)return false;
        Span<uint> cells=stackalloc uint[InventoryPages.Count*Rows];
        cells.Clear();
        for(var i=0;i<slots.Count;i++)
            if(!Reserve(cells,slots[i],existing[i]))return false;
        foreach(var size in incoming)
            if(FirstFit(cells,size) is null)return false;
        return true;
    }

    private static DesktopBagSlot? FirstFit(Span<uint> cells,(int Width,int Height) size,int? onlyPage=null)
    {
        for(var page=onlyPage??0;page<(onlyPage??(InventoryPages.Count-1))+1;page++)
        for(var y=0;y<=Rows-size.Height;y++)
        for(var x=0;x<=Columns-size.Width;x++)
        {
            var slot=new DesktopBagSlot(page,x,y);
            if(Reserve(cells,slot,size))return slot;
        }
        return null;
    }

    private static bool Reserve(Span<uint> cells,DesktopBagSlot slot,(int Width,int Height) size)
    {
        if(slot.Page is <0 or >=InventoryPages.Count || size.Width is <1 or >2 || size.Height is <1 or >4 ||
            slot.X<0 || slot.Y<0 || slot.X>Columns-size.Width || slot.Y>Rows-size.Height)return false;
        var mask=((1u<<size.Width)-1)<<slot.X;
        var start=slot.Page*Rows+slot.Y;
        var end=start+size.Height;
        for(var i=start;i<end;i++)if((cells[i]&mask)!=0)return false;
        for(var i=start;i<end;i++)cells[i]|=mask;
        return true;
    }
}
