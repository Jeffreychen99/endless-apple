using Endless.Apple.Protocol;
namespace Endless.Apple.iOS;
public sealed partial class GameHudView
{
    private BankView bankView=null!;
    public event Action? BankClosed;
    public event Action<bool,int>? BankTransferRequested;
    public Func<bool,int,bool>? CanTransferBank {get;set;}
    private void ConfigureBank(string root)
    {
        bankView=new(root);AddSubview(bankView);
#if MACCATALYST
        bankView.CanTransferGold=(taking,amount)=>CanTransferBankGold?.Invoke(taking,amount)==true;
        bankView.GoldTransferRequested=(taking,amount)=>{StopControls();BankGoldTransferRequested?.Invoke(taking,amount);};
        bankView.CanUpgradeLocker=(offer,slots)=>CanUpgradeBankLocker?.Invoke(offer,slots)==true;
        bankView.UpgradeLockerRequested=(offer,slots,cost)=>ReviewBankLockerUpgrade(offer,slots,cost);
#endif
        bankView.Closed+=()=>BankClosed?.Invoke();
        bankView.TransferRequested+=(withdraw,amount)=>{StopControls();BankTransferRequested?.Invoke(withdraw,amount);};
    }
    public void UpdateBank(WorldBank? bank,int? cash,bool pending,string? status,bool visible,int? gold=null)
    {
        visible&=!sceneLocked;
        if(visible && bankView.Hidden){PrepareModal();CancelItemChoices();}
        bankView.Update(bank,cash,pending,status,visible,CanTransferBank,gold);
        if(visible)BringSubviewToFront(bankView);
    }
}
