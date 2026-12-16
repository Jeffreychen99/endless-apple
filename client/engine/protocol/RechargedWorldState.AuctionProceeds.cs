using System.Text;

namespace Endless.Apple.Protocol;

public sealed partial class RechargedWorldState
{
    public string? AuctionSellerNotice {get;private set;}
    private bool auctionSaleNoticePending;
    private (int Item,int Price,string Buyer)? latestAuctionSaleNotice;
    public long AuctionSaleNoticeRevision {get;private set;}
    public bool AuctionProceedsAvailable=>auctionSaleNoticePending || OwnAuctions?.Listings.Any(static row=>row.Seller.Length>0)==true;
    public int? UncollectedAuctionSales=>auctionSaleNoticePending?null:OwnAuctions?.Listings.Count(static row=>row.Seller.Length>0);
    public bool AuctionCollectionAvailable=>GiftBox?.Entries.Count>0
        || AuctionPurchased is not null && !AuctionDeliveryConfirmed
        || AuctionProceedsAvailable;
    private bool auctionOpenQueued;
    public bool RequestAuctionOpen()
    {
        if(worldWireVersion!=RechargedWireVersion.Current0459 || auctionOpenQueued)return false;
        auctionOpenQueued=QueueAuctionRead(CommandKind.AuctionOpen,0,0,recent:true);
        return auctionOpenQueued;
    }

    private bool ApplyAuctionSellerNotice(ReadOnlySpan<byte> packet)
    {
        if(worldWireVersion!=RechargedWireVersion.Current0459)return false;
        // Official 54c2ec: sold item short, price int, buyer text after the sixth payload byte.
        if(packet[0]==170)
        {
            if(packet.Length<8 || packet.Length>43)return true;
            try
            {
                var item=EoWire.Number(packet.Slice(2,2));var price=EoWire.Number(packet.Slice(4,4));
                var buyer=Encoding.Latin1.GetString(packet[8..]).TrimEnd((char)255);
                if(item<=0 || price<=0 || buyer.Any(char.IsControl))return true;
                ownAuctionsConfirmedAt=long.MinValue;auctionSaleNoticePending=true;AuctionSaleNoticeRevision++;
                latestAuctionSaleNotice=(item,price,buyer);
                var name=QuestItemName?.Invoke(item)??$"item #{item}";
                SellerMessage($"Sold {name} for {price:N0} Eons"+(buyer.Length==0?".":$" to {buyer}."));
            }
            catch(InvalidDataException){/* An unreadable sale notice has no inventory effect. */}
            return true;
        }
        if(packet[0]!=2)return false;
        // Windows 54c85c/54c8c6: proceeds followed by the absolute Eons balance.
        // It uses the latter for inventory item 1 at 54c910.
        try
        {
            if(packet.Length!=10)throw new InvalidDataException("Incomplete proceeds receipt.");
            var amount=EoWire.Number(packet.Slice(2,4));var balance=EoWire.Number(packet.Slice(6,4));
            if(amount>balance)throw new InvalidDataException("Invalid proceeds balance.");
            if(Inventory is {} inventory && !InventoryUnsupported)
                Inventory=inventory.WithEons(balance);
            // The server reports net proceeds after its fee; the row holds the gross asking price.
            if(collectingSale && auctionSaleSent && delisting is {} row && amount>0 && amount<=row.Price && (long)proceedsBaseline+amount==balance)
                proceedsConfirmed=true;
            SellerMessage($"Collected {amount:N0} Eons from auction sales. Balance {balance:N0} Eons.");
            ReconcileAuctionSelling();
        }
        catch(InvalidDataException){InventoryUnsupported=true;SellerMessage("The auction proceeds receipt was incomplete. Reconnect to refresh your balance.");}
        return true;
    }

    private void SellerMessage(string text)
    {
        AuctionSellerNotice=text;
        AddChat(new(++chatId,WorldChatChannel.System,"Auction",text));
    }
}

public sealed partial class RechargedSession
{
    // The two writes made by the 0.4.59 market-open handler at 73e2fc and 73e310.
    internal byte[] CollectAuctionSale(int id,int category)
    {
        if(wireVersion!=RechargedWireVersion.Current0459 || id<=0 || category is <0 or >252)throw new InvalidDataException("Invalid proceeds request.");
        return Packet(42,54,[..EoWire.Number(category,1),..EoWire.Number(id,4)]);
    }
    internal byte[] OpenAuctionBoard()=>Packet(36,54,EoWire.Number(0,1));
    internal byte[] RequestAuctionBoardUpdate()=>Packet(20,54,EoWire.Number(0,1));
}
