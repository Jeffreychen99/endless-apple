using Endless.Apple.Protocol;
namespace Endless.Apple.iOS;

public sealed partial class GameHudView
{
    private ClassResetView classResetView=null!;
    private int? ownClass;
    public Func<ItemDescriptor,int,bool>? CanResetClass {get;set;}
    public event Action<ItemDescriptor,int>? ClassResetRequested;
    private void SetupClassReset(string root)
    {classResetView=new(root);AddSubview(classResetView);classResetView.Requested+=(item,id)=>ClassResetRequested?.Invoke(item,id);}
    public void UpdateClassReset(int? classId)
    {ownClass=classId;classResetView.Update(currentInventory,itemUsePending,classId);}
    private void ShowClassReset(ItemDescriptor item)
    {
        if(CanResetClass is null || ownClass is null)return;
        DismissChatKeyboard();StopControls();TransferOpened?.Invoke();quantityView.Hide();
        classResetView.Show(item,itemCatalog.Find(item.ItemId)?.Name??"class reset item",ownClass,CanResetClass);BringSubviewToFront(classResetView);
    }
}
