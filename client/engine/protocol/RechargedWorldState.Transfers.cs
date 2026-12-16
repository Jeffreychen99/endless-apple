namespace Endless.Apple.Protocol;

public sealed partial class RechargedWorldState
{
    private int tradeGeneration,tradeRequestPlayer,tradeCanceledPlayer;
    private WorldCommand? tradeCommand,deferredTradeCancel;
    private bool tradeDismissed,tradeFinalSent;
    private long tradeDeadline;
    private int tradeConsentRevision=-1;
    private WorldInventory? tradeInventory;
    public string? TradeStatus {get;private set;}
    public bool TradeUnconfirmed {get;private set;}
    public bool TradePending=>tradeCommand is not null || tradeRequestPlayer>0 || tradeFinalSent;
    public bool TradeBusy=>Trade.Active || Trade.Invitation is not null || TradePending || TradeUnconfirmed;
    public bool TradeVisible=>!tradeDismissed && (TradeBusy || TradeStatus is not null || TradeUnsupported);
    private bool OtherInventoryTransferBusy=>WaterPending || TradeBusy || DropPending || DiscardPending || LockerBusy || ChestPending || BankPending;
    private bool InventoryTransferBusy=>AuctionSalePending || CombatTransferBusy;
    // Proceeds and explicitly compatible playtest listings share the combat lane. Inventory actions still serialize.
    private bool CombatTransferBusy=>WeddingSpending || SpawnRegistrationSpending || WaypointSpending || LootBoxPending || ChargingJukebox || BountyClaimPending || lawSubmission is not null || innRequest?.Action==InnAction.Pay || HaircutPending || guildDeposit is not null || LoadoutPending || GiftClaimPending || (AuctionSalePending && !collectingSale && !combatCompatibleAuctionSale) || AuctionMutationPending || DashPending || OtherInventoryTransferBusy || SkillLearningPending;
    private bool TransferReady=>TransferBaseReady && !SkillLearningPending && !DiscardPending;
    private bool TransferBaseReady=>TransferBaseWithoutHarvest && !Harvest.Pending;
    private bool TransferBaseWithoutHarvest=>TransferBaseWithoutBank && !BankPending;
    private bool TransferBaseWithoutBank=>!LoadoutPending && LoadoutBaseReady;
    private bool LoadoutBaseReady=>!WaypointSpending && !LootBoxPending && !ChargingJukebox && !BountyClaimPending && guildDeposit is null && !GiftClaimPending && !AuctionSalePending && !AuctionMutationPending && !DashPending && Entered && !WaterPending && !CutsceneInputLocked && !TransitionPending && !MovePending && !PosturePending
        && !EquipmentPending && !ItemUsePending && !StatSpendPending && !LockerBusy && !ChestPending
        && !ShopPending && !shopTradeInFlight && !shopOpenInFlight && shopNpc is null && dialogueNpc is null && !talkQueued
        && transportNpc is null && !travelQueued && PendingPickup is null
        && Player is {Hp:>0,Downed:false} && Inventory is not null && !InventoryUnsupported;
    public bool CanRequestTrade(int id)=>TransferReady && !MapInvitationsRestricted && !TradeBusy && !DropPending && !TradeUnsupported && id!=playerId && actors.ContainsKey(id);
    private bool TradeReady=>TransferReady && !DropPending && Trade.Active && !TradePending && !TradeUnsupported && !TradeUnconfirmed;
    public bool CanOfferTrade(ItemDescriptor item,int amount)=>TradeReady && Trade.OwnAgreement==0 && amount>0
        && Inventory!.Entries.Any(e=>e.Descriptor==item && e.Amount>=amount) && Trade.OwnOffer!.Items.Count<100 && !Trade.OwnOffer.Items.Any(e=>e.Descriptor==item);
    public bool CanRemoveTradeOffer(ItemDescriptor item)=>TradeReady && Trade.OwnAgreement==0 && Trade.OwnOffer!.Items.Any(e=>e.Descriptor==item);
    public bool CanAgreeTrade(int stage,int revision)=>TradeReady && revision==Trade.Revision && (stage switch
    {
        0=>Trade.OwnAgreement==1,
        1=>Trade.OwnAgreement==0 && (Trade.OwnOffer!.Items.Count>0 || Trade.PartnerOffer!.Items.Count>0),
        2=>Trade.OwnAgreement==1 && Trade.PartnerAgreement>=1 && tradeConsentRevision==revision,
        _=>false
    });
    private bool QueueTrade(CommandKind kind,int value=0,ItemDescriptor? item=null,int amount=0)
    {
        var command=new WorldCommand(kind,value,Generation:tradeGeneration,Item:item,Amount:amount);
        if(!moves.Writer.TryWrite(command))
        {
            if(kind!=CommandKind.TradeCancel){TradeStatus="Busy. Try again when ready.";return false;}
            deferredTradeCancel=command;
        }
        tradeCommand=command;tradeDismissed=false;tradeDeadline=NowMilliseconds+10000;
        return true;
    }
    public bool RequestTrade(int id)
    {
        if(!CanRequestTrade(id))return false;
        CancelMovementIntent();tradeCanceledPlayer=0;tradeGeneration++;Trade.Clear();tradeInventory=Inventory;tradeRequestPlayer=id;
        TradeStatus=$"Requesting trade with {actors[id].Name}…";
        if(QueueTrade(CommandKind.TradeRequest,id))return true;
        tradeRequestPlayer=0;return false;
    }
    public bool CanAcceptTradeInvitation(int id)=>TransferReady && !MapInvitationsRestricted && !DropPending && !Trade.Active && !TradePending && !TradeUnconfirmed && !TradeUnsupported && Trade.Invitation?.PlayerId==id;
    public bool AcceptTradeInvitation(int id)
    {
        if(!CanAcceptTradeInvitation(id))return false;
        CancelMovementIntent();tradeCanceledPlayer=0;tradeGeneration++;tradeInventory=Inventory;tradeRequestPlayer=id;TradeStatus="Accepting invitation…";
        if(QueueTrade(CommandKind.TradeAccept,id))return true;
        tradeRequestPlayer=0;return false;
    }
    public bool RequestTradeOffer(ItemDescriptor item,int amount)
    {
        if(!CanOfferTrade(item,amount))return false;
        TradeStatus="Updating your offer…";return QueueTrade(CommandKind.TradeOffer,Trade.Revision,item,amount);
    }
    public bool RequestTradeRemoval(ItemDescriptor item)
    {
        if(!CanRemoveTradeOffer(item))return false;
        TradeStatus="Removing item…";return QueueTrade(CommandKind.TradeRemove,Trade.Revision,item);
    }
    public bool RequestTradeAgreement(int stage,int revision)
    {
        if(!CanAgreeTrade(stage,revision))return false;
        TradeStatus=stage==0?"Unlocking your offer…":stage==1?"Accepting offer…":"Confirming exchange…";
        return QueueTrade(CommandKind.TradeAgree,stage,amount:revision);
    }
    public bool CancelTrade()
    {
        if(!TradeBusy || TradeUnconfirmed || tradeCommand?.Kind==CommandKind.TradeCancel)return false;
        if(Trade.Invitation is not null && !Trade.Active && !TradePending)
        {Trade.Clear();tradeGeneration++;tradeDismissed=true;TradeStatus=null;return true;}
        CancelMovementIntent();tradeCanceledPlayer=tradeRequestPlayer>0?tradeRequestPlayer:Trade.PartnerOffer?.PlayerId??tradeCanceledPlayer;tradeGeneration++;TradeStatus="Canceling trade…";
        return QueueTrade(CommandKind.TradeCancel);
    }
    public void DismissTradeStatus()
    {if(!Trade.Active && !TradePending || TradeUnconfirmed){tradeDismissed=true;if(!TradeUnconfirmed)TradeStatus=null;}}
    private bool DispatchTrade(WorldCommand command,RechargedSession session,out byte[]? packet)
    {
        packet=null;
        if(command.Generation!=tradeGeneration || tradeCommand!=command || TradeUnconfirmed)return false;
        // Revalidate revisions, inventory identity/count and world readiness at socket dispatch.
        var allowed=command.Kind switch
        {
            CommandKind.TradeCancel=>TradeBusy,
            CommandKind.TradeRequest=>TransferReady && !MapInvitationsRestricted && actors.ContainsKey(command.Value),
            CommandKind.TradeAccept=>TransferReady && !MapInvitationsRestricted && Trade.Invitation?.PlayerId==command.Value,
            CommandKind.TradeOffer=>TransferReady && !TradeUnsupported && Trade.Active && Trade.Revision==command.Value && Trade.OwnAgreement==0
                && Inventory!.Entries.Any(e=>e.Descriptor==command.Item && e.Amount>=command.Amount),
            CommandKind.TradeRemove=>TransferReady && !TradeUnsupported && Trade.Active && Trade.Revision==command.Value && Trade.OwnAgreement==0
                && Trade.OwnOffer!.Items.Any(e=>e.Descriptor==command.Item),
            CommandKind.TradeAgree=>TransferReady && !TradeUnsupported && Trade.Active && Trade.Revision==command.Amount
                && (command.Value==0 || command.Value==1 && Trade.OwnAgreement==0
                    || command.Value==2 && Trade.OwnAgreement==1 && Trade.PartnerAgreement>=1 && tradeConsentRevision==Trade.Revision),
            _=>false
        };
        if(!allowed){tradeCommand=null;tradeDeadline=0;tradeRequestPlayer=0;TradeStatus="Trade changed. Review the current offer.";return false;}
        packet=command.Kind switch
        {
            CommandKind.TradeRequest=>session.RequestTrade(command.Value),CommandKind.TradeAccept=>session.AcceptTrade(command.Value),
            CommandKind.TradeCancel=>session.CancelTrade(),CommandKind.TradeOffer=>session.OfferTrade(command.Item!,command.Amount),
            CommandKind.TradeRemove=>session.RemoveTradeOffer(command.Item!),_=>session.AgreeTrade(command.Value)
        };
        tradeFinalSent|=command.Kind==CommandKind.TradeAgree && command.Value==2;tradeDeadline=NowMilliseconds+10000;return true;
    }
    private bool ApplyTrade(ReadOnlySpan<byte> packet)
    {
        if(packet[0]==1 && (!ReceiveInteractionInvitations || MapInvitationsRestricted))return false;
        try
        {
            var value=WorldTrade.Parse(packet);
            if(value is TradeClosed closed && (closed.PlayerId==playerId || closed.PlayerId==tradeRequestPlayer || closed.PlayerId==Trade.Invitation?.PlayerId || closed.PlayerId==Trade.PartnerOffer?.PlayerId))
            {Trade.Clear();FinishTrade("Trade canceled.");return true;}
            if(value is TradeCompleted completed)
            {
                if(!Trade.Active || completed.First.PlayerId!=playerId && completed.Second.PlayerId!=playerId)return false;
                if(completed.First.PlayerId!=Trade.PartnerOffer?.PlayerId && completed.Second.PlayerId!=Trade.PartnerOffer?.PlayerId)return false;
                if(!tradeFinalSent){TradeUnsupported=InventoryUnsupported=TradeUnconfirmed=true;TradeStatus="Unexpected trade completion. Reconnect to refresh inventory.";return true;}
                WorldInventory? next=null;
                try {next=ReconcileTradeInventory(completed);}
                catch(InvalidDataException){InventoryUnsupported=true;}
                if(!Trade.Apply(value))return false;
                if(next is not null)Inventory=next;
                FinishTrade(next is null?"Trade completed. Reconnect to refresh inventory.":"Trade completed.");return true;
            }
            if(!Trade.Apply(value))return false;
            TradeUnsupported=false;tradeDismissed=false;
            switch(value)
            {
                case TradeOpened:
                    tradeInventory=Inventory;tradeRequestPlayer=0;tradeCommand=null;tradeDeadline=0;tradeConsentRevision=-1;tradeFinalSent=false;TradeUnconfirmed=false;
                    CancelMovementIntent();TradeStatus="Choose items for your offer.";
                    if(Trade.PartnerOffer?.PlayerId==tradeCanceledPlayer)CancelTrade();
                    break;
                case TradeOffersChanged:
                    tradeConsentRevision=-1;tradeFinalSent=false;
                    if(tradeCommand is {} change && (change.Kind==CommandKind.TradeAgree
                        || change.Kind==CommandKind.TradeOffer && Trade.OwnOffer!.Items.Any(e=>e.Descriptor==change.Item && e.Amount==change.Amount)
                        || change.Kind==CommandKind.TradeRemove && !Trade.OwnOffer!.Items.Any(e=>e.Descriptor==change.Item)))
                    {tradeCommand=null;tradeDeadline=0;}
                    TradeStatus="Offer updated. Review both sides.";break;
                case TradeOwnAgreement own:
                    if(tradeCommand is {Kind:CommandKind.TradeAgree} pending && pending.Amount==Trade.Revision && pending.Value==own.Stage)
                    {tradeConsentRevision=own.Stage==1?Trade.Revision:-1;tradeCommand=null;tradeDeadline=own.Stage==2?NowMilliseconds+10000:0;TradeStatus=own.Stage==1?"Your offer is accepted.":own.Stage==2?"Waiting for exchange confirmation…":"You can edit your offer.";}
                    break;
                case TradeAgreement agreement when agreement.PlayerId==playerId:
                    if(tradeCommand is {Kind:CommandKind.TradeAgree} waiting && waiting.Amount==Trade.Revision && waiting.Value==agreement.Stage)
                    {tradeConsentRevision=agreement.Stage==1?Trade.Revision:-1;tradeCommand=null;tradeDeadline=agreement.Stage==2?NowMilliseconds+10000:0;TradeStatus="Agreement updated.";}
                    break;
                case TradeClosed:
                    FinishTrade("Trade canceled.");break;
                case TradeNotice notice:
                    // Status codes never imply acceptance or a completed exchange.
                    if(notice.Action==32){TradeStatus="Waiting for the other player…";break;}
                    if(!Trade.Active){Trade.Clear();tradeRequestPlayer=0;tradeCommand=null;tradeDeadline=0;}
                    else if(tradeCommand?.Kind!=CommandKind.TradeCancel){tradeCommand=null;tradeDeadline=0;tradeFinalSent=false;}
                    TradeStatus=notice.Action==31?"Trade request declined.":"Trade request was not accepted.";break;
            }
            return true;
        }
        catch(InvalidDataException){if(packet[0]==35)InventoryUnsupported=true;TradeUnsupported=true;TradeStatus="Could not verify this trade. Cancel and reconnect.";return true;}
    }
    private WorldInventory ReconcileTradeInventory(TradeCompleted completed)
    {
        if(Inventory is null || InventoryUnsupported || tradeInventory is null)throw new InvalidDataException("Trade inventory unavailable.");
        var own=completed.First.PlayerId==playerId?completed.First:completed.Second;
        var other=completed.First.PlayerId==playerId?completed.Second:completed.First;
        if(!SameOffer(own,Trade.OwnOffer!) || !SameOffer(other,Trade.PartnerOffer!))throw new InvalidDataException("Completion changed the reviewed offers.");
        var entries=Inventory.Entries.ToList();var changed=false;var alreadyApplied=true;
        foreach(var item in own.Items.Concat(other.Items).Select(e=>e.Descriptor!).Distinct())
        {
            var before=tradeInventory.Entries.FirstOrDefault(e=>e.Descriptor==item)?.Amount??0;
            var removed=own.Items.FirstOrDefault(e=>e.Descriptor==item)?.Amount??0;
            var added=other.Items.FirstOrDefault(e=>e.Descriptor==item)?.Amount??0;
            var after=(long)before-removed+added;
            if(removed>before || after<0 || after>int.MaxValue)throw new InvalidDataException("Trade quantity mismatch.");
            var index=entries.FindIndex(e=>e.Descriptor==item);var current=index<0?0:entries[index].Amount;
            if(current!=before && current!=after)throw new InvalidDataException("Inventory changed during trade.");
            if(index>=0)entries.RemoveAt(index);
            if(after>0 || item.ItemId==1)entries.Add(new(item.ItemId,(int)after){Descriptor=item});
            changed|=after!=before;alreadyApplied&=current==after;
        }
        if(entries.Count>1024)throw new InvalidDataException("Trade inventory overflow.");
        // Completion has item deltas, no weight. Keep that field explicitly unknown
        // until a server inventory/vital transaction supplies its current value.
        return Inventory with {Entries=entries.AsReadOnly(),WeightConfirmed=Inventory.WeightConfirmed && (!changed || alreadyApplied && !ReferenceEquals(Inventory,tradeInventory))};
    }
    private static bool SameOffer(TradeOffer a,TradeOffer b)=>a.PlayerId==b.PlayerId && a.Items.Count==b.Items.Count
        && a.Items.All(x=>b.Items.Any(y=>x.Descriptor==y.Descriptor && x.Amount==y.Amount));
    private void FinishTrade(string status)
    {tradeGeneration++;tradeCommand=deferredTradeCancel=null;tradeRequestPlayer=0;tradeDeadline=0;tradeInventory=null;tradeConsentRevision=-1;tradeFinalSent=false;TradeUnconfirmed=false;TradeStatus=status;tradeDismissed=false;}
    private bool ExpireTransfers(long now)
    {
        var changed=false;
        if(deferredTradeCancel is {} deferred && moves.Writer.TryWrite(deferred))deferredTradeCancel=null;
        if(CutsceneInputLocked && TradeBusy && !TradeUnconfirmed && tradeCommand?.Kind!=CommandKind.TradeCancel)changed|=CancelTrade();
        if(tradeDeadline>0 && now>=tradeDeadline)
        {
            tradeDeadline=0;TradeUnconfirmed=Trade.Active;TradeStatus=TradeUnconfirmed
                ?"Trade not confirmed. Reconnect before changing items.":"No response to the trade request.";
            if(TradeUnconfirmed)InventoryUnsupported=true;
            tradeCommand=deferredTradeCancel=null;tradeRequestPlayer=0;changed=true;
        }
        if(Trade.Active && !TradePending && !TradeUnconfirmed && (Player is {Hp:<=0} || Trade.PartnerOffer is {} partner && !actors.ContainsKey(partner.PlayerId)))
            changed|=CancelTrade();
        if(DiscardPending && now>=discardDeadline){FailDiscard();changed=true;}
        if(dropItem is not null && now>=dropDeadline){FailDrop();changed=true;}
        return changed;
    }
    private void InterruptTransfers()
    {
        if(TradeBusy){if(tradeFinalSent)InventoryUnsupported=true;FinishTrade("Trade canceled on leaving the area.");}
        Trade.Clear();if(DropPending)FailDrop();if(DiscardPending)FailDiscard();
    }

    private ItemDescriptor? dropItem;
    private int dropAmount,dropBefore,dropScene,dropX,dropY,dropOriginX,dropOriginY;
    private long dropDeadline;
    private bool dropSent;
    public Func<bool>? MapBlocksGroundDrops {get;set;}
    public bool GroundDropsBlocked=>MapBlocksGroundDrops?.Invoke()==true;
    public bool DropPending=>dropItem is not null;
    public string? DropStatus {get;private set;}
    public WorldItemDrop? ConfirmedDrop {get;private set;}
    public bool CanDrop(ItemDescriptor item,int amount)=>TransferReady && !GroundDropsBlocked && !TradeBusy && !DropPending && amount is >0 and <=16194276
        && Inventory!.Entries.Any(e=>e.Descriptor==item && e.Amount>=amount);
    public bool RequestDrop(ItemDescriptor item,int amount)=>RequestDrop(item,amount,Player?.X??-1,Player?.Y??-1);
    // The Hall of Pain offering uses an adjacent switch tile. Existing UI
    // callers retain underfoot drops; arbitrary distant coordinates are refused.
    public bool RequestDrop(ItemDescriptor item,int amount,int x,int y)
    {
        if(Player is not {} origin || x is <0 or >252 || y is <0 or >252 || Math.Abs(x-origin.X)+Math.Abs(y-origin.Y)>1)
        {DropStatus="Drop target must be the current or an adjacent tile.";return false;}
        if(GroundDropsBlocked){DropStatus="It is impossible to drop items on the ground on this map.";return false;}
        if(!CanDrop(item,amount))return false;
        DiscardStatus=null;CancelMovementIntent();
        if(!moves.Writer.TryWrite(new(CommandKind.Drop,0,Generation:SceneRevision,Item:item,Amount:amount)))return false;
        dropItem=item;dropAmount=amount;dropBefore=Inventory!.Entries.Single(e=>e.Descriptor==item).Amount;dropScene=SceneRevision;
        dropOriginX=Player!.X;dropOriginY=Player.Y;dropX=x;dropY=y;dropSent=false;dropDeadline=NowMilliseconds+10000;DropStatus="Dropping item…";return true;
    }
    private void FailDrop()
    {if(dropSent)InventoryUnsupported=true;dropItem=null;dropDeadline=0;DropStatus=dropSent?"Drop not confirmed. Reconnect before changing items.":"Item changed. Select it again.";}
    private bool DispatchDrop(WorldCommand command,RechargedSession session,out byte[]? packet)
    {
        packet=null;
        if(GroundDropsBlocked)
        {
            FailDrop();DropStatus="It is impossible to drop items on the ground on this map.";return false;
        }
        if(dropItem!=command.Item || command.Generation!=dropScene || dropScene!=SceneRevision || !TransferReady || TradeBusy
            || Inventory!.Entries.FirstOrDefault(e=>e.Descriptor==dropItem)?.Amount!=dropBefore || Player!.X!=dropOriginX || Player.Y!=dropOriginY)
        {FailDrop();return false;}
        dropSent=true;packet=session.DropItem(dropItem!,dropAmount,dropX,dropY);return true;
    }
    private bool ApplyDrop(ReadOnlySpan<byte> packet)
    {
        if(!DropPending || !dropSent)return false;
        try
        {
            var result=WorldItemDrop.Parse(packet);
            if(result.Item!=dropItem)return false;
            if(Inventory is null || InventoryUnsupported || dropScene!=SceneRevision || result.Amount!=dropAmount
                || result.Remaining!=dropBefore-dropAmount || result.X!=dropX || result.Y!=dropY)throw new InvalidDataException("Drop did not match request.");
            var current=Inventory.Entries.FirstOrDefault(e=>e.Descriptor==dropItem)?.Amount??0;
            if(current!=dropBefore && current!=result.Remaining)throw new InvalidDataException("Drop inventory changed.");
            var next=Inventory.SetAmount(new(result.Item,result.Remaining,result.Weight)) with {Capacity=result.Capacity};
            Inventory=next;groundItems[result.GroundId]=new(result.GroundId,result.Item.ItemId,result.Amount,result.X,result.Y){AppearedMilliseconds=NowMilliseconds};
            Sound(21);ConfirmedDrop=result;dropItem=null;dropDeadline=0;DropStatus=$"Dropped {result.Amount:N0} item{(result.Amount==1?"":"s")}.";return true;
        }
        catch(InvalidDataException){FailDrop();return true;}
    }
}
