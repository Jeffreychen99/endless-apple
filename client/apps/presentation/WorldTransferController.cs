using Endless.Apple.Protocol;
using Endless.Apple.World;
namespace Endless.Apple.iOS;

/// <summary>Exchange-panel bindings and immediate refresh; state retains transaction ownership.</summary>
internal sealed class WorldTransferController
{
    private readonly RechargedWorldState state;
    private readonly GameHudView hud;
    private readonly Func<WorldSkillOffer,string?> skillRequirement;
    private readonly Func<WorldSkillOffer,bool> canLearnSkill;
    internal WorldTransferController(RechargedWorldState state,GameHudView hud,NpcCatalog npcCatalog,Func<WorldSkillOffer,string?> skillRequirement)
    {
        this.state=state;
        this.hud=hud;
        this.skillRequirement=skillRequirement;
        canLearnSkill=state.CanLearnSkill;
#if MACCATALYST
        hud.CanTransferBankGold=state.CanTransferBankGold;
        hud.BankGoldTransferRequested+=(taking,amount)=>
        {
            state.RequestBankGoldTransfer(taking,amount);
            UpdateBank();
        };
        hud.CanUpgradeBankLocker=state.CanUpgradeBankLocker;
        hud.BankLockerUpgradeRequested+=(listing,slots)=>
        {
            state.RequestBankLockerUpgrade(listing,slots);
            UpdateBank();
        };
#endif
        hud.BankViewRequested=()=>{var accepted=state.RequestLockerView();Update();return accepted;};
        hud.PlayerTradeRequested+=id=>
        {
            state.RequestTrade(id);
            Update();
        };
        hud.TradeInvitationAccepted+=id=>
        {
            state.AcceptTradeInvitation(id);
            Update();
        };
        hud.TradeCanceled+=()=>
        {
            state.CancelTrade();
            Update();
        };
        hud.TradeClosed+=()=>
        {
            state.DismissTradeStatus();
            Update();
        };
#if MACCATALYST
        hud.CanOfferDesktopTrade=state.CanOfferTrade;
        hud.GroundDropRestricted=()=>state.GroundDropsBlocked;
#endif
        hud.TradeOfferRequested+=(item,amount)=>
        {
            state.RequestTradeOffer(item,amount);
            Update();
        };
        hud.TradeOfferRemoved+=item=>
        {
            state.RequestTradeRemoval(item);
            Update();
        };
        hud.TradeAgreementRequested+=(stage,revision)=>
        {
            state.RequestTradeAgreement(stage,revision);
            Update();
        };
        hud.DiscardRequested+=(item,amount)=>{state.RequestDiscard(item,amount);Update();};
        hud.DropRequested+=(item,amount)=>
        {
            state.RequestDrop(item,amount);
            Update();
        };
        hud.SkillTrainerClosed+=()=>
        {
            state.DismissSkillTrainer();
            Update();
        };
        hud.SkillLearningRequested+=offer=>
        {
            if(!state.RequestLearnSkill(offer))hud.UpdateWorldMessage("Cannot learn this skill right now.");
            Update();
        };
#if MACCATALYST
        hud.ConfigureDesktopSkillRemoval(()=>state.Skills,state.CanForgetSkill,skill=>
        {
            if(!state.RequestForgetSkill(skill))hud.UpdateWorldMessage("Cannot forget this skill right now.");
            Update();
        });
#endif
        hud.QuestExitDismissed+=()=>state.DismissQuestExit();
        hud.QuestExitConfirmed+=choice=>
        {
            if(!state.ConfirmQuestExit(choice))hud.UpdateWorldMessage("Quest exit is no longer available.");
            Update();
        };
        hud.CanDeleteBoardPost=state.CanDeleteBoardPost;
        hud.BoardDeleteRequested+=(board,entry)=>
        {
            if(!state.RequestBoardDelete(board,entry))hud.UpdateWorldMessage("Notice changed or unavailable. Open the board again.");
            Update();
        };
        hud.CanWriteBoard=()=>state.CanWriteBoard;
        hud.BoardWriteRequested+=(board,draft)=>
        {
            if(!state.RequestBoardWrite(board,draft))hud.UpdateWorldMessage("Board changed or unavailable. Open it again.");
            Update();
        };
        hud.BoardClosed+=()=>
        {
            state.DismissBoard();
            Update();
        };
        hud.BoardPostRequested+=id=>
        {
            state.RequestBoardPost(id);
            Update();
        };
        hud.CanTransferChest=state.CanTransferChest;
        hud.ChestClosed+=()=>
        {
            state.DismissChest();
            Update();
        };
        hud.ChestTransferRequested+=(item,amount,take)=>
        {
            state.RequestChestTransfer(item,amount,take);
            Update();
        };
#if MACCATALYST
        state.IsCollectibleNpc=npcCatalog.IsCollectibleNpc;

        state.NpcDeskType=npcCatalog.DeskKind;
#endif
        state.IsWeddingPriest=npcCatalog.IsWeddingPriest;
        state.BossType=npcCatalog.BossType;
        state.IsMarriageLawyer=npcCatalog.IsMarriageLawyer;
        state.IsInnkeeper=npcCatalog.IsInnkeeper;
        state.IsBarber=npcCatalog.CanCutHair;
#if MACCATALYST
        state.CanVisitGuildMaster=npcCatalog.CanVisitGuildMaster;
#endif
        state.CanBank=npcCatalog.CanBank;hud.CanTransferBank=state.CanTransferBank;
        hud.BankClosed+=state.DismissBank;
        hud.BankTransferRequested+=(withdraw,amount)=>
        {
            state.RequestBankTransfer(withdraw,amount);
            UpdateBank();
        };
        hud.CanTransferLocker=state.CanTransferLocker;
        hud.LockerClosed+=()=>
        {
            state.DismissLocker();
            Update();
        };
        hud.LockerTransferRequested+=(item,amount,withdraw)=>
        {
            if(withdraw)state.RequestLockerWithdraw(item,amount);
            else state.RequestLockerDeposit(item,amount);
            Update();
        };
        hud.ShopTradeRequested+=(buy,item,amount)=>
        {
            state.RequestShopTrade(buy,item,amount);
            UpdateShop();
        };
        hud.CanRequestPlayerTrade=state.CanRequestTrade;hud.CanAcceptPlayerTrade=state.CanAcceptTradeInvitation;
        hud.CanDropItem=state.CanDrop;hud.CanDiscardItem=state.CanDiscard;
        hud.ShopDismissed+=state.DismissShop;
        hud.ShopCraftRequested+=index=>
        {
            state.RequestShopCraft(index);
            UpdateShop();
        };
        hud.TransportDismissed+=state.DismissTransport;
        hud.TravelRequested+=(listing,index)=>
        {
            state.RequestTravel(listing,index);
            UpdateTransport();
        };
    }
    internal void UpdateShop()=>hud.UpdateShop(state.Shop,state.Inventory,state.ShopStatus,state.ShopPending);
    internal void UpdateBank()=>hud.UpdateBank(state.Bank,state.BankVisible?state.BankCash:null,state.BankPending,state.BankStatus,state.BankVisible
#if MACCATALYST
        ,state.BankVisible?state.BankGold:null
#endif
    );
    internal void UpdateTransport()=>hud.UpdateTransport(state.Transport,state.TransportIssue,state.TransportPending,state.Inventory);
    internal void UpdateListings()
    {
        UpdateShop();
        UpdateTransport();
        UpdateBank();
    }
    internal void Update()
    {
        hud.UpdateSkillTrainer(state.SkillTrainer,state.Inventory,state.SkillTrainerStatus,state.SkillTrainerPending,state.SkillTrainerVisible,canLearnSkill,skillRequirement,state.SkillLearningResultRevision,state.SkillLearningPending,state.SkillLearningSucceeded);
        hud.UpdateQuestExit(state.QuestExit);
        hud.UpdateBoard(state.Board,state.BoardPost,state.BoardStatus??state.BoardWriteUnavailableReason,state.BoardPending,state.BoardVisible);
        hud.UpdateChest(state.Chest,state.Inventory,state.ChestPending,state.ChestStatus,state.ChestVisible,state.InventoryUnsupported,state.ChestInformation,state.ChestInformationIssue);
        hud.UpdateLocker(state.Locker,state.Inventory,state.OpenedLocker is not null,state.LockerTransactionPending || state.LockerOpeningPending,
            state.LockerStatus,state.LockerVisible,state.InventoryUnsupported);
        hud.UpdateTrade(state.Trade,state.Inventory,state.TradeStatus,state.TradePending,state.TradeUnconfirmed,state.TradeVisible,state.CanAgreeTrade);
        hud.UpdateDrop(state.DiscardStatus??state.DropStatus,state.DiscardPending||state.DropPending);
    }
}
