using Endless.Apple.Protocol;
namespace Endless.Apple.iOS;

public sealed partial class GameHudView
{
    private TextItemView textItemView=null!;
    public event Action<ItemDescriptor,string>? TextItemRequested;
    private void SetupTextItem(string root)
    {textItemView=new(root,dialogs);AddSubview(textItemView);textItemView.Requested+=(item,text)=>TextItemRequested?.Invoke(item,text);}
    private void ShowTextItem(ItemDescriptor item,int effect)
    {
        if(CanUseItem is null)return;
        DismissChatKeyboard();StopControls();TransferOpened?.Invoke();CancelItemChoices();
        textItemView.Show(item,itemCatalog.Find(item.ItemId)?.Name??"item",effect,CanUseItem);BringSubviewToFront(textItemView);
    }
}
