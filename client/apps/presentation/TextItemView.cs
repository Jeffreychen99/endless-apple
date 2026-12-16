using CoreGraphics;
using UIKit;
using Endless.Apple.Protocol;
using Endless.Apple.World;

namespace Endless.Apple.iOS;

internal sealed class TextItemView:UIView
{
    private readonly UIView panel=new();
    private readonly UIScrollView well=new(){BackgroundColor=UIColor.FromRGB(49,38,22),KeyboardDismissMode=UIScrollViewKeyboardDismissMode.OnDrag};
    private readonly UILabel title=Label(19),prompt=Label(16),message=Label(15);
    private readonly UITextField input=new(){Font=EoTypography.Body(18),TextColor=UIColor.FromRGB(255,237,193),
        BackgroundColor=UIColor.FromRGB(38,28,16),AccessibilityIdentifier="text-item-input",AutocorrectionType=UITextAutocorrectionType.No,
        SpellCheckingType=UITextSpellCheckingType.No,AutocapitalizationType=UITextAutocapitalizationType.None,
        SmartQuotesType=UITextSmartQuotesType.No,SmartDashesType=UITextSmartDashesType.No,ReturnKeyType=UIReturnKeyType.Done};
    private readonly UIButton cancel=new HudButton(),accept=new HudButton();
    private readonly UIImage wood,button;
    private readonly DialogCatalog? dialogs;
    private ItemDescriptor? item;
    private string itemName="";
    private int effect;
    private bool reviewing;
    private Func<ItemDescriptor,bool>? available;
    public nfloat KeyboardTop {get;set;}=nfloat.MaxValue;
    public event Action<ItemDescriptor,string>? Requested;
    private static UILabel Label(float size)=>new(){Font=EoTypography.Body(size),TextColor=UIColor.FromRGB(245,225,178),Lines=0};
    public TextItemView(string root,DialogCatalog? text)
    {
        PanelOutsideDismiss.Install(this,cancel);
        dialogs=text;Hidden=true;AccessibilityIdentifier="text-item";AccessibilityViewIsModal=true;
        wood=new DesktopLoginArt(root).CleanPanel();button=new DesktopHudArt(root).Button();
        panel.AddSubview(new UIImageView(wood));AddSubview(panel);panel.AddSubviews(title,well,cancel,accept);well.AddSubviews(prompt,input,message);
        well.Layer.BorderWidth=2;well.Layer.BorderColor=UIColor.FromRGB(45,29,11).CGColor;
        input.Layer.BorderWidth=1;input.Layer.BorderColor=UIColor.Black.CGColor;
        input.LeftView=new UIView(new CGRect(0,0,8,1));input.LeftViewMode=UITextFieldViewMode.Always;
        message.AccessibilityIdentifier="text-item-review";
        foreach(var b in new[]{cancel,accept})
        {b.SetBackgroundImage(button,UIControlState.Normal);b.TitleLabel!.Font=EoTypography.Body(17);b.SetTitleColor(UIColor.FromRGB(245,225,178),UIControlState.Normal);b.SetTitleColor(UIColor.FromRGB(143,123,87),UIControlState.Disabled);}
        cancel.AccessibilityIdentifier="text-item-cancel";accept.AccessibilityIdentifier="text-item-confirm";
        cancel.TouchUpInside+=(_,_)=>{if(reviewing){reviewing=false;Refresh();}else Hide();};
        accept.TouchUpInside+=(_,_)=>Submit();input.ShouldReturn=_=>{input.ResignFirstResponder();return false;};
        input.EditingChanged+=(_,_)=>{message.Text=WorldTextItem.Validate(input.Text);RefreshAvailability();SetNeedsLayout();};
        input.EditingDidBegin+=(_,_)=>SetNeedsLayout();
    }
    public void Show(ItemDescriptor descriptor,string name,int target,Func<ItemDescriptor,bool> canUse)
    {item=descriptor;itemName=name;effect=target;available=canUse;reviewing=false;input.Text="";Hidden=false;Refresh();}
    public void Hide(){input.ResignFirstResponder();Hidden=true;input.Text="";item=null;available=null;reviewing=false;}
    public void Update(WorldInventory? bag,bool pending)
    {if(Hidden)return;if(pending || bag?.Entries.Any(e=>e.Descriptor==item && e.Amount>0)!=true || item is not {} chosen || available?.Invoke(chosen)!=true)Hide();else RefreshAvailability();}
    private void RefreshAvailability()=>accept.Enabled=item is {} chosen && available?.Invoke(chosen)==true && WorldTextItem.Validate(input.Text) is null;
    private void Refresh()
    {
        title.Text=reviewing?"Review item use":effect==1?"Choose your title":"Send a love message";
        prompt.Text=reviewing?(effect==1?$"New title: {input.Text}":$"Recipient: {input.Text}")
            :(dialogs?.Label(effect==1?605:606)??(effect==1?"By which title do you want to be known?":"Who should receive this anonymous love message?"));
        input.Hidden=reviewing;input.AccessibilityLabel=effect==1?"New title":"Recipient name";
        message.Text=reviewing?$"This consumes one {itemName}.":"4–12 characters";
        cancel.SetTitle(reviewing?"Back":"Cancel",UIControlState.Normal);accept.SetTitle(reviewing?"Use item":"Continue",UIControlState.Normal);
        well.ContentOffset=CGPoint.Empty;RefreshAvailability();SetNeedsLayout();
    }
    private void Submit()
    {
        if(item is not {} chosen || available?.Invoke(chosen)!=true)return;
        if(WorldTextItem.Validate(input.Text) is {} issue){message.Text=issue;SetNeedsLayout();return;}
        if(!reviewing){input.ResignFirstResponder();reviewing=true;Refresh();return;}
        var text=input.Text!;Hide();Requested?.Invoke(chosen,text);
    }
    public override void LayoutSubviews()
    {
        base.LayoutSubviews();var top=SafeAreaInsets.Top+12;var bottom=Math.Min(Bounds.Height-SafeAreaInsets.Bottom-12,KeyboardTop-8);
        var w=Math.Min(430,Bounds.Width-28);var h=Math.Max(0,Math.Min(344,bottom-top));
        panel.Frame=new CGRect((Bounds.Width-w)/2,top+Math.Max(0,(bottom-top-h)/2),w,h);panel.Subviews[0].Frame=panel.Bounds;
        title.Frame=new CGRect(16,12,w-32,44);well.Frame=new CGRect(14,64,w-28,Math.Max(0,h-138));
        var promptHeight=Math.Max(44,prompt.SizeThatFits(new CGSize(w-52,nfloat.MaxValue)).Height);
        prompt.Frame=new CGRect(12,10,w-52,promptHeight);input.Frame=new CGRect(12,prompt.Frame.Bottom+8,w-52,44);
        var messageTop=reviewing?prompt.Frame.Bottom+8:input.Frame.Bottom+8;
        var messageHeight=message.SizeThatFits(new CGSize(w-52,nfloat.MaxValue)).Height;
        message.Frame=new CGRect(12,messageTop,w-52,messageHeight);
        well.ContentSize=new CGSize(w-28,message.Frame.Bottom+12);
        if(input.IsFirstResponder && !input.Hidden)well.ScrollRectToVisible(input.Frame.Inset(0,-4),false);
        var half=(w-42)/2;cancel.Frame=new CGRect(14,h-58,half,44);accept.Frame=new CGRect(w/2+7,h-58,half,44);
    }
    protected override void Dispose(bool disposing){if(disposing){wood.Dispose();button.Dispose();}base.Dispose(disposing);}
}
