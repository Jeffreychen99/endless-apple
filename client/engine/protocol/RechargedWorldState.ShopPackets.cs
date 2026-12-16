namespace Endless.Apple.Protocol;

public sealed partial class RechargedWorldState
{
    // Current-server shop messages; the session remains the only state writer.
    private bool ApplyShopPacket(ReadOnlySpan<byte> packet)
    {
        if(packet[0]==16 && packet[1]==242)
        {
            try
            {
                var result=ShopCraftResult.Parse(packet);
                if(shopCraft is null)throw new InvalidDataException("Unexpected craft confirmation.");
                shopCraft.Acknowledge(result);
                if(shopNpc is not null)ShopStatus="Craft confirmed. Updating inventory…";
                ReconcileCraft();
            }
            catch(InvalidDataException)
            {
                InventoryUnsupported=true;shopCraft=null;shopTradeInFlight=false;ShopPending=false;shopDeadline=0;
                if(shopNpc is not null)ShopStatus="Inventory could not be verified. Reconnect before crafting.";
            }
            return true;
        }
        if(packet[1]==242 && packet[0] is 33 or 34)
        {
            // Replies remain authoritative even if the user closed the modal in flight.
            try
            {
                var result=ShopTradeResult.Parse(packet);
                if(Inventory is null || InventoryUnsupported)throw new InvalidDataException("Inventory unavailable.");
                Inventory=result.Apply(Inventory);if(shopNpc is not null)ShopStatus=result.Buy?"Purchase complete.":"Sale complete.";
            }
            catch(InvalidDataException){InventoryUnsupported=true;if(shopNpc is not null)ShopStatus="Inventory could not be verified. Reconnect before trading.";}
            shopTradeInFlight=false;ShopPending=false;shopDeadline=0;return true;
        }
        if(packet[0]==36 && packet[1]==242)
        {
            shopOpenInFlight=false;shopDeadline=0;
            if(shopNpc is null)return false;
            try { Shop=WorldShop.Parse(packet);ShopStatus=null; }
            catch(InvalidDataException e){ShopStatus="Could not read this shop.";ShopReplyIssue=e.Message+" Fields: "+string.Join(",",ShopFieldLengths(packet[2..]));}
            shopDeadline=0;return true;
        }
        return false;
    }
}
