namespace Endless.Apple.Protocol;

public sealed partial class RechargedSession
{
    // 0458:502670 / 0459:50429c, own listings; fixed zero char.
    public byte[] BrowseOwnAuctions()
    {
        RequireAuctionVersion();
        return Packet(80,54,EoWire.Number(0,1));
    }
    // 0458:50283c / 0459:504468. Quantity comes from the publication, not this packet.
    public byte[] CreateAuction(ItemDescriptor item,int price)
    {
        RequireAuctionVersion();
        if(item.ItemId<=1 || price<WorldAuctionSale.MinimumPrice)throw new InvalidDataException("Invalid auction listing.");
        return Packet(17,54,[..item.ToArray(),..EoWire.Number(price,4)]);
    }
    private void RequireAuctionVersion()
    {
        if(wireVersion is not (RechargedWireVersion.Current0458 or RechargedWireVersion.Current0459))
            throw new InvalidDataException("Unsupported auction protocol.");
    }
    // Current502770: category char + item short, raw1/75. Materials category0.
    public byte[] BrowseAuction(int item,int category=0)
    {
        if(item is <1 or >64008)throw new InvalidDataException("Unsupported auction item.");
        return AuctionQuery(category,item);
    }
    // Current7423d0/50439c: Filter Type sends a category and item short zero.
    internal byte[] BrowseAuctionCategory(int category)
    {
        if(wireVersion!=RechargedWireVersion.Current0459)throw new InvalidDataException("Unsupported auction category query.");
        return AuctionQuery(category,0);
    }
    private byte[] AuctionQuery(int category,int item)
    {
        RequireAuctionVersion();
        if(category is <0 or >252)throw new InvalidDataException("Unsupported auction category.");
        return Packet(1,54,[..EoWire.Number(category,1),..EoWire.Number(item,2)]);
    }
    // Current5060cc /50613c: raw31/76 browse, raw17/76 descriptor + quantity3.
    public byte[] BrowseGiftBox()=>Packet(36,55,EoWire.Number(1,1));
    public byte[] ClaimGift(ItemDescriptor item,int amount)
    {
        if(wireVersion is not (RechargedWireVersion.Current0458 or RechargedWireVersion.Current0459) || amount is <1 or >16194276)throw new InvalidDataException("Invalid Gift Box amount.");
        return Packet(20,55,[..item.ToArray(),..EoWire.Number(amount,3)]);
    }
    // Current502a90: materials category char + exact listing int, raw29/75.
    internal byte[] DelistAuction(int listing,int category)
    {
        if(wireVersion!=RechargedWireVersion.Current0459 || listing<=0 || category is <0 or >252)
            throw new InvalidDataException("Unsupported auction delisting request.");
        return Packet(30,54,[..EoWire.Number(category,1),..EoWire.Number(listing,4)]);
    }
    public byte[] BuyAuction(int listing,int category=0)
    {
        if(wireVersion is not (RechargedWireVersion.Current0458 or RechargedWireVersion.Current0459) || listing<=0 || category is <0 or >252)
            throw new InvalidDataException("Unsupported auction purchase.");
        return Packet(34,54,[..EoWire.Number(category,1),..EoWire.Number(listing,4)]);
    }
}
