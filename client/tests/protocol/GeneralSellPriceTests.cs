using Endless.Apple.World;
internal static class GeneralSellPriceTests
{
    public static int Run(string root)
    {
        var catalog=ItemCatalog.Load(root);var count=0;
        var searchCatalog=new ItemCatalog();
        var data=new List<byte>("EIF"u8.ToArray());data.AddRange(new byte[7]);data.AddRange(new byte[]{5,58,0});
        foreach(var name in new[]{"Archer","Royal archer armor","Archer boots"})
        {data.AddRange(Endless.Apple.Protocol.EoWire.Number(name.Length,1));data.AddRange(System.Text.Encoding.Latin1.GetBytes(name));data.AddRange(Enumerable.Repeat((byte)1,78));}
        searchCatalog.Append(data.ToArray());
        var archer=WorldLookupText.Search(searchCatalog,"archer");
        if(!archer.Any(row=>row.Name.Contains("Royal",StringComparison.OrdinalIgnoreCase) && row.Name.Contains("archer",StringComparison.OrdinalIgnoreCase)))
            throw new Exception("Middle-of-name auction search must include Royal archer items.");
        if(!archer.Select(x=>x.Id).SequenceEqual(WorldLookupText.Search(searchCatalog," ARCHER ").Select(x=>x.Id)))
            throw new Exception("Item search must ignore case and surrounding whitespace.");
        count+=2;

        foreach(var (id,price) in new[]{(764,17),(732,36)})
        {
            if(catalog.Find(id)?.GeneralSellPrice!=price)throw new Exception("Current published resale value does not match independent desktop observation.");
            count++;
        }
        if(catalog.Find(268)?.AuctionLotSize!=20 || catalog.Find(1963)?.AuctionLotSize!=1)
            throw new Exception("Published auction lots must match the desktop fixed-lot rule.");
        count+=2;
        return count;
    }
}
