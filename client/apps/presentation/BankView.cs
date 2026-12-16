using CoreGraphics;
using UIKit;
using Endless.Apple.Protocol;
namespace Endless.Apple.iOS;

internal sealed partial class BankView:UIView
{
    private readonly UIView panel=new(){BackgroundColor=UIColor.FromRGB(143,105,44),ClipsToBounds=true};
    private readonly UIImage wood,button;
    private readonly UIImageView backdrop;
    private readonly ActionTitleLabel title=new(){AttributedText=EoTypography.Title("Bank",22)};
    private readonly UILabel balance=Label(),cash=Label(),status=Label();
    private readonly UIButton deposit=new HudButton(),withdraw=new HudButton(),close=new HudButton();
    private readonly ItemQuantityView quantity;
    private WorldBank? current;
    private int? currentCash,currentGold;
    private UILabel? draggedBalance,dragSource;
    public event Action? Closed;
    public event Action<bool,int>? TransferRequested;
    public BankView(string root)
    {
        PanelOutsideDismiss.Install(this,close);
        Hidden=true;AccessibilityViewIsModal=true;AccessibilityIdentifier="bank-dialog";
        wood=new DesktopLoginArt(root).CleanPanel();button=new DesktopHudArt(root).Button();quantity=new(root);
        backdrop=new UIImageView(wood){AutoresizingMask=UIViewAutoresizing.FlexibleWidth|UIViewAutoresizing.FlexibleHeight};
        panel.AddSubview(backdrop);AddSubview(panel);panel.AddSubviews(title,balance,cash,status,deposit,withdraw,close);AddSubview(quantity);
        balance.AccessibilityIdentifier="bank-balance";cash.AccessibilityIdentifier="bank-cash";status.AccessibilityIdentifier="bank-status";
        foreach(var (label,taking) in new[]{(balance,true),(cash,false)})
        {
            label.UserInteractionEnabled=true;label.AccessibilityHint=taking?"Hold and drag to Carrying to withdraw Eons":"Hold and drag to Bank to deposit Eons";
            label.AddGestureRecognizer(new UILongPressGestureRecognizer(g=>DragBalance(g,taking)){MinimumPressDuration=.2,AllowableMovement=24});
            label.IsAccessibilityElement=true;label.AccessibilityTraits=UIAccessibilityTrait.StaticText;
        }
        foreach(var (b,text,id) in new[]{(deposit,"Deposit","bank-deposit"),(withdraw,"Withdraw","bank-withdraw"),(close,"Close","bank-close")})
        {b.SetTitle(text,UIControlState.Normal);b.SetBackgroundImage(button,UIControlState.Normal);b.SetTitleColor(UIColor.FromRGB(245,225,178),UIControlState.Normal);b.TitleLabel!.Font=EoTypography.Body(16.5f);b.AccessibilityIdentifier=id;}
#if MACCATALYST
        desktopBankArt=new(root);
        ConfigureDesktopBank();
#endif
        deposit.TouchUpInside+=(_,_)=>Choose(false);withdraw.TouchUpInside+=(_,_)=>Choose(true);
        quantity.Dismissed+=()=>panel.Hidden=false;
        close.TouchUpInside+=(_,_)=>{quantity.Hide();Hidden=true;Closed?.Invoke();};
    }
    private static UILabel Label()=>new(){Font=EoTypography.Body(16.5f),TextColor=UIColor.FromRGB(245,225,178),Lines=0};
    private void Choose(bool taking)
    {
#if MACCATALYST
        var gold=goldPage;
#else
        const bool gold=false;
#endif
        var limit=taking?(gold?current?.GoldBalance:current?.Balance):(gold?currentGold:currentCash);
        if(limit is not >0)return;
        void Transfer(int amount)
        {
#if MACCATALYST
            if(gold){GoldTransferRequested?.Invoke(taking,amount);return;}
#endif
            TransferRequested?.Invoke(taking,amount);
        }
        if(limit==1){Transfer(1);return;}
        quantity.Show(new(gold?2:1,limit.Value){Descriptor=gold?WorldBank.Gold:WorldBank.Eons},gold?"Gold":"Eons",
            taking?ItemQuantityAction.BankWithdraw:ItemQuantityAction.BankDeposit,(_,amount)=>Transfer(amount));
        panel.Hidden=!quantity.Hidden;
    }
    public void Update(WorldBank? bank,int? wallet,bool pending,string? message,bool visible,Func<bool,int,bool>? canTransfer,int? gold=null)
    {
        if(!visible && Hidden)return;
        if(!visible || pending || !ReferenceEquals(current,bank) || currentCash!=wallet || currentGold!=gold)
        {CancelBalanceDrag();quantity.Hide();}
#if MACCATALYST
        if(Hidden || !visible){lockerPage=false;goldPage=false;}
        if(gold is null)goldPage=false;
        canTransferEons=canTransfer;
        upgradePending=pending;
#endif
        current=bank;currentCash=wallet;currentGold=gold;Hidden=!visible;
        status.Text=message;
#if !MACCATALYST
        balance.Text=bank is null?"Bank: —":$"Bank: {bank.Balance:N0} Eons";
        cash.Text=wallet is null?"Carrying: —":$"Carrying: {wallet:N0} Eons";status.Text??="Select a transfer.";
        deposit.Enabled=!pending && canTransfer?.Invoke(false,1)==true;withdraw.Enabled=!pending && canTransfer?.Invoke(true,1)==true;
#else
        if(visible)RefreshDesktopBank();
#endif
    }
    private void DragBalance(UILongPressGestureRecognizer gesture,bool taking)
    {
        if(gesture.State==UIGestureRecognizerState.Began)
        {
            CancelBalanceDrag();
            if(Window is null || !(taking?withdraw:deposit).Enabled)return;
            dragSource=taking?balance:cash;
            draggedBalance=Label();draggedBalance.Text=dragSource.Text;draggedBalance.Frame=dragSource.ConvertRectToView(dragSource.Bounds,Window);
            draggedBalance.UserInteractionEnabled=false;draggedBalance.AccessibilityIdentifier="bank-drag-balance";
            dragSource.Alpha=.3f;Window.AddSubview(draggedBalance);
        }
        if(draggedBalance is not null)draggedBalance.Center=gesture.LocationInView(Window);
        if(gesture.State==UIGestureRecognizerState.Ended)
        {
            var target=taking?cash:balance;
            var accepted=draggedBalance is not null && target.Bounds.Contains(gesture.LocationInView(target)) && (taking?withdraw:deposit).Enabled;
            CancelBalanceDrag();if(accepted)Choose(taking);
        }
        else if(gesture.State is UIGestureRecognizerState.Cancelled or UIGestureRecognizerState.Failed)CancelBalanceDrag();
    }
    private void CancelBalanceDrag()
    {if(dragSource is not null)dragSource.Alpha=1;dragSource=null;draggedBalance?.RemoveFromSuperview();draggedBalance?.Dispose();draggedBalance=null;}
    public void CancelChoice(){CancelBalanceDrag();quantity.Hide();}
    public override void LayoutSubviews()
    {
        base.LayoutSubviews();
#if MACCATALYST
        LayoutDesktopBank();
#else
        var w=Math.Min(340,Bounds.Width-28);const int h=294;
        panel.Frame=new CGRect((Bounds.Width-w)/2,Math.Max(SafeAreaInsets.Top+12,(Bounds.Height-h)/2),w,h);
        backdrop.Frame=panel.Bounds;title.Frame=new CGRect(18,14,w-36,35);
        balance.Frame=new CGRect(18,56,w-36,44);cash.Frame=new CGRect(18,100,w-36,44);status.Frame=new CGRect(18,148,w-36,32);
        var half=(w-42)/2;deposit.Frame=new CGRect(14,188,half,44);withdraw.Frame=new CGRect(28+half,188,half,44);close.Frame=new CGRect(14,238,w-28,44);
#endif
        quantity.Frame=Bounds;
    }
    protected override void Dispose(bool disposing){if(disposing){CancelBalanceDrag();quantity.Dispose();wood.Dispose();button.Dispose();
#if MACCATALYST
        desktopBankFrame?.Dispose();
#endif
    }base.Dispose(disposing);}
}
