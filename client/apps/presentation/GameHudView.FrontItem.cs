using Endless.Apple.Protocol;
namespace Endless.Apple.iOS;

public sealed partial class GameHudView
{
    private WorldConfirmationView frontItemReview=null!;
    private WorldFrontItemUse? frontItemChoice;
    public Func<ItemDescriptor,WorldFrontItemUse?>? ChooseFrontItemUse {get;set;}
    public Func<WorldFrontItemUse,bool>? CanUseFrontItem {get;set;}
    public event Action<WorldFrontItemUse>? FrontItemUseRequested;
    public event Action<WorldFrontItemUse>? FrontItemUseDismissed;
    private void SetupFrontItemUse()=>AddSubview(frontItemReview=new(worldChoiceWood,worldChoiceButton,"front-item-use"));
    private void HideFrontItemUse(){frontItemReview?.Hide();var choice=frontItemChoice;frontItemChoice=null;if(choice is not null)FrontItemUseDismissed?.Invoke(choice);}
    private void UpdateFrontItemUse()
    {if(frontItemChoice is {} choice && CanUseFrontItem?.Invoke(choice)!=true)HideFrontItemUse();}
    private void ShowFrontItemUse(ItemDescriptor item)
    {
        if(CanUseItem?.Invoke(item)!=true)return;
        DismissChatKeyboard();StopControls();TransferOpened?.Invoke();CancelItemChoices();
        if(ChooseFrontItemUse?.Invoke(item) is not {} choice)return;frontItemChoice=choice;
        var name=itemCatalog.Find(item.ItemId)?.Name??"item";
        frontItemReview.Show("Use item",$"Use one {name} on {choice.Name}?","Use",()=>
        {
            frontItemChoice=null;
            if(CanUseFrontItem?.Invoke(choice)==true)FrontItemUseRequested?.Invoke(choice);
            else {FrontItemUseDismissed?.Invoke(choice);UpdateWorldMessage("Player or item changed. Choose again.");}
        },()=>{frontItemChoice=null;FrontItemUseDismissed?.Invoke(choice);});BringSubviewToFront(frontItemReview);
    }
}
