using UIKit;
namespace Endless.Apple.iOS;

public sealed partial class GameHudView
{
    private readonly HudModalCoordinator modals=new();
    private void PrepareModal()
    {
#if MACCATALYST
        ClearDesktopBagTip();
        if(PaperdollOpen)ClosePaperdoll();
#endif
        DismissChatKeyboard();DismissPlayerOptions();StopControls();TransferOpened?.Invoke();
    }
    private void ShowModal(UIView view,Action show)=>modals.Open(view,PrepareModal,show);
    private void SetupModals()
    {
        const HudModalBehavior choice=HudModalBehavior.CancelChoice,scene=HudModalBehavior.SceneLock,block=HudModalBehavior.BlocksInvitation;
        modals.Register(auctionView,choice|scene|block,auctionView.Hide,auctionView.Hide);
        modals.Register(auctionReview,choice|scene|block,auctionReview.Hide,auctionReview.Hide);
        modals.Register(moreMenu,choice|scene|block,moreMenu.Hide);
#if !MACCATALYST
        modals.Register(appInformation,choice|scene|block,appInformation.Hide,appInformation.Hide);
#endif
        // Preserve cancellation order: drafts/reviews close before a replacement opens.
        modals.Register(luckyCharmView,choice,()=>{if(!luckyCharmView.Hidden)LuckyCharmClosed?.Invoke();luckyCharmView.Hide();});
        modals.Register(quantityView,choice|block,quantityView.Hide);
        modals.Register(lockerView,choice|scene,lockerView.CancelDrag);
        modals.Register(bankView,choice|scene,bankView.CancelChoice);
        modals.Register(tradeView,choice|scene,tradeView.CancelReview);
        modals.Register(classResetView,choice|block,classResetView.Hide);
        modals.Register(textItemView,choice|block,textItemView.Hide);
        modals.Register(boardView,choice|scene|block,boardView.CancelComposition);
        modals.Register(lookupView,choice|block,lookupView.Hide);
        modals.Register(serverInformation,choice|scene|block,HideInformationUnlessSceneWarning,HideInformationUnlessSceneWarning);
        modals.Register(documentView,choice|block,documentView.Hide);
        modals.Register(documentReview,choice|block,documentReview.Hide);
        modals.Register(partyControlReview,choice|block,partyControlReview.Hide);
        modals.Register(partyInvitationView,choice,()=>{partyInvitationView.Hide();visiblePartyInvitation=null;});
        modals.Register(worldConfirmation,scene|block,close:()=>UpdateQuestExit(null));
        modals.Register(questClasses,scene,close:questClasses.Hide);
        modals.Register(playerSkillTargets,scene,close:playerSkillTargets.Hide);
        modals.Register(npcSkillTargets,scene,close:npcSkillTargets.Hide);
        modals.Register(skillTrainerView,scene|block);
        modals.Register(chestView,scene);
        modals.Register(questDialogue,scene);
        modals.Register(shopView,scene);
        modals.Register(transportView,scene);
    }
}
