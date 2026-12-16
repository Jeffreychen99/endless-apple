namespace Endless.Apple.World;

/// <summary>Local grid placement only; never changes item identity, quantity or server state.</summary>
public static class InventoryArrangement
{
    public const int MaximumRows=4096;
    public static IReadOnlyList<InventoryPlacement> Place(IReadOnlyList<(int Width,int Height)> sizes,int columns,
        IReadOnlyDictionary<int,(int X,int Y)> preferred)
    {
        // Reuse the desktop-footprint validation and ordinary packing contract.
        var initial=InventoryLayout.Pack(sizes,columns);
        var placed=new Dictionary<int,InventoryPlacement>();var occupied=new HashSet<(int,int)>();
        bool Fits(InventoryPlacement p)=>p.X>=0 && p.Y>=0 && p.X<=columns-p.Width && p.Y<=MaximumRows-p.Height
            && Cells(p).All(c=>!occupied.Contains(c));
        void Add(InventoryPlacement p){placed.Add(p.Index,p);foreach(var cell in Cells(p))occupied.Add(cell);}
        foreach(var p in initial)
            if(preferred.TryGetValue(p.Index,out var at) && Fits(p with {X=at.X,Y=at.Y}))Add(p with {X=at.X,Y=at.Y});
        foreach(var p in initial.Where(p=>!placed.ContainsKey(p.Index)))
        {
            var found=false;
            for(var y=0;y<=MaximumRows-p.Height && !found;y++)for(var x=0;x<=columns-p.Width;x++)
            {var candidate=p with {X=x,Y=y};if(!Fits(candidate))continue;Add(candidate);found=true;break;}
            // Dense bags can outgrow fragmented preferences. Keep every
            // confirmed stack visible through the validated ordinary packing.
            if(!found)return initial;
        }
        return placed.Values.OrderBy(p=>p.Index).ToArray();
    }
    public static IReadOnlyList<InventoryPlacement>? Move(IReadOnlyList<InventoryPlacement> layout,int index,int x,int y,int columns)
    {
        if(columns is <2 or >InventoryLayout.MaximumColumns || layout.Count>1024)return null;
        var source=layout.FirstOrDefault(p=>p.Index==index);if(source is null || source.Width is <1 or >2 || source.Height is <1 or >4
            || x<0 || y<0 || x>columns-source.Width || y>MaximumRows-source.Height)return null;
        var moved=source with {X=x,Y=y};
        bool Overlap(InventoryPlacement a,InventoryPlacement b)=>a.X<b.X+b.Width && b.X<a.X+a.Width && a.Y<b.Y+b.Height && b.Y<a.Y+a.Height;
        var touched=layout.Where(p=>p.Index!=index && Overlap(p,moved)).ToArray();
        if(touched.Length>1)return null;
        var next=layout.Select(p=>p.Index==index?moved:touched.Length==1 && p.Index==touched[0].Index?p with {X=source.X,Y=source.Y}:p).ToArray();
        var occupied=new HashSet<(int,int)>();var ids=new HashSet<int>();
        foreach(var p in next)
        {
            if(!ids.Add(p.Index) || p.Width is <1 or >2 || p.Height is <1 or >4 || p.X<0 || p.Y<0
                || p.X>columns-p.Width || p.Y>MaximumRows-p.Height)return null;
            foreach(var cell in Cells(p))if(!occupied.Add(cell))return null;
        }
        return next;
    }
    private static IEnumerable<(int,int)> Cells(InventoryPlacement p)
    {for(var y=p.Y;y<p.Y+p.Height;y++)for(var x=p.X;x<p.X+p.Width;x++)yield return(x,y);}
}
