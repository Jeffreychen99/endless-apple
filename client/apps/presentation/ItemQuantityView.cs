using CoreGraphics;
using Foundation;
using UIKit;
using Endless.Apple.Protocol;

namespace Endless.Apple.iOS;

/// <summary>Explicit quantities and final review for item transfers and single-item use.</summary>
internal enum ItemQuantityAction { Discard,Drop,Offer,Deposit,Withdraw,Use,ChestTake,ChestDeposit,BankDeposit,BankWithdraw }

internal sealed class ItemQuantityView:UIView
{
    private readonly UIView panel=new(){BackgroundColor=UIColor.FromRGB(143,105,44),ClipsToBounds=true};
    private readonly UILabel title=Label(18),name=Label(16.5f),detail=Label(13.75f);
    private readonly UITextField quantity=new(){KeyboardType=UIKeyboardType.NumberPad,Font=EoTypography.Body(18),TextColor=UIColor.FromRGB(255,244,200),TextAlignment=UITextAlignment.Center,BackgroundColor=UIColor.FromRGB(66,46,23),AccessibilityIdentifier="item-quantity"};
    private readonly UIButton minus=new HudButton(),plus=new HudButton(),all=new HudButton(),cancel=new HudButton(),confirm=new HudButton();
    private readonly UIImage wood,button,control;
    private ItemDescriptor? item;
    private int limit,initialAmount;
    private bool review;
    private string? useExplanation;
    private ItemQuantityAction kind;
    private string Verb=>kind switch {ItemQuantityAction.ChestTake=>"Take",ItemQuantityAction.ChestDeposit or ItemQuantityAction.BankDeposit=>"Deposit",ItemQuantityAction.BankWithdraw=>"Withdraw",_=>kind.ToString()};
    private Action<ItemDescriptor,int>? action;
    public event Action? Dismissed;
    private bool BankTransfer=>kind is ItemQuantityAction.BankDeposit or ItemQuantityAction.BankWithdraw;
    private bool PersonalTransfer=>BankTransfer || kind is ItemQuantityAction.Deposit or ItemQuantityAction.Withdraw;
    public ItemQuantityView(string root)
    {
        PanelOutsideDismiss.Install(this,cancel);
        Hidden=true;AccessibilityIdentifier="item-quantity-dialog";AccessibilityViewIsModal=true;
        wood=new DesktopLoginArt(root).CleanPanel();button=new DesktopHudArt(root).Button();control=new DesktopHudArt(root).ControlButton();
        panel.AddSubview(new UIImageView(wood){AutoresizingMask=UIViewAutoresizing.FlexibleWidth|UIViewAutoresizing.FlexibleHeight});AddSubview(panel);
        detail.AccessibilityIdentifier="quantity-detail";
        panel.AddSubviews(title,name,detail,quantity,minus,plus,all,cancel,confirm);
        var controls=new[]{minus,plus,all,cancel,confirm};var texts=new[]{"−","+","All","Cancel","Continue"};
        for(var i=0;i<controls.Length;i++)
        {var b=controls[i];b.SetTitle(texts[i],UIControlState.Normal);b.SetBackgroundImage(i<3?control:button,UIControlState.Normal);b.SetTitleColor(UIColor.FromRGB(245,225,178),UIControlState.Normal);b.TitleLabel!.Font=EoTypography.Body(16.5f);}
        cancel.AccessibilityIdentifier="quantity-cancel";confirm.AccessibilityIdentifier="quantity-confirm";
        minus.AccessibilityIdentifier="quantity-minus";plus.AccessibilityIdentifier="quantity-plus";all.AccessibilityIdentifier="quantity-all";
        minus.TouchUpInside+=(_,_)=>SetAmount((long)Amount-1);plus.TouchUpInside+=(_,_)=>SetAmount((long)Amount+1);all.TouchUpInside+=(_,_)=>SetAmount(limit);
        quantity.EditingChanged+=(_,_)=>{review=false;Refresh();};
        cancel.TouchUpInside+=(_,_)=>Hide();
        confirm.TouchUpInside+=(_,_)=>
        {
            if(item is null || !Valid)return;
            quantity.ResignFirstResponder();
            if(!review && !PersonalTransfer){review=true;Refresh();return;}
            var value=item;var amount=Amount;var request=action;Hide();request?.Invoke(value,amount);
        };
    }
    private static UILabel Label(nfloat size)=>new(){Font=EoTypography.Body(size),TextColor=UIColor.FromRGB(245,225,178),Lines=0};
    private int Amount=>int.TryParse(quantity.Text,out var amount)?amount:0;
    private bool Valid=>Amount>0 && Amount<=limit;
    private void SetAmount(long amount){quantity.Text=Math.Clamp(amount,1,Math.Max(1,limit)).ToString();review=false;Refresh();}
    public void Show(InventoryEntry entry,string itemName,bool drop,Action<ItemDescriptor,int> confirmed)
        =>Show(entry,itemName,drop?ItemQuantityAction.Drop:ItemQuantityAction.Offer,confirmed);
    public void Show(InventoryEntry entry,string itemName,ItemQuantityAction operation,Action<ItemDescriptor,int> confirmed,string? explanation=null)
    {
        if(entry.Descriptor is null || entry.Amount<=0)return;
        useExplanation=explanation;item=entry.Descriptor;initialAmount=entry.Amount;kind=operation;
        limit=kind==ItemQuantityAction.Use?1:kind is ItemQuantityAction.Offer or ItemQuantityAction.BankDeposit or ItemQuantityAction.BankWithdraw?entry.Amount:Math.Min(entry.Amount,16194276);
        action=confirmed;review=kind is ItemQuantityAction.Use or ItemQuantityAction.ChestTake;title.Text=Verb+(BankTransfer?" Eons":" item");name.Text=itemName;
        quantity.Text=kind==ItemQuantityAction.ChestTake?limit.ToString():"1";Hidden=false;Refresh();SetNeedsLayout();
    }
    private void CheckSource(IEnumerable<InventoryEntry>? entries,bool unsupported)
    {if(!Hidden && (unsupported || entries?.FirstOrDefault(e=>e.Descriptor==item)?.Amount!=initialAmount))Hide();}
    public void UpdateInventory(WorldInventory? bag,bool unsupported)
    {if(kind is not (ItemQuantityAction.Withdraw or ItemQuantityAction.ChestTake))CheckSource(bag?.Entries,unsupported);}
    public void UpdateLocker(WorldLocker? locker,bool unsupported)
    {if(kind is ItemQuantityAction.Withdraw or ItemQuantityAction.ChestTake)CheckSource(locker?.Entries.Select(e=>new InventoryEntry(e.Descriptor.ItemId,e.Amount){Descriptor=e.Descriptor}),unsupported);}
    public void Hide(){var visible=!Hidden;quantity.ResignFirstResponder();Hidden=true;item=null;action=null;if(visible)Dismissed?.Invoke();}
    private void Refresh()
    {
        confirm.Enabled=Valid;minus.Enabled=Amount>1;plus.Enabled=Amount<limit;
        confirm.SetTitle(review || PersonalTransfer?Verb:"Continue",UIControlState.Normal);
        var explanation=kind switch {
            ItemQuantityAction.ChestTake=>"Take this entire stack from the shared chest.",
            ItemQuantityAction.ChestDeposit=>"Other players may take items placed in this chest.",
            ItemQuantityAction.Discard=>"Permanently destroy these items. This cannot be undone.",
            ItemQuantityAction.Drop=>"Other players may pick up dropped items.",
            ItemQuantityAction.Offer=>"Items stay in your bag until the exchange completes.",
            ItemQuantityAction.BankDeposit=>$"Move {name.Text} from your wallet into the bank.",
            ItemQuantityAction.BankWithdraw=>$"Move {name.Text} from the bank into your wallet.",
            ItemQuantityAction.Deposit=>"Move these items from your bag into your locker.",
            ItemQuantityAction.Withdraw=>"Move these items from your locker into your bag.",
            _=>useExplanation??"This consumes one item."};
        detail.Text=!Valid?$"Enter a quantity from 1 to {limit:N0}.":review
            ?$"{Verb} {Amount:N0}{(BankTransfer?" ":" × ")}{name.Text}?\n{explanation}":$"Available: {initialAmount:N0}"+(PersonalTransfer?$"\n{explanation}":"");
        quantity.Enabled=!review;minus.Hidden=plus.Hidden=all.Hidden=review;
    }
    public override void LayoutSubviews()
    {
        base.LayoutSubviews();var w=Math.Min(390,Bounds.Width-24);const int h=300;
        // Keep numeric entry and both actions above the phone's number pad.
        var top=SafeAreaInsets.Top+12;panel.Frame=new CGRect((Bounds.Width-w)/2,top,w,h);
        panel.Subviews[0].Frame=panel.Bounds;title.Frame=new CGRect(16,12,w-32,28);name.Frame=new CGRect(16,46,w-32,44);
        minus.Frame=new CGRect(16,96,44,44);quantity.Frame=new CGRect(66,96,w-182,44);plus.Frame=new CGRect(w-110,96,44,44);all.Frame=new CGRect(w-60,96,44,44);
        detail.Frame=new CGRect(16,150,w-32,84);cancel.Frame=new CGRect(16,h-56,(w-44)/2,44);confirm.Frame=new CGRect(w/2+6,h-56,(w-44)/2,44);
    }
    protected override void Dispose(bool disposing){if(disposing){wood.Dispose();button.Dispose();control.Dispose();}base.Dispose(disposing);}
}
