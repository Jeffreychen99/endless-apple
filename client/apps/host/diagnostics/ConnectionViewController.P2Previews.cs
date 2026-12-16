#if DEBUG
using Endless.Apple.Protocol;
using Foundation;
namespace Endless.Apple.iOS;
public sealed partial class ConnectionViewController
{
    private static void ConfigureP2Preview(GameHudView hud)
    {
        if(NSProcessInfo.ProcessInfo.Arguments.Contains("--bank-preview"))
        {
            var bank=new WorldBank(500){Context=1234};var cash=1000;var visible=true;string? status=null;
            int? gold=null;
            void Show()=>hud.UpdateBank(bank,cash,false,status,visible,gold);
            hud.CanTransferBank=(taking,n)=>n>0 && (taking?n<=bank.Balance:n<=cash);
            hud.BankTransferRequested+=(taking,n)=>{cash+=taking?n:-n;bank=bank with {Balance=bank.Balance+(taking?-n:n)};status=taking?"Withdrawal confirmed.":"Deposit confirmed.";Show();};
            hud.BankClosed+=()=>{visible=false;Show();};Show();
#if MACCATALYST
            if(NSProcessInfo.ProcessInfo.Arguments.Contains("--bank-locker-proof"))
            {
                gold=14;
                bank=bank with {GoldBalance=40,LockerCapacityLevel=1,LockerUsedCapacity=128,LockerUsedSlots=8};
                hud.CanTransferBankGold=(taking,amount)=>amount>0 && amount<=(taking?bank.GoldBalance:gold);
                hud.CanUpgradeBankLocker=(offer,slots)=>ReferenceEquals(offer,bank) && offer.LockerUpgradeCost(slots)<=cash;
                hud.BankLockerUpgradeRequested+=(offer,slots)=>
                {
                    if(hud.CanUpgradeBankLocker(offer,slots))
                    {
                        cash-=offer.LockerUpgradeCost(slots)!.Value;
                        bank=offer with {LockerCapacityLevel=offer.LockerCapacityLevel+(slots?0:1),LockerSlotsLevel=offer.LockerSlotsLevel+(slots?1:0)};
                        status="Upgrade confirmed.";Show();
                    }
                };
                Show();
                NSTimer.CreateScheduledTimer(TimeSpan.FromMilliseconds(350),_=>hud.PreviewBankLocker());
                NSTimer.CreateScheduledTimer(TimeSpan.FromMilliseconds(900),_=>hud.CaptureDesktopPreview("eo-bank-upgrade-review-offline"));
            }
#endif
        }
        if(NSProcessInfo.ProcessInfo.Arguments.Contains("--quest-class-preview"))
        {
            hud.CanChooseQuestClass=id=>id is >=2 and <=7;
            hud.QuestClassRequested+=_=>{hud.UpdateQuestClasses(null,1);hud.UpdateWorldMessage("Class choice sent.");};
            hud.QuestClassDismissed+=()=>hud.UpdateQuestClasses(null,1);
            hud.UpdateQuestClasses(new(2,7,3,123,9,[],[],[]),1);
        }
    }
}
#endif
