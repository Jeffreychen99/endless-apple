namespace Endless.Apple.Protocol;

public sealed record WorldDocumentRead(ItemDescriptor Item,int Graphic,int Scene,int Revision);

public sealed partial class RechargedWorldState
{
    private ItemDescriptor? pendingUseItem;
    private int useAmount,useScene,useType;
    private bool useSent,useConfirmed,useTransitionStarted;
    private long useDeadline;
    private bool hairRefreshDue,hairRefreshSent;
    private bool cureRefreshDue,cureRefreshSent,cureAppearance,cureProfile;
    private WorldAttributes? resetAttributes;
    private WorldPointBalances? resetPoints;
    public Func<int,bool>? ClassResetAllowed {private get;set;}
    private int useClass;
    private int useDocumentGraphic;
    private int useSound;
    private readonly Queue<int> itemSounds=[];
    public int[] TakeItemSounds()=>QueueSnapshot.Drain(itemSounds);
    public WorldDocumentRead? LastDocumentRead {get;private set;}
    private string? useText;
    private int? useTextEffect;
    private bool titleRefreshDue;
    private int? classResetBaseline;
    private bool classResetRefreshDue,classResetRefreshSent;
    private bool ResetReady=>Points is not null && Attributes is not null
        && (ConfirmedLevel??(Experience is {} xp?WorldLevelProgress.FromTotal(xp.Total).Level:0))>10;
    public bool ItemUsePending => pendingUseItem is not null;
    public string? ItemUseStatus {get;private set;}
    private bool ItemUseReady => !InventoryTransferBusy && Entered && !StatSpendPending && !CutsceneInputLocked && !TransitionPending && !MovePending && !PosturePending
        && !EquipmentPending && !Harvest.Pending && PendingPickup is null && !ShopPending && !shopTradeInFlight
        && !talkQueued && !shopOpenInFlight && shopNpc is null && dialogueNpc is null && transportNpc is null && !travelQueued
        && Player is {} && (Player.Hp>0 || Player.Downed) && Inventory is not null && !InventoryUnsupported;
    private bool CureEquipmentReady=>Equipment is {Mode:>=0 and <5,SlotDescriptors.Count:15};
    public Func<int,bool>? QuestItemEligible {private get;set;}
    public Func<int,WorldInventory,bool>? BundleFits {private get;set;}
    private bool SpecialItemReady(int type,int id)=>type switch
    {
        41=>Player?.Downed==true,
        47=>Player?.Downed!=true && !questJournalStale && QuestItemEligible?.Invoke(itemEffectTarget?.Invoke(id)??0)==true,
        48=>Player?.Downed!=true && worldWireVersion==RechargedWireVersion.Current0459 && Inventory is {} bag && BundleFits?.Invoke(id,bag)==true,
        _=>Player?.Downed!=true
    };
    public bool CanRequestUse(ItemDescriptor item) => !ItemUsePending && !LuckyCharmPending && ItemUseReady && WorldItemUse.SupportsItem(ItemType(item.ItemId),itemEffectTarget?.Invoke(item.ItemId))
        && SpecialItemReady(ItemType(item.ItemId)??0,item.ItemId)
        && ItemType(item.ItemId) is not (33 or 40)
        && (ItemType(item.ItemId)!=8 || itemEffectTarget?.Invoke(item.ItemId)==0 && ResetReady)
        && (ItemType(item.ItemId)!=32 || CureEquipmentReady)
        && (ItemType(item.ItemId)!=45 || !OwnPlayerEffectActive)
        && Inventory!.Entries.Any(e=>e.Descriptor==item && e.Amount>0);
    public bool RequestUse(ItemDescriptor item)
    {
        if(!CanRequestUse(item))return false;
        return ItemType(item.ItemId)==46?RequestLuckyCharm(item):QueueItemUse(item,0);
    }
    public bool CanChooseClassReset(ItemDescriptor item)=>!ItemUsePending && !LuckyCharmPending && Player?.Downed!=true && ItemUseReady && ItemType(item.ItemId)==8
        && itemEffectTarget?.Invoke(item.ItemId)==1 && ConfirmedClassId is not null && ClassResetAllowed is not null
        && Inventory!.Entries.Any(e=>e.Descriptor==item && e.Amount>0);
    public bool RequestClassReset(ItemDescriptor item,int classId)
    {
        if(!CanChooseClassReset(item) || classId==ConfirmedClassId || ClassResetAllowed?.Invoke(classId)!=true || classId is <1 or >252)return false;
        return QueueItemUse(item,classId);
    }
    public bool CanChooseTextItem(ItemDescriptor item)=>!ItemUsePending && !LuckyCharmPending && Player?.Downed!=true && ItemUseReady && ItemType(item.ItemId)==33
        && itemEffectTarget?.Invoke(item.ItemId) is 1 or 2 && Inventory!.Entries.Any(e=>e.Descriptor==item && e.Amount>0);
    public bool RequestTextItem(ItemDescriptor item,string text)
    {
        if(!CanChooseTextItem(item) || WorldTextItem.Validate(text) is not null)return false;
        return QueueItemUse(item,0,text);
    }
    private bool QueueItemUse(ItemDescriptor item,int classId,string? text=null,WorldFrontItemUse? front=null)
    {
        CancelMovementIntent();
        if(!moves.Writer.TryWrite(new(CommandKind.ItemUse,classId,Generation:SceneRevision,Item:item)))return false;
        useFront=front;useFrontMovementGeneration=movementGeneration;useText=text;useTextEffect=text is null?null:itemEffectTarget?.Invoke(item.ItemId);titleRefreshDue=false;
        useClass=classId;classResetBaseline=ConfirmedClassId;classResetRefreshDue=classResetRefreshSent=false;
        hairRefreshDue=hairRefreshSent=false;cureRefreshDue=cureRefreshSent=cureAppearance=cureProfile=false;
        pendingUseItem=item;useAmount=Inventory!.Entries.Single(e=>e.Descriptor==item).Amount;
        useType=ItemType(item.ItemId)!.Value;useDocumentGraphic=useType==34?itemEffectTarget?.Invoke(item.ItemId)??0:0;
        useSound=useType==35?itemEffectTarget?.Invoke(item.ItemId)??0:0;
        resetAttributes=Attributes;resetPoints=Points;
        useScene=SceneRevision;useSent=useConfirmed=useTransitionStarted=false;useDeadline=NowMilliseconds+10000;
        ItemUseStatus="Using item…";return true;
    }
    private void InterruptItemUse(){if(ItemUsePending)FailItemUse();else {useFront=null;useText=null;useTextEffect=null;}}
    private void FailItemUse()
    {
        if(useSent)InventoryUnsupported=true;
        pendingUseItem=null;useFront=null;useText=null;useTextEffect=null;useDeadline=0;resetAttributes=null;resetPoints=null;classResetRefreshDue=classResetRefreshSent=false;hairRefreshDue=hairRefreshSent=false;cureRefreshDue=cureRefreshSent=cureAppearance=cureProfile=false;
        ItemUseStatus=useSent?"Item use unconfirmed. Reconnect before changing items.":"Item changed. Select it again.";
    }
    private bool ExpireItemUse(long now)
    {
        if(ExpireLuckyCharm(now))return true;
        if(ItemUsePending && useType==8 && useClass==0 && useConfirmed && Points is not null && Attributes is not null
            && !ReferenceEquals(Points,resetPoints) && !ReferenceEquals(Attributes,resetAttributes))
        {CompleteItemUse();return true;}
        if(!ItemUsePending || now<useDeadline)return false;
        FailItemUse();return true;
    }
    private bool ApplyStatResetRefusal(ReadOnlySpan<byte> packet)
    {
        // Official526972..526acf: reply1 means equipped items prevent reset.
        // It is a refusal, not an ambiguous consumption or a successful reset.
        if(!ItemUsePending || useType!=8 || !useSent || useConfirmed || packet.Length!=4)return false;
        try{if(EoWire.Number(packet.Slice(2,2))!=1)return false;}catch(InvalidDataException){return false;}
        useSent=false;FailItemUse();ItemUseStatus=useClass>0?"Remove all equipped items before changing class.":"Remove all equipped items before resetting stats.";return true;
    }
    private void ApplyItemUse(ReadOnlySpan<byte> packet)
    {
        // Never replay a delta or let a late duplicate satisfy another stack's request.
        if(!ItemUsePending || !useSent)return;
        try
        {
            var result=WorldItemUse.Parse(packet);
            if(result.Item!=pendingUseItem)return;
            if(useConfirmed)return;
            if(result.Type!=useType || useScene!=SceneRevision || Inventory is null || InventoryUnsupported
                || (result.Remaining!=useAmount-1 && (result.Type!=34 || result.Remaining!=useAmount)) || result.Type==33 && result.TextEffect!=useTextEffect
                || ((Inventory.Entries.SingleOrDefault(e=>e.Descriptor==result.Item)?.Amount??0) is var current && current!=useAmount && current!=result.Remaining))
                throw new InvalidDataException("Item-use confirmation does not match inventory.");
            var actor=Player;
            if(result.Type!=4 && actor is null)throw new InvalidDataException("Item-use player is unavailable.");
            var updated=Inventory.SetAmount(new(result.Item,result.Remaining,result.Weight));
            if(actor is not null && result.Type!=4)
            {
                actors[playerId]=actor with {Hp=result.Hp??actor.Hp,Tp=result.Tp??actor.Tp,MaxHp=result.MaxHp??actor.MaxHp,MaxTp=result.MaxTp??actor.MaxTp,Stamina=result.Stamina??actor.Stamina,
                    Skin=result.Skin??actor.Skin,HairColor=result.HairColor??actor.HairColor};
                if(result.Stamina is {} stamina)playerStamina=stamina;
            }
            if(result.Attributes is {} attributes){Attributes=attributes;AttributeIssue=null;}
            Inventory=updated;useConfirmed=true;
            if(result.Type==47){questJournalStale=true;journalRefreshDue=NowMilliseconds+300;}
            // Current663edb..663f34 uses the custom sound bank. Mobile waits for
            // confirmed consumption so refusal/cancel/duplicates never play it.
            if(result.Type==35 && itemSounds.Count<32)itemSounds.Enqueue(useSound);
            if(result.Type==45 && result.PlayerEffectId is {} effect)
            {var now=NowMilliseconds;PrunePlayerEffects(now);AddPlayerEffect(playerId,effect,now);}
            if(result.Type==34)LastDocumentRead=new(result.Item,useDocumentGraphic,SceneRevision,(LastDocumentRead?.Revision??0)+1);
            if(result.Type==4){ItemUseStatus="Traveling…";ReconcileTeleportUse();}
            else if(result.Type==8)
            {if(useClass>0){classResetRefreshDue=true;ItemUseStatus="Confirming class…";}else ItemUseStatus="Refreshing reset stats…";}
            else if(result.Type==33){titleRefreshDue=result.TextEffect==1;CompleteItemUse();}
            else if(result.Type==32){cureRefreshDue=true;ItemUseStatus="Refreshing equipment…";}
            else if(result.Type==31){hairRefreshDue=true;ItemUseStatus="Updating appearance…";}
            else CompleteItemUse();
        }
        catch(InvalidDataException){FailItemUse();}
    }
    private void CompleteItemUse()
    {
        ItemUseStatus=useType==34?"Document read.":useType==8?(useClass>0?"Class changed.":"Stats reset."):useType==42?"Book read.":useType==33?(useTextEffect==1?"Title changed.":"Message delivered."):"Item used.";
        pendingUseItem=null;useFront=null;useText=null;useTextEffect=null;useDeadline=0;resetAttributes=null;resetPoints=null;
        classResetRefreshDue=classResetRefreshSent=false;hairRefreshDue=hairRefreshSent=false;cureRefreshDue=cureRefreshSent=cureAppearance=cureProfile=false;
    }
    private void ReconcileHairTool()
    {if(ItemUsePending && useType==31 && useConfirmed && hairRefreshSent)CompleteItemUse();}
    private void ObserveCureAppearance()
    {if(ItemUsePending && useType==32 && useConfirmed && cureRefreshSent){cureAppearance=true;ReconcileCure();}}
    private void ObserveCurePaperdoll()
    {
        if(ItemUsePending && useType==8 && useClass>0 && useConfirmed && classResetRefreshSent && Paperdoll?.PlayerId==playerId)
        {if(Paperdoll.ClassId==useClass)CompleteItemUse();else FailItemUse();return;}
        if(!ItemUsePending || useType!=32 || !useConfirmed || !cureRefreshSent || Paperdoll?.PlayerId!=playerId)return;
        if(!CureEquipmentReady){FailItemUse();return;}
        Equipment=Paperdoll.Equipment with {Mode=Equipment!.Mode};cureProfile=true;ReconcileCure();
    }
    private void ReconcileCure()
    {if(cureAppearance && cureProfile)CompleteItemUse();}
    private void BeginItemUseTransition()
    {
        if(!ItemUsePending)return;
        // A scroll's consumption and warp arrive independently, in either order.
        // Keep the exact pending identity through one server-controlled transition.
        if(useSent && useType==4 && !useTransitionStarted)
        {useTransitionStarted=true;useScene=SceneRevision+1;ItemUseStatus="Traveling…";useDeadline=NowMilliseconds+(long)WorldRequestTimeouts.Area.TotalMilliseconds;}
        else FailItemUse();
    }
    private void ReconcileTeleportUse()
    {
        if(ItemUsePending && useType==4 && useConfirmed && useTransitionStarted && !TransitionPending && Player is not null)
            CompleteItemUse();
    }
}
