#if MACCATALYST
using CoreAnimation;
using CoreGraphics;
using Endless.Apple.Protocol;
using UIKit;

namespace Endless.Apple.iOS;

internal sealed partial class BankView
{
    // Initial origin at 68b660, drag bounds at 68bbfc.
    private readonly DesktopExchangePlacement desktopPlacement=new(new CGRect(185,35,272,252),new CGPoint(10,8),new CGPoint(358,74));
    private readonly DesktopHudArt desktopBankArt;
    private readonly UIButton bankTab=new HudButton(),lockerTab=new HudButton(),upgradeCapacity=new HudButton(),upgradeSlots=new HudButton();
    private readonly UILabel capacityLabel=Label(),slotsLabel=Label();
    private UIImage? desktopBankFrame;
    private readonly UIButton eonCurrency=new HudButton(),goldCurrency=new HudButton();
    private Func<bool,int,bool>? canTransferEons;
    private bool lockerPage,goldPage,upgradePending;
    internal Func<bool,int,bool>? CanTransferGold {get;set;}
    internal Action<bool,int>? GoldTransferRequested {get;set;}
    internal Func<WorldBank,bool,bool>? CanUpgradeLocker {get;set;}
    internal Action<WorldBank,bool,int>? UpgradeLockerRequested {get;set;}

    private void ConfigureDesktopBank()
    {
        backdrop.Layer.MagnificationFilter=backdrop.Layer.MinificationFilter=CALayer.FilterNearest;
        desktopPlacement.AllowDragging(this,title);
        foreach(var label in new[]{title,balance,cash,status,capacityLabel,slotsLabel})
            label.Font=EoTypography.Body(12);
        foreach(var control in new[]{bankTab,lockerTab,upgradeCapacity,upgradeSlots,eonCurrency,goldCurrency})
        {
            control.SetBackgroundImage(button,UIControlState.Normal);
            control.SetTitleColor(UIColor.FromRGB(245,225,178),UIControlState.Normal);
            control.SetTitleColor(UIColor.FromRGB(143,123,87),UIControlState.Disabled);
            control.TitleLabel!.Font=EoTypography.Body(12);
        }
        foreach(var control in new[]{deposit,withdraw,close})control.TitleLabel!.Font=EoTypography.Body(12);
        eonCurrency.SetTitle("Eons",UIControlState.Normal);
        goldCurrency.SetTitle("Gold",UIControlState.Normal);
        eonCurrency.TouchUpInside+=(_,_)=>SelectCurrency(false);
        goldCurrency.TouchUpInside+=(_,_)=>SelectCurrency(true);
        bankTab.SetTitle("Bank",UIControlState.Normal);
        lockerTab.SetTitle("Locker",UIControlState.Normal);
        bankTab.AccessibilityIdentifier="bank-currency-tab";
        lockerTab.AccessibilityIdentifier="bank-locker-tab";
        upgradeCapacity.AccessibilityIdentifier="bank-upgrade-capacity";
        upgradeSlots.AccessibilityIdentifier="bank-upgrade-slots";
        bankTab.TouchUpInside+=(_,_)=>{lockerPage=false;RefreshDesktopBank();};
        lockerTab.TouchUpInside+=(_,_)=>{lockerPage=true;CancelBalanceDrag();RefreshDesktopBank();};
        upgradeCapacity.TouchUpInside+=(_,_)=>ReviewUpgrade(false);
        upgradeSlots.TouchUpInside+=(_,_)=>ReviewUpgrade(true);
        panel.AddSubviews(bankTab,lockerTab,capacityLabel,slotsLabel,upgradeCapacity,upgradeSlots,eonCurrency,goldCurrency);
    }

    private void SelectCurrency(bool gold)
    {
        if(upgradePending || goldPage==gold)return;
        CancelBalanceDrag();quantity.Hide();goldPage=gold;RefreshDesktopBank();
    }

#if DEBUG
    internal void PreviewGoldCurrency()
    {
        goldCurrency.SendActionForControlEvents(UIControlEvent.TouchUpInside);
        if(!goldPage || !withdraw.Enabled || balance.Text?.Contains("Gold")!=true)
            throw new InvalidOperationException("Gold bank preview is unavailable.");
    }

    internal void PreviewLockerUpgrade()
    {
        lockerTab.SendActionForControlEvents(UIControlEvent.TouchUpInside);
        if(capacityLabel.Hidden || !upgradeCapacity.Enabled)throw new InvalidOperationException("Locker upgrade preview is unavailable.");
    }
    internal void PreviewUpgradeReview()=>upgradeCapacity.SendActionForControlEvents(UIControlEvent.TouchUpInside);
#endif

    private void ReviewUpgrade(bool slots)
    {
        if(current is {} bank && bank.LockerUpgradeCost(slots) is {} cost && CanUpgradeLocker?.Invoke(bank,slots)==true)
            UpgradeLockerRequested?.Invoke(bank,slots,cost);
    }

    private void RefreshDesktopBank()
    {
        title.AttributedText=EoTypography.Title(lockerPage?"Bank · Locker":"Bank",15);
        bankTab.Selected=!lockerPage;
        lockerTab.Selected=lockerPage;
        lockerTab.Enabled=current is not null && !upgradePending;
        bankTab.Enabled=!upgradePending;
        balance.Hidden=cash.Hidden=deposit.Hidden=withdraw.Hidden=lockerPage;
        eonCurrency.Hidden=goldCurrency.Hidden=lockerPage || currentGold is null;
        eonCurrency.Selected=!goldPage;goldCurrency.Selected=goldPage;
        eonCurrency.Enabled=goldCurrency.Enabled=!upgradePending;
        if(!lockerPage)
        {
            var symbol=goldPage?"Gold":"Eons";
            var wallet=goldPage?currentGold:currentCash;
            var stored=goldPage?current?.GoldBalance:current?.Balance;
            balance.Text=stored is {} funds?$"Bank: {funds:N0} {symbol}":"Bank: —";
            cash.Text=wallet is {} available?$"Carrying: {available:N0} {symbol}":"Carrying: —";
            var canTransfer=goldPage?CanTransferGold:canTransferEons;
            deposit.Enabled=!upgradePending && canTransfer?.Invoke(false,1)==true;
            withdraw.Enabled=!upgradePending && canTransfer?.Invoke(true,1)==true;
        }
        capacityLabel.Hidden=slotsLabel.Hidden=upgradeCapacity.Hidden=upgradeSlots.Hidden=!lockerPage;
        if(lockerPage && current is {} bank)
        {
            capacityLabel.Text=$"Capacity   {bank.LockerUsedCapacity:N0} / {bank.LockerCapacity:N0}";
            slotsLabel.Text=$"Slots          {bank.LockerUsedSlots:N0} / {bank.LockerSlots:N0}";
            foreach(var (control,slots) in new[]{(upgradeCapacity,false),(upgradeSlots,true)})
            {
                var cost=bank.LockerUpgradeCost(slots);
                control.SetTitle(cost is {} value?$"+{(slots?"5 slots":"1,000 capacity")} · {value:N0} Eons":"Maximum reached",UIControlState.Normal);
                control.Enabled=!upgradePending && cost is not null && CanUpgradeLocker?.Invoke(bank,slots)==true;
            }
        }
    }

    internal void DismissDesktopChoice()
    {
        if(!quantity.Hidden){quantity.Hide();return;}
        close.SendActionForControlEvents(UIControlEvent.TouchUpInside);
    }

    private void LayoutDesktopBank()
    {
        if(Hidden)return;
        backdrop.Image=desktopBankFrame??=desktopBankArt.CropCurrent(88,0,0,272,252);
        desktopPlacement.Apply(panel,Bounds);
        backdrop.Frame=panel.Bounds;
        title.Frame=new CGRect(19,15,125,26);
        bankTab.Frame=new CGRect(148,17,48,21);
        lockerTab.Frame=new CGRect(198,17,52,21);
        balance.Frame=new CGRect(21,55,161,19);
        cash.Frame=new CGRect(21,78,161,19);
        capacityLabel.Frame=new CGRect(21,55,229,19);
        slotsLabel.Frame=new CGRect(21,78,229,19);
        eonCurrency.Frame=new CGRect(191,54,58,21);
        goldCurrency.Frame=new CGRect(191,78,58,21);
        deposit.Frame=upgradeCapacity.Frame=new CGRect(21,123,228,23);
        withdraw.Frame=upgradeSlots.Frame=new CGRect(21,149,228,23);
        status.Frame=new CGRect(21,173,228,24);
        close.Frame=new CGRect(93,212,88,26);
    }
}

public sealed partial class GameHudView
{
    internal Func<bool,int,bool>? CanTransferBankGold {get;set;}
    internal event Action<bool,int>? BankGoldTransferRequested;
    internal Func<WorldBank,bool,bool>? CanUpgradeBankLocker {get;set;}
    internal event Action<WorldBank,bool>? BankLockerUpgradeRequested;

#if DEBUG
    internal void PreviewBankLocker()
    {
        bankView.PreviewGoldCurrency();
        CaptureDesktopPreview("eo-bank-gold-offline");
        bankView.PreviewLockerUpgrade();
        CaptureDesktopPreview("eo-bank-locker-offline");
        bankView.PreviewUpgradeReview();
    }
#endif
    private void ReviewBankLockerUpgrade(WorldBank offer,bool slots,int cost)
    {
        if(Window?.RootViewController is not {} host)return;
        new DesktopConfirmation(null,"Upgrade locker",
            $"Add {(slots?"5 slots":"1,000 capacity")} for {cost:N0} Eons?","Upgrade",
            ()=>BankLockerUpgradeRequested?.Invoke(offer,slots),()=>{}).Open(host);
    }
}
#endif
