using System.Text;
using System.Threading.Channels;

namespace Endless.Apple.Protocol;

public sealed partial class RechargedWorldState(int playerId, Func<int,bool>? canTalk = null, Func<int,bool>? canShop = null, Func<int,bool>? canEquipWeapon = null, Func<int,bool>? canTransport = null, Func<int,int?>? equipmentType = null, Func<int,int?>? itemEffectTarget = null, TimeProvider? timeProvider = null, Func<int,bool>? cursedEquipment = null)
{
    private readonly Dictionary<int,WorldActor> actors = new();
    private readonly Dictionary<int,WorldNpc> npcs = new();
    private readonly Dictionary<int,WorldGroundItem> groundItems = new();
    public IReadOnlyCollection<WorldGroundItem> GroundItems => groundItems.Values;
    public string? GroundItemIssue {get;private set;}
    public string? NpcStatusIssue {get;private set;}
    public IReadOnlyCollection<WorldNpc> Npcs => npcs.Values;
    public int SceneNpcAppearancePackets {get;private set;}
    public int SceneNpcAppearanceRecords {get;private set;}
    public int SceneNpcVisibilityUpdates {get;private set;}
    public int[] LastVisibleNpcIds {get;private set;} = [];
    public WorldAttributes? Attributes {get;private set;}
    public string? AttributeIssue {get;private set;}
    private enum CommandKind { JournalOffer, Channel, SpawnRegistration, Fishing, SignQuest, InstrumentNote, GroupSettings, Waypoint, LootBox, Jukebox, DungeonBoard, Bounty, CombatSlot, CharacterInquiry, PlayerReport, ClearContacts, SocialPanel, NpcDesk, CollectNpc, Wedding, Lawyer, Inn, OpenBarber, BuyHaircut, Ping, StatusPing, GuildRegister, GuildOpen, GuildLookup, GuildMembers, GuildApply, GuildApprove, GuildLeave, GuildTextRead, GuildTextSave, GuildAssignRank, GuildRemoveMember, GuildTransferOwner, GuildDeposit, GuildBanner, HeldMovementWake, SocialEdit, SwitchLoadout, LuckyCharm, Move, Attack, Inspect, InspectCompletedQuests, Face, Pickup, Talk, QuestReply, Journal, ShopOpen, ShopTrade, ShopCraft, QuestSelect, QuestAbandon, ItemUse, Transport, Travel, Posture, LockerOpen, LockerView, LockerDeposit, LockerWithdraw, StatPoint, TradeRequest, TradeAccept, TradeOffer, TradeRemove, TradeAgree, TradeCancel, Drop, Discard, Chat, WhisperRefusal, Skills, QuestHistory, GlobalChat, ChestOpen, ChestDeposit, ChestTake, QuestObject, QuestExit, BoardOpen, BoardPost, BoardWrite, BoardDelete, SkillTrainerOpen, SkillLearn, SkillForget, PartyAccept, PartyControl, OnlinePlayers, CollectResource, SkillUse, Emote, BankOpen, BankTransfer, BankLockerUpgrade, QuestClass, ItemLookup, AuctionOpen, AuctionBrowse, AuctionBuy, AuctionOwn, AuctionSell, GiftBrowse, GiftClaim, WorldRefresh }
    public Func<int,WorldTransportPayment?>? TransportPayment {get;set;}
    public WorldTransport? Transport {get;private set;}
    public string? TransportIssue {get;private set;}
    private int? transportNpc;
    private bool travelQueued;
    private long transportDeadline;
    public bool TransportPending => transportDeadline>0;
    public void DismissTransport()
    {
        // A sent trip remains pending until transition or timeout.
        Transport=null;TransportIssue=null;
        if(!travelQueued){transportNpc=null;transportDeadline=0;}
    }

    public bool RequestTravel(WorldTransport listing,int index)
    {
        if(InventoryTransferBusy || !Entered || CutsceneInputLocked || TransitionPending || MovePending || travelQueued || InventoryUnsupported || !ReferenceEquals(Transport,listing)
            || !listing.CanSelect(index,Inventory)
            || transportNpc is not {} id || !npcs.TryGetValue(id,out var npc) || npc.DiedMilliseconds is not null)return false;
        if(!moves.Writer.TryWrite(new(CommandKind.Travel,index,Generation:SceneRevision)))return false;
        travelQueued=true;transportDeadline=NowMilliseconds+10000;TransportIssue="Boarding…";CancelMovementIntent();return true;
    }
    public bool RequestTransport(int id)
    {
        if(!WorldNpc.IsAddressableInstance(id,worldWireVersion))return false;
        if(InventoryTransferBusy || !Entered || CutsceneInputLocked || TransitionPending || MovePending || EquipmentPending || ItemUsePending || travelQueued || !npcs.TryGetValue(id,out var npc)
            || npc.DiedMilliseconds is not null || canTransport?.Invoke(npc.DefinitionId)!=true)return false;
        if(!moves.Writer.TryWrite(new(CommandKind.Transport,id,Generation:SceneRevision)))return false;
        Transport=null;TransportIssue="Loading destinations…";transportDeadline=NowMilliseconds+10000;transportNpc=id;travelQueued=false;CancelMovementIntent();return true;
    }
    private readonly record struct WorldCommand(CommandKind Kind,int Value,WorldQuestDialog? Dialogue=null,int Generation=0,ItemDescriptor? Item=null,int Amount=0,WorldChatSubmission? Chat=null,long ChatId=0,int IntentGeneration=-1,long Expires=0,bool AllowGhosting=false,long TraceId=0,WorldPlayerReport? Report=null);
    // Retain the old effective capacity (one prefetched command + one queued)
    // without consuming input before fair scheduling selects it. Generation
    // checks still reserve at most one current unsent movement command.
    private readonly Channel<WorldCommand> moves = Channel.CreateBounded<WorldCommand>(2);
    public WorldShop? Shop {get;private set;}
    public string? ShopReplyIssue {get;private set;}
    public string? ShopStatus {get;private set;}
    public bool ShopPending {get;private set;}
    private int? shopNpc;
    private int shopGeneration;
    private long shopDeadline;
    private bool shopOpenInFlight,shopTradeInFlight;
    public bool RequestShop(int npcId)
    {
        if(!WorldNpc.IsAddressableInstance(npcId,worldWireVersion))return false;
        if(InventoryTransferBusy || EquipmentPending || ItemUsePending || !Entered || CutsceneInputLocked || TransitionPending || shopOpenInFlight || shopTradeInFlight || shopNpc is not null || dialogueNpc is not null || talkQueued
            || !npcs.TryGetValue(npcId,out var npc) || npc.DiedMilliseconds is not null
            || canShop?.Invoke(npc.DefinitionId)!=true)return false;
        if(!moves.Writer.TryWrite(new(CommandKind.ShopOpen,npcId,Generation:shopGeneration)))return false;
        shopNpc=npcId;ShopReplyIssue=null;ShopStatus="Opening shop…";return true;
    }
    public bool RequestShopTrade(bool buy,ItemDescriptor item,int amount)
    {
        if(InventoryTransferBusy || !Entered || CutsceneInputLocked || TransitionPending || EquipmentPending || ItemUsePending || ShopPending || shopTradeInFlight || !CanTrade(buy,item,amount))return false;
        if(!moves.Writer.TryWrite(new(CommandKind.ShopTrade,buy?1:0,Generation:shopGeneration,Item:item,Amount:amount)))return false;
        ShopPending=true;ShopStatus=buy?"Buying…":"Selling…";return true;
    }
    private ShopCraftTransaction? shopCraft;
    public bool RequestShopCraft(int recipeIndex)
    {
        if(InventoryTransferBusy || !Entered || CutsceneInputLocked || TransitionPending || EquipmentPending || ItemUsePending || ShopPending || shopTradeInFlight || !CanCraft(recipeIndex))return false;
        if(!moves.Writer.TryWrite(new(CommandKind.ShopCraft,recipeIndex,Generation:shopGeneration)))return false;
        ShopPending=true;ShopStatus="Crafting…";return true;
    }
    private bool CanCraft(int index) => Shop is {} shop && index>=0 && index<shop.Recipes.Count && index<=252
        && Inventory is {} inventory && !InventoryUnsupported && ShopCraftTransaction.CanAfford(shop.Recipes[index],inventory);
    private void ReconcileCraft()
    {
        if(shopCraft is null || Inventory is null || InventoryUnsupported || !shopCraft.IsReconciled(Inventory))return;
        shopCraft=null;shopTradeInFlight=false;ShopPending=false;shopDeadline=0;
        if(shopNpc is not null)ShopStatus="Craft complete.";
        if(QuestJournal is not null)journalRefreshDue=NowMilliseconds+300;
            if(QuestHistory is not null)QuestHistoryStatus="Refresh for recent completions.";
    }
    public Func<int,int>? GeneralSellPrice {get;set;}
    private bool CanTrade(bool buy,ItemDescriptor item,int amount)
    {
        if(Shop is not {} shop || InventoryUnsupported || Inventory is null || amount<=0)return false;
        var offer=buy?shop.Items.FirstOrDefault(x=>x.ItemId==item.ItemId):shop.SellOffer(item.ItemId,GeneralSellPrice);
        if(offer is null || item.ItemId<=1)return false;
        if(buy)
        {
            if(offer.BuyPrice<=0 || (offer.Limit>0 && amount>offer.Limit)
                || (long)offer.BuyPrice*amount>Inventory.Entries.Where(e=>e.ItemId==1).Sum(e=>(long)e.Amount))return false;
            // Merchant purchase descriptors are plain; never purchase a fabricated variant.
            if(item!=ItemDescriptor.Parse([..EoWire.Number(item.ItemId,2),1,1,1,1,1,1,1,1]))return false;
        }
        else if(offer.SellPrice<=0 || !Inventory.Entries.Any(e=>e.Descriptor==item && e.Amount>=amount))return false;
        return true;
    }
    private static IEnumerable<int> ShopFieldLengths(ReadOnlySpan<byte> bytes)
    {
        var result=new List<int>();var length=0;
        foreach(var b in bytes){if(b==255){result.Add(length);length=0;}else length++;}result.Add(length);return result;
    }
    public void DismissShop()
    {
        shopGeneration++;ShopPending=false;shopNpc=null;Shop=null;ShopStatus=null;
        if(!shopOpenInFlight && !shopTradeInFlight)shopDeadline=0;
    }
    public int? LastQuestStateUpdate {get;private set;}
    public WorldQuestJournal? QuestJournal {get;private set;}
    public string? QuestJournalStatus {get;private set;}
    public WorldExperience? Experience {get;private set;}
    public WorldItemAward? LastItemAward {get;private set;}
    private bool journalRequested;
    public bool QuestJournalPending=>journalRequested;
    private long journalDeadline;
    private long journalRefreshDue;
    public int? PendingAbandonQuestId {get;private set;}
    private long abandonDeadline;
    private bool abandonSent;
    public bool RequestAbandonQuest(int questId,int stateId)
    {
        if(!Entered || CutsceneInputLocked || TransitionPending || journalRequested || questJournalStale || PendingAbandonQuestId is not null
            || QuestJournal?.Entries.Any(q=>q.QuestId==questId && q.StateId==stateId)!=true)return false;
        if(!moves.Writer.TryWrite(new(CommandKind.QuestAbandon,questId,Generation:SceneRevision,Amount:stateId)))return false;
        PendingAbandonQuestId=questId;abandonSent=false;QuestJournalStatus="Abandoning quest…";return true;
    }
    public bool RequestJournal()
    {
        if(!Entered || CutsceneInputLocked || TransitionPending || journalRequested)return false;
        journalRequested=true;QuestJournalStatus="Loading quests…";
        if(moves.Writer.TryWrite(new(CommandKind.Journal,0)))return true;
        journalRequested=false;QuestJournalStatus="Try opening Quests again.";return false;
    }
    public string? DialogueStatus {get;private set;}
    public string? DialogueNotice {get;private set;}
    // Sanitized outcome only: never retain raw dialogue packets or server tokens.
    public string? DialogueReplyIssue {get;private set;}
    public string? DialogueParseFailure {get;private set;}
    public (byte Action,int Length)? UnsupportedResourceUpdate {get;private set;}
    // Bounded world-only numeric movement notice; never authentication/chat data.
    public (int Action,int[] Fields)? UnhandledMovementNotice {get;private set;}
    public RechargedServerNotice? ServerInformation {get;private set;}
    public int ServerInformationScene {get;private set;}
    public string? ServerInformationIssue {get;private set;}
    public string? ServerNotice {get;private set;}
    public int ServerNoticeRevision {get;private set;}
    public Func<int,int?>? QuestNpcLinkedQuest {get;set;}
    public Func<int,string?>? QuestName {get;set;}
    private int? dialogueLinkedQuest;
    private string? CompletedConversationFeedback()=>WorldConversationFeedback.CompletedQuest(dialogueLinkedQuest,QuestJournal,QuestHistory,QuestName);
    private void RefreshPendingConversationFeedback()
    {
        if(awaitingInitialDialogue && dialogueWaitingAt==0)
            DialogueStatus=CompletedConversationFeedback()??(quietDialogueOpening?null:dialogueWaitingText);
    }
    private int? dialogueNpc;
    // Identity of the dispatched conversation, independent of the visible NPC list.
    private int? dialogueNpcDefinition;
    private long dialogueDeadline;
    private long dialogueWaitingAt;
    private string? dialogueWaitingText;
    private bool awaitingInitialDialogue;
    private bool quietDialogueOpening;
    private bool InitialDialoguePending=>awaitingInitialDialogue && QuestDialogue is null && !replyQueued;
    private int dialogueNoticeRevision;
    private ConversationDiagnostic? conversationDiagnostic;
    public WorldConversationDiagnostic? LastConversationDiagnostic=>conversationDiagnostic?.Snapshot(NowMilliseconds);
    private void ObserveDiagnosticPacket(byte action,byte family,int length)
    {
        var now=NowMilliseconds;
        conversationDiagnostic?.Packet(action,family,length,now);
        dashDiagnostic?.Packet(action,family,length,now);
        skillsDiagnostic?.Packet(action,family,length,now);
    }
    public event Action<WorldConversationDiagnostic>? ConversationDiagnosticCompleted;
    private void FinishConversationDiagnostic(string outcome)
    {
        var now=NowMilliseconds;
        if(conversationDiagnostic?.Finish(outcome,now)==true)
            ConversationDiagnosticCompleted?.Invoke(conversationDiagnostic.Snapshot(now));
    }
    private int dialogueGeneration;
    private bool talkQueued, replyQueued;
    private bool CanRequestConversation(int definition,int questId) => canTalk?.Invoke(definition)!=false
        || canShop?.Invoke(definition)==true && questId>0 && QuestJournal?.Entries.Any(q=>q.QuestId==questId)==true;
    public bool RequestTalk(int npcId,int questId=0)
    {
        if(!WorldNpc.IsAddressableInstance(npcId,worldWireVersion))return false;
        if (InventoryTransferBusy || !Entered || CutsceneInputLocked || TransitionPending || ItemUsePending || shopNpc is not null
            || !npcs.TryGetValue(npcId,out var npc) || npc.DiedMilliseconds is not null
            || !CanRequestConversation(npc.DefinitionId,questId)) return false;
        if(dialogueNpc is not null || talkQueued)
        {
            if(!InitialDialoguePending || dialogueNpc==npcId)return false;
            DismissDialogue();
        }
        DialogueNotice=null;DialogueReplyIssue=null;DialogueParseFailure=null;talkQueued=true;
        conversationDiagnostic=new(CurrentMapId,npc.Id,npc.DefinitionId,questId,NowMilliseconds);
        dialogueLinkedQuest=questId>0?questId:QuestNpcLinkedQuest?.Invoke(npc.DefinitionId);
        if (moves.Writer.TryWrite(new(CommandKind.Talk,npcId,Generation:dialogueGeneration,Amount:questId)))
        {
            // The opening is sent first and never waits for this independent read.
            if(dialogueLinkedQuest is not null && QuestHistory is null)RequestQuestHistory();
            return true;
        }
        talkQueued=false;FinishConversationDiagnostic("queue-rejected");return false;
    }
    public bool RequestQuestSelection(int questId)
    {
        if(InventoryTransferBusy || QuestDialogue is not {} dialog || dialogueNpc is null || replyQueued || TransitionPending
            || !dialog.Titles.Any(t=>t.Id==questId) || dialog.QuestId==questId)return false;
        replyQueued=true;
        if(moves.Writer.TryWrite(new(CommandKind.QuestSelect,questId,dialog,dialogueGeneration)))return true;
        replyQueued=false;return false;
    }
    public bool RequestQuestReply(int? choice)
    {
        if (QuestDialogue is not {} dialog || TransitionPending || replyQueued
            || (choice is not null && !dialog.Choices.Any(c=>c.Id==choice))) return false;
        replyQueued=true;
        if (moves.Writer.TryWrite(new(CommandKind.QuestReply,choice??-1,dialog,dialogueGeneration))) return true;
        replyQueued=false;return false;
    }
    public void DismissDialogue()
    {
        FinishConversationDiagnostic("dismissed");
        dialogueGeneration++;talkQueued=false;replyQueued=false;
        QuestClassOffer=null;questClassContext=null;questClassProfileDeadline=0;
        QuestDialogue=null;dialogueNpc=null;dialogueNpcDefinition=null;dialogueLinkedQuest=null;dialogueDeadline=dialogueWaitingAt=0;dialogueWaitingText=null;DialogueStatus=null;awaitingInitialDialogue=false;
    }
    private void BeginDialogueWait(string message,bool quiet=false)
    {
        var now=NowMilliseconds;
        awaitingInitialDialogue=true;quietDialogueOpening=quiet;DialogueStatus=null;dialogueWaitingText=message;
        dialogueWaitingAt=now+250;dialogueDeadline=now+WorldRequestTimeouts.DialogueMilliseconds;
    }
    public WorldTradeState Trade {get;} = new(playerId);
    public bool TradeUnsupported {get;private set;}
    public WorldPaperdoll? Paperdoll {get;private set;}
    public int? UnsupportedPaperdollLength {get;private set;}
    private long nextInspection;
    public Dictionary<(byte Action,byte Family),int> PacketCounts { get; } = new();
    public WorldDoors Doors { get; } = new();
    private long nextDoorRequest;
    private (int X,int Y,int Direction,long Until)? pendingDoorStep;
    public WorldInventory? Inventory { get; private set; }
    public WorldEquipment? Equipment { get; private set; }
    public int? UnsupportedEquipmentLength { get; private set; }
    private bool inventoryMutationUnconfirmed,inventoryBaselineInvalid;
    // A complete bag can repair an unsupported snapshot/delta, but cannot prove
    // an ambiguous item's effects, equipment state or transaction completion.
    public bool InventoryUnsupported {get=>inventoryMutationUnconfirmed || inventoryBaselineInvalid;private set=>inventoryMutationUnconfirmed=value;}
    public bool MovePending { get; private set; }
    private (int X,int Y)? pendingMoveDestination;
    // Presentation only. Player coordinates remain authoritative until the reply.
    public (int X,int Y)? PendingMoveDestination => MovePending && !TransitionPending ? pendingMoveDestination : null;
    public RechargedMapTransition? PendingTransition { get; private set; }
    private bool awaitingMapPlayer;
    public bool TransitionPending => PendingTransition != null || awaitingMapPlayer;
    public int CurrentMapId { get; private set; }
    public int SceneRevision { get; private set; }
    private int? requestedDirection;
    private long lastAttack;
    public WorldHarvest Harvest {get;} = new();
    public Dictionary<int,int> ResourceAmounts {get;} = new();
    // Completed socket writes, not queued inputs or server-confirmed hits.
    public long AttackPacketsSent {get;private set;}
    // Keep display amounts separate from depletion proved by resource deltas.
    private readonly HashSet<int> depletedResources = new();
    public bool ResourceDepleted(int id) => depletedResources.Contains(id);
    public bool CanAttemptResource(int id) => !ResourceDepleted(id);
    public int? ResourceAmount(int id)=>ResourceAmounts.TryGetValue(id,out var amount)?amount:null;
    public (int MapId,int Records,bool Applied)? LastResourceSnapshot {get;private set;}
    public event Action<WorldResourceReceipt>? ResourceReceived;
    public WorldHarvestReward? ConfirmedHarvest {get;private set;}
    private static IReadOnlyList<CombatHit> RecentHits(IReadOnlyList<CombatHit> hits,int damage,long now,bool displayZero=false,int? npcSourceId=null) =>
        hits.Where(h=>now-h.StartedMilliseconds<1200).TakeLast(7)
            .Append(new CombatHit(damage,now,false){DisplayZero=displayZero,NpcSourceId=npcSourceId}).ToArray();

    public WorldActionLatency? ActionLatency {get;set;}
    public WorldTrafficMeter? TrafficMeter {get;set;}
    public WorldPipelineTimings? PipelineTimings {get;set;}
    public Func<WorldActor,string?>? AttackRestriction {get;set;}
    public string? AttackStatus {get;private set;}
    public bool RequestAttack(bool interaction=false)
    {
        AttackStatus=null;
        if(Player?.Fishing is not null)return RequestFishingReel();
        if(HumanVerificationRequired || CombatTransferBusy || PosturePending || Player is not {Hp:>0,Sitting:false,Downed:false} player || EquipmentPending || ItemUsePending
            || !Entered || CutsceneInputLocked || TransitionPending)return false;
        AttackStatus=AttackRestriction?.Invoke(player);
        if(AttackStatus is not null)return false;
        if(MovePending)return !interaction && BufferAttackUntilMovement();
        return QueueAttack(new(CommandKind.Attack,0,Generation:interaction?movementGeneration:-1,IntentGeneration:movementGeneration));
    }
    public bool RequestFace(int direction,bool interaction=false) => !CombatTransferBusy && Entered && !ItemUsePending && !CutsceneInputLocked && !TransitionPending && !MovePending && direction is >=0 and <=3 && moves.Writer.TryWrite(new(CommandKind.Face,direction,Generation:interaction?movementGeneration:-1));
    private int movementGeneration;
    private int? queuedMovementGeneration;
    public void CancelMovementIntent()=>CancelMovementIntentCore(preserveGhosting:false);
    private void CancelMovementIntentCore(bool preserveGhosting,bool preserveFacing=false)
    {heldMovement=null;if(!preserveFacing)CancelManualFacing();if(!preserveGhosting)playerGhosting.Clear();if(bufferedAttack is {} buffered)ActionLatency?.Cancel(buffered.TraceId);bufferedAttack=null;frontItemConsent=null;CancelUnsentSkillUse();movementGeneration++;queuedMovementGeneration=null;pendingDoorStep=null;}
    public bool RequestMove(int direction)=>QueueMovement(direction,allowGhosting:false);
    private bool QueueMovement(int direction,bool allowGhosting)
    {
        if(!CanRequestMovement || direction is <0 or >3)return false;
        CancelManualFacing();
        queuedMovementGeneration=movementGeneration;
        var trace=ActionLatency?.Begin(WorldTimedAction.Movement,SceneRevision,NowMilliseconds)??0;
        if(moves.Writer.TryWrite(new(CommandKind.Move,direction,Generation:movementGeneration,AllowGhosting:allowGhosting,TraceId:trace)))return true;
        ActionLatency?.Cancel(trace);
        queuedMovementGeneration=null;return false;
    }
    public bool RequestPaperdoll(int id) => Entered && !CutsceneInputLocked && !TransitionPending && id>0 && actors.ContainsKey(id) && moves.Writer.TryWrite(new(CommandKind.Inspect,id));
    public int? PendingPickup {get;private set;}
    public string? PickupStatus {get;private set;}
    public WorldItemPickup? ConfirmedPickup {get;private set;}
    public bool RequestPickup(int id) => !InventoryTransferBusy && GroundItemIssue is null && !EquipmentPending && !ItemUsePending && Entered && !CutsceneInputLocked && !TransitionPending && !MovePending && PendingPickup is null
        && !InventoryUnsupported && Inventory is not null && groundItems.TryGetValue(id,out var item) && Player is {} player
        && Math.Abs(player.X-item.X)+Math.Abs(player.Y-item.Y)<=1
        && moves.Writer.TryWrite(new(CommandKind.Pickup,id));
    public bool Entered { get; private set; }
    public IReadOnlyCollection<WorldActor> Actors => actors.Values;
    private WorldActor? transitionPlayer;
    public WorldActor? DisplayPlayer => PredictedDisplayPlayer ?? (TransitionPending?transitionPlayer:null);
    public WorldActor? Player => actors.GetValueOrDefault(playerId);
    public bool IsOccupied(int x,int y)
    {
        foreach(var actor in actors.Values)
            if(actor.Id!=playerId && actor.X==x && actor.Y==y)return true;
        foreach(var npc in npcs.Values)
            if(npc.DiedMilliseconds is null && npc.X==x && npc.Y==y)return true;
        return false;
    }
    public WorldGroundItem? GroundItemAt(int x,int y)
    {
        foreach(var item in groundItems.Values)
            if(item.X==x && item.Y==y)return item;
        return null;
    }
    public string? NpcCombatIssue {get;private set;}
    private long nextCombatRecovery;
    internal bool PurgeDeadNpcs(long? milliseconds=null)
    {
        var now=milliseconds ?? NowMilliseconds;
        List<int>? expired=null;
        foreach(var npc in npcs.Values)
            if(npc.DiedMilliseconds is {} died && now>=npc.DeathDeadline(died))(expired??=[]).Add(npc.Id);
        if(expired is null)return false;
        foreach(var id in expired)RemoveNpc(id);
        return true;
    }

    // Packet order evidence only. A vitals snapshot is authoritative and
    // never adds a second combat hit or changes the original damage value.
    private CombatHit? precedingNpcHit;
    public CombatHit? NpcHitBeforeVitals {get;private set;}
    public bool Apply(ReadOnlySpan<byte> packet)
    {
        var prior=Player;var pendingMove=MovePending;
        var preceding=precedingNpcHit;
        precedingNpcHit=NpcHitBeforeVitals=null;
        var applied=ApplyPacket(packet);
        if(applied && prior is not null && Player is {} after && after.Hp<prior.Hp)
        {
            if(packet is [35,220,..] && after.Hits.Count>0 && after.Hits[^1] is {NpcSourceId:not null} hit
                && hit.Damage==prior.Hp-after.Hp)
                precedingNpcHit=hit;
            else if(packet is [21,232,..] && preceding is not null && prior.Hits.Count>0
                && ReferenceEquals(prior.Hits[^1],preceding))
                NpcHitBeforeVitals=preceding;
        }
        ActionLatency?.CancelOtherScenes(SceneRevision);
        if(applied && pendingMove && !MovePending && prior is not null && Player is {} arrived && (prior.X!=arrived.X || prior.Y!=arrived.Y))
            ActionLatency?.Confirm(WorldTimedAction.Movement,SceneRevision,NowMilliseconds);
        ReconcileGhostingHold();
        if(Player is {} current)
        {
            if(prior is {Hp:<=0} && current.Hp>0){current=current with {HealthPercent=null};actors[playerId]=current;}
            if(!current.Dead && prior?.Dead==true)
                actors[playerId]=current with {DeathStartedMilliseconds=null};
            else if(current.Dead && (current.DeathStartedMilliseconds is null || current.AttackStartedMilliseconds is not null
                || current.CastStartedMilliseconds is not null || current.Emote is not null || current.Speech is not null))
            {
                var started=prior?.Dead==true?prior.DeathStartedMilliseconds:null;
                actors[playerId]=current with {DeathStartedMilliseconds=started??NowMilliseconds,
                    AttackStartedMilliseconds=null,CastStartedMilliseconds=null,Emote=null,Speech=null};
            }
        }
        if(PredictLocalMovement && predictedSteps.Count>0 && Player is {} local && (local.Downed || local.Hp<=0 || local.Sitting))
        {ClearPredictedMovement();MovementCorrectionRevision++;CancelMovementIntent();}
        return applied;
    }

    // One reader owns encoding transitions and all writes, including keepalive replies.
}
