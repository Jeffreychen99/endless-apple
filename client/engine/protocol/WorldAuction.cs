using System.Text;

namespace Endless.Apple.Protocol;

public sealed record WorldAuctionListing(int Id,ItemDescriptor Item,int Amount,int Price,int RemainingMinutes,string Seller)
{
    // Current54d290→73e608 stores the value at+50;4d5acf passes it to73ddf4.
    public string TimeRemaining()
    {
        if(RemainingMinutes<=0)return "expired";
        var days=RemainingMinutes/1440;
        if(days>=10)return $"{days} days";
        var hours=RemainingMinutes%1440/60;var minutes=RemainingMinutes%60;
        return $"{(days>0?$"{days}d ":"")}{hours:00}h {minutes:00}m";
    }
}
public sealed record WorldAuctionSnapshot(IReadOnlyList<WorldAuctionListing> Listings)
{
    public int Category {get;init;}
    public int RequestedItemId {get;init;}
    public bool IsRecent {get;init;}
    // Current 54a81c..54acef: FF-delimited records, 23 numeric bytes then seller.
    public static WorldAuctionSnapshot Parse(ReadOnlySpan<byte> payload,bool ownListings=false)
    {
        // Current server sends encoded short zero (01 FE) when the filter has no listings.
        if(payload.Length==2 && payload[0]==1 && payload[1]==254)return new(Array.Empty<WorldAuctionListing>());
        if(payload.Length>60000)throw new InvalidDataException("Auction reply too large.");
        var rows=new List<WorldAuctionListing>();var ids=new HashSet<int>();
        while(!payload.IsEmpty)
        {
            var end=payload.IndexOf((byte)255);
            if(end<23 || end>87 || rows.Count>=10000)throw new InvalidDataException($"Unsupported auction record: separator={end}, remaining={payload.Length}, rows={rows.Count}.");
            var b=payload[..end];var id=EoWire.Number(b[..4]);
            var item=ItemDescriptor.Parse(b.Slice(4,10));var amount=EoWire.Number(b.Slice(14,1));
            var price=EoWire.Number(b.Slice(15,4));var expires=EoWire.Number(b.Slice(19,4));
            var seller=Encoding.Latin1.GetString(b[23..]);
            if(id<=0 || item.ItemId<=0 || price<=0 || amount<=0 || !ownListings && seller.Length==0 || seller.Any(char.IsControl) || !ids.Add(id))
                throw new InvalidDataException($"Invalid auction listing: id={id}, item={item.ItemId}, amount={amount}, price={price}, sellerLength={seller.Length}, controlText={seller.Any(char.IsControl)}.");
            rows.Add(new(id,item,amount,price,expires,seller));payload=payload[(end+1)..];
        }
        return new(rows.AsReadOnly());
    }
}
