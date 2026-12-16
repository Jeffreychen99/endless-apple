namespace Endless.Apple.Protocol;

public sealed partial class RechargedSession
{

    public byte[] OpenBank(int npc)=>WorldNpc.IsAddressableInstance(npc,wireVersion)?Packet(36,239,EoWire.Number(npc,2)):throw new ArgumentOutOfRangeException(nameof(npc));
    public byte[] BankTransfer(int context,bool withdraw,int amount)=>BankTransfer(context,withdraw,amount,1);
    internal byte[] BankTransfer(int context,bool withdraw,int amount,int currency)
    {
        if(context<=0 || amount<=0 || currency is not (1 or 2))throw new ArgumentOutOfRangeException(nameof(amount));
        // 500f2c/501040: context3, currency1, amount4.
        return Packet((byte)(withdraw?20:17),239,[..EoWire.Number(context,3),..EoWire.Number(currency,1),..EoWire.Number(amount,4)]);
    }

    internal byte[] UpgradeBankLocker(bool slots,int level)
    {
        if(wireVersion!=RechargedWireVersion.Current0459 || level<0 || level>=(slots?18:99))
            throw new ArgumentOutOfRangeException(nameof(level));
        // 5086d8/5087a4 send type and the present level, both EO chars.
        Span<byte> payload=stackalloc byte[2];
        EoWire.WriteNumber(slots?1:0,payload[..1]);
        EoWire.WriteNumber(level,payload[1..]);
        return Packet(RechargedWorldState.LockerUpgradeAction,239,payload);
    }

    // Official 0x5036ec: NPC instance short + ordinary-service mode char.
    public byte[] OpenShop(int npcId)
    {
        if(!WorldNpc.IsAddressableInstance(npcId,wireVersion))throw new ArgumentOutOfRangeException(nameof(npcId));
        return Packet(36,242,[..EoWire.Number(npcId,2),..EoWire.Number(0,1)]);
    }

    public byte[] ShopCraft(int recipeIndex,int itemId,int sessionId)
    {
        if(recipeIndex is <0 or >252 || itemId is <=0 or >64008 || sessionId<0)
            throw new ArgumentOutOfRangeException(nameof(recipeIndex));
        // Official 0x503b10: raw recipe index, item ID, shop session.
        return Packet(16,242,[..EoWire.Number(recipeIndex,1),..EoWire.Number(itemId,2),..EoWire.Number(sessionId,4)]);
    }
    // 0x503c78/0x503dd0: full descriptor, quantity int, shop session int.
    public byte[] ShopTrade(bool buy,ItemDescriptor item,int amount,int sessionId)
    {
        if(item.ItemId<=1 || amount<=0 || sessionId<0)throw new ArgumentOutOfRangeException(nameof(amount));
        return Packet((byte)(buy?34:33),242,[..item.ToArray(),..EoWire.Number(amount,4),..EoWire.Number(sessionId,4)]);
    }

    // Official 0.4.58 locker controls at 0x506580 and remote #bank at 0x507878.
    // Physical open includes vault coordinates and mode 1; remote view uses 0,0.
    public byte[] OpenLocker(int x,int y) => Packet(36,241,[..EoWire.Number(x,1),..EoWire.Number(y,1),..EoWire.Number(1,1)]);
    public byte[] ViewLocker() => Packet(38,241,[..EoWire.Number(0,1),..EoWire.Number(0,1)]);
    // Official 0.4.58 locker deposit/withdraw controls at 0x506b20/0x506c74:
    // vault coordinates, full ten-byte item identity, and a three-byte quantity.
    public byte[] DepositLocker(int x,int y,ItemDescriptor item,int amount)
    {
        if(amount is <=0 or >=253*253*253)throw new ArgumentOutOfRangeException(nameof(amount));
        return Packet(17,241,[..EoWire.Number(x,1),..EoWire.Number(y,1),..item.ToArray(),..EoWire.Number(amount,3)]);
    }
    public byte[] WithdrawLocker(int x,int y,ItemDescriptor item,int amount)
    {
        if(amount is <=0 or >=253*253*253)throw new ArgumentOutOfRangeException(nameof(amount));
        return Packet(20,241,[..EoWire.Number(x,1),..EoWire.Number(y,1),..item.ToArray(),..EoWire.Number(amount,3)]);
    }

    // Current official 0x507698, 0x507b50, 0x5074cc, 0x507600,
    // 0x50777c and 0x50783c. Sending alone never establishes acceptance/completion.
    public byte[] RequestTrade(int id) => TradeParticipantPacket(1,138,id);
    public byte[] AcceptTrade(int id) => TradeParticipantPacket(3,0,id);
    private byte[] TradeParticipantPacket(byte action,int kind,int id)
    {
        if(id is <=0 or >64008)throw new ArgumentOutOfRangeException(nameof(id));
        return Packet(action,236,[..EoWire.Number(kind,1),..EoWire.Number(id,2)]);
    }
    public byte[] AgreeTrade(int stage)
    {
        if(stage is <0 or >2)throw new ArgumentOutOfRangeException(nameof(stage));
        return Packet(22,236,EoWire.Number(stage,1));
    }
    public byte[] CancelTrade() => Packet(37,236,EoWire.Number(0,1));
    public byte[] OfferTrade(ItemDescriptor descriptor,int amount)
    {
        if(descriptor.ItemId<=0)throw new ArgumentException("Empty item identity.",nameof(descriptor));
        if(amount<=0)throw new ArgumentOutOfRangeException(nameof(amount));
        return Packet(17,236,[..descriptor.ToArray(),..EoWire.Number(amount,4)]);
    }
    public byte[] RemoveTradeOffer(ItemDescriptor descriptor)
    {
        if(descriptor.ItemId<=0)throw new ArgumentException("Empty item identity.",nameof(descriptor));
        return Packet(27,236,descriptor.ToArray());
    }
    public byte[] OpenChest(int x,int y)
    {
        ValidateChestPosition(x,y);
        // Official 0x505da8: wire31/58, two coordinate chars.
        return Packet(36,235,[..EoWire.Number(x,1),..EoWire.Number(y,1)]);
    }
    public byte[] DepositChest(int x,int y,ItemDescriptor item,int amount)
    {
        ValidateChestPosition(x,y);
        if(item.ItemId<=0 || amount is <=0 or >16194276)throw new ArgumentOutOfRangeException(nameof(amount));
        // 0x505e74: wire16/58, coordinates + exact descriptor + quantity triple.
        return Packet(17,235,[..EoWire.Number(x,1),..EoWire.Number(y,1),..item.ToArray(),..EoWire.Number(amount,3)]);
    }
    public byte[] TakeChest(int x,int y,ItemDescriptor item)
    {
        ValidateChestPosition(x,y);
        if(item.ItemId<=0)throw new ArgumentOutOfRangeException(nameof(item));
        // 0x505fc8: wire17/58, coordinates + descriptor; no quantity field.
        return Packet(20,235,[..EoWire.Number(x,1),..EoWire.Number(y,1),..item.ToArray()]);
    }
    private static void ValidateChestPosition(int x,int y)
    {if(x is <0 or >249 || y is <0 or >249)throw new ArgumentOutOfRangeException(nameof(x));}

}
