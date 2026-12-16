namespace Endless.Apple.Protocol;

public sealed record LootBoxPrize(int ItemId,int Amount,int Rarity);
public sealed record LootBoxOffer(int Context,int CostItem,int Price,string Name,IReadOnlyList<LootBoxPrize> Prizes)
{
    internal static LootBoxOffer Parse(ReadOnlySpan<byte> body)
    {
        int split=body.IndexOf((byte)255);
        if(split<7)throw new InvalidDataException("Incomplete loot box offer.");
        var r=new EoSpanReader(body[..6]);
        if(r.ReadNumber(1)!=1)throw new InvalidDataException("Unsupported loot box offer.");
        int context=r.ReadNumber(2),costItem=r.ReadNumber(2),price=r.ReadNumber(1);
        string name=WorldChat.Text(body[6..split],128);
        var entries=new EoSpanReader(body[(split+1)..]);
        int count=entries.ReadNumber(1);
        if(entries.Remaining!=6*count)throw new InvalidDataException("Incomplete loot box prize list.");
        var prizes=new LootBoxPrize[count];
        for(int i=0;i<count;i++)prizes[i]=new(entries.ReadNumber(2),entries.ReadNumber(3),entries.ReadNumber(1));
        return new(context,costItem,price,name,Array.AsReadOnly(prizes));
    }
}
public sealed record LootBoxResult(int Index,ItemDescriptor Item,int Amount);
public sealed partial class RechargedSession
{
    internal byte[] OpenLootBox(int context)=>Packet(15,235,EoWire.Number(context,2));
}
public sealed partial class RechargedWorldState
{
    public LootBoxOffer? LootBox {get;private set;}
    public LootBoxResult? LootBoxResult {get;private set;}
    public string? LootBoxStatus {get;private set;}
    private readonly PendingWorldAction<WorldCommand> lootPayment=new();
    public bool LootBoxPending=>lootPayment.Command is not null;
    private bool HasLootBoxCost(LootBoxOffer offer)=>Inventory is {} bag && bag.Entries.Where(e=>e.ItemId==offer.CostItem).Sum(e=>(long)e.Amount)>=offer.Price;
    public bool CanOpenLootBox=>LootBox is {} offer && !LootBoxPending && LootBoxResult is null && TransferReady && !TradeBusy && !DropPending && HasLootBoxCost(offer);
    public bool RequestLootBox(LootBoxOffer offer)
    {
        if(!ReferenceEquals(offer,LootBox) || !CanOpenLootBox)return false;
        var cmd=new WorldCommand(CommandKind.LootBox,offer.Context,Generation:SceneRevision);
        if(!moves.Writer.TryWrite(cmd))return false;
        lootPayment.Begin(cmd,NowMilliseconds);LootBoxStatus="Opening…";return true;
    }
    private byte[]? DispatchLootBox(WorldCommand cmd,RechargedSession session)
    {
        if(lootPayment.Command!=cmd || lootPayment.Sent)return null;
        if(LootBox is not {} offer || offer.Context!=cmd.Value || cmd.Generation!=SceneRevision || TransitionPending ||
            HumanVerificationRequired || CutsceneInputLocked || InventoryUnsupported || !HasLootBoxCost(offer))
        {lootPayment.Clear();LootBoxStatus="The offer changed.";return null;}
        lootPayment.MarkSent(NowMilliseconds);return session.OpenLootBox(cmd.Value);
    }
    public void CloseLootBox()
    {
        LootBox=null;LootBoxResult=null;LootBoxStatus=null;
        if(!lootPayment.Sent)lootPayment.Clear();
    }
    public void ViewLootBoxPrizes(){LootBoxResult=null;LootBoxStatus=null;}
    private bool ExpireLootBox()
    {
        if(!lootPayment.IsDue(NowMilliseconds))return false;
        if(lootPayment.Sent){inventoryBaselineInvalid=true;InventoryIssue="Loot box cost unconfirmed. Refresh inventory before spending.";}
        lootPayment.Clear();LootBoxStatus="Loot box reply delayed.";return true;
    }
    private bool ReceiveLootBox(ReadOnlySpan<byte> packet)
    {
        if(packet[0]==9)
        {
            if(TransitionPending || HumanVerificationRequired || LootBoxPending)return false;
            try
            {
                var offer=LootBoxOffer.Parse(packet[2..]);
                if(chestAction.Command?.Kind==CommandKind.ChestOpen)DismissChest();
                LootBox=offer;LootBoxResult=null;LootBoxStatus=null;return true;
            }
            catch(InvalidDataException){return false;}
        }
        try
        {
            var r=new EoSpanReader(packet[2..]);
            var cost=ItemDescriptor.Parse(r.ReadBytes(10));int left=r.ReadNumber(4),weight=r.ReadNumber(2),capacity=r.ReadNumber(2);
            int slot=r.ReadNumber(1);var prize=ItemDescriptor.Parse(r.ReadBytes(10));int amount=r.ReadNumber(3);
            r.EnsureEnd();
            if(prize.ItemId<=0 || amount<=0)throw new InvalidDataException("Invalid loot box prize.");
            if(InventoryBaselineAvailable())Inventory=Inventory!.SetAmount(new(cost,left,weight)) with {Capacity=capacity};
            if(lootPayment.Command is {} cmd && lootPayment.Sent)
            {
                if(LootBox is {} offer && offer.Context==cmd.Value && cmd.Generation==SceneRevision)
                    LootBoxResult=new(Math.Max(0,slot-1),prize,amount);
                lootPayment.Clear();LootBoxStatus=null;
            }
            return true;
        }
        catch(InvalidDataException){return InvalidInventory(packet);}
    }
}
