using CoreGraphics;
using UIKit;
using Endless.Apple.World;
namespace Endless.Apple.iOS;

// NPC panels use the same form sizing, labels and input controls. Each
// service owns its own pages and decides when a server reply changes them.
internal abstract class PhoneServiceForm(DialogCatalog? dialogs):DesktopDialogController
{
    private readonly UIScrollView scroll=new(){KeyboardDismissMode=UIScrollViewKeyboardDismissMode.OnDrag};
    private readonly UIStackView footer=new(){Axis=UILayoutConstraintAxis.Vertical,Spacing=8};
    private readonly List<(UIButton Button,NSLayoutConstraint Height)> dataRows=[];
    private UIImage? panel,plaque;
    private UIImageView? background;
    protected virtual CGSize? MaximumFormSize=>null;
    protected readonly UIStackView content=new(){Axis=UILayoutConstraintAxis.Vertical,Spacing=8};
    protected string Caption(int id,string fallback)=>dialogs?.Label(id)??fallback;
    protected string DialogTitle(int id,string fallback)=>dialogs?.Find(id)?.Title??fallback;
    protected string DialogText(int id,string fallback)=>dialogs?.Find(id)?.Text??fallback;
    public override void ViewDidLoad()
    {
        base.ViewDidLoad();
        var outside=new UITapGestureRecognizer(()=>
        {
            if(KeyboardDismiss is {Enabled:true,Hidden:false} close)
                close.SendActionForControlEvents(UIControlEvent.TouchUpInside);
        }){CancelsTouchesInView=true};
        outside.ShouldReceiveTouch=(gesture,touch)=>ReferenceEquals(touch.View,View) && MaximumFormSize is not null &&
            background is not null && !background.Frame.Contains(touch.LocationInView(View));
        View!.AddGestureRecognizer(outside);
        var art=new DesktopLoginArt(ClientBundle.WorldAssets);panel=art.CleanPanel();plaque=art.BlankPlaque();
        background=new UIImageView(panel){Frame=View!.Bounds,
            AutoresizingMask=UIViewAutoresizing.FlexibleWidth|UIViewAutoresizing.FlexibleHeight};
        background.Layer.MagnificationFilter=background.Layer.MinificationFilter=CoreAnimation.CALayer.FilterNearest;
        View.AddSubview(background);View.AddSubview(scroll);View.AddSubview(footer);scroll.AddSubview(content);Draw();
    }
    public override void ViewDidLayoutSubviews()
    {
        base.ViewDidLayoutSubviews();
        var area=View!.SafeAreaLayoutGuide.LayoutFrame;
        var keyboardTop=View.KeyboardLayoutGuide.LayoutFrame.Y;
        if(keyboardTop>area.Y)area.Height=(nfloat)Math.Min(area.Height,keyboardTop-area.Y);
        if(MaximumFormSize is {} maximum)
        {
            var formWidth=Math.Min(maximum.Width,area.Width);var formHeight=Math.Min(maximum.Height,area.Height);
            area=new CGRect(area.X+(area.Width-formWidth)/2,area.Y+(area.Height-formHeight)/2,formWidth,formHeight);
            if(background is not null)background.Frame=area;
        }
        var width=Math.Max(1,area.Width-36);
        foreach(var (button,height) in dataRows)
        {
            var textWidth=Math.Max(1,width-6-button.ContentEdgeInsets.Left-button.ContentEdgeInsets.Right);
            var textHeight=button.TitleLabel!.SizeThatFits(new CGSize(textWidth,nfloat.MaxValue)).Height;
            var required=Math.Max(54,Math.Ceiling(textHeight)+button.ContentEdgeInsets.Top+button.ContentEdgeInsets.Bottom);
            if(height.Constant!=(nfloat)required)height.Constant=(nfloat)required;
        }
        var footerHeight=footer.SystemLayoutSizeFittingSize(new CGSize(width,0),
            (float)UILayoutPriority.Required,(float)UILayoutPriority.FittingSizeLevel).Height;
        footer.Frame=new CGRect(area.X+18,area.GetMaxY()-14-footerHeight,width,footerHeight);
        scroll.Frame=new CGRect(area.X+18,area.Y+14,width,Math.Max(1,footer.Frame.Y-area.Y-24));
        content.Frame=new CGRect(0,0,width-6,content.SystemLayoutSizeFittingSize(new CGSize(width-6,0),
            (float)UILayoutPriority.Required,(float)UILayoutPriority.FittingSizeLevel).Height);
        scroll.ContentSize=new CGSize(width,content.Frame.Height+4);content.LayoutIfNeeded();
        if(content.ArrangedSubviews.OfType<UITextField>().FirstOrDefault(input=>input.IsFirstResponder) is {} focused)
            scroll.ScrollRectToVisible(focused.ConvertRectToView(focused.Bounds,scroll),false);
    }
    protected void Clear()
    {
        KeyboardDismiss=null;dataRows.Clear();
        foreach(var stack in new[]{content,footer})foreach(var v in stack.ArrangedSubviews)
        {stack.RemoveArrangedSubview(v);v.RemoveFromSuperview();}
        scroll.ContentOffset=CGPoint.Empty;
    }
    protected UILabel Label(string text,bool heading=false)
    {
        var label=new UILabel{Text=text,Lines=0,TextColor=UIColor.FromRGB(241,220,175),
            Font=EoTypography.Body(heading?18:14)};
        content.AddArrangedSubview(label);return label;
    }
    protected UIButton DismissButton(string title,Action action)
    {
        var button=Button(title,action);content.RemoveArrangedSubview(button);button.RemoveFromSuperview();
        footer.AddArrangedSubview(button);return KeyboardDismiss=button;
    }
    protected UITextField Input(string label,string? placeholder=null)
    {
        var input=new UITextField{Placeholder=placeholder??label,AccessibilityLabel=label,
            AutocorrectionType=UITextAutocorrectionType.No,Font=EoTypography.Body(15),
            TextColor=UIColor.FromRGB(241,220,175),BackgroundColor=UIColor.FromRGB(37,29,20)};
        input.ReturnKeyType=UIReturnKeyType.Done;input.ShouldReturn=_=>{input.ResignFirstResponder();return true;};
        input.Layer.BorderWidth=1;input.Layer.BorderColor=UIColor.FromRGB(150,115,58).CGColor;
        input.LeftView=new UIView(new CGRect(0,0,7,1));input.LeftViewMode=UITextFieldViewMode.Always;
        input.HeightAnchor.ConstraintEqualTo(44).Active=true;
        input.EditingDidBegin+=(_,_)=>scroll.ScrollRectToVisible(input.ConvertRectToView(input.Bounds,scroll),true);
        content.AddArrangedSubview(input);return input;
    }
    // Selectable names/options remain readable data, even when their row is clickable.
    protected UIButton DataButton(string title,Action action)
    {
        var b=new HudButton{IsTextAction=false,HorizontalAlignment=UIControlContentHorizontalAlignment.Left,
            ContentEdgeInsets=new UIEdgeInsets(10,12,10,12)};
        b.SetTitle(title,UIControlState.Normal);b.TitleLabel!.Font=EoTypography.Body(16.5f);
        b.TitleLabel.Lines=0;b.TitleLabel.LineBreakMode=UILineBreakMode.WordWrap;
        b.TitleLabel.AdjustsFontSizeToFitWidth=false;b.TitleLabel.TextAlignment=UITextAlignment.Left;
        b.SetBackgroundImage(plaque,UIControlState.Normal);
        b.SetTitleColor(UIColor.FromRGB(241,220,175),UIControlState.Normal);
        b.SetTitleColor(UIColor.FromRGB(143,123,87),UIControlState.Disabled);
        var height=b.HeightAnchor.ConstraintEqualTo(54);height.Active=true;dataRows.Add((b,height));
        b.TouchUpInside+=(_,_)=>action();content.AddArrangedSubview(b);return b;
    }
    protected UIButton Button(string title,Action action,UIStackView? row=null)
    {
        var b=new HudButton();b.SetTitle(title,UIControlState.Normal);EoTypography.StyleAction(b,14);
        b.SetBackgroundImage(plaque,UIControlState.Normal);b.SetTitleColor(UIColor.FromRGB(241,220,175),UIControlState.Normal);
        b.HeightAnchor.ConstraintEqualTo(44).Active=true;b.TouchUpInside+=(_,_)=>action();(row??content).AddArrangedSubview(b);return b;
    }
#if DEBUG
    internal void PreviewMaterial(UIImage frame,UIImage button)
    {
        _=View;
        background!.Image=frame;
        foreach(var control in content.ArrangedSubviews.Concat(footer.ArrangedSubviews).OfType<UIButton>())
            control.SetBackgroundImage(button,UIControlState.Normal);
    }
    internal void VerifyLayoutBounds()
    {
        if(footer.Frame.IntersectsWith(scroll.Frame) || !View!.Bounds.Contains(footer.Frame))
            throw new InvalidOperationException("Service footer overlaps or leaves the form.");
        foreach(var (button,height) in dataRows)
        {
            var available=button.Bounds.Width-button.ContentEdgeInsets.Left-button.ContentEdgeInsets.Right;
            var measured=button.TitleLabel!.SizeThatFits(new CGSize(Math.Max(1,available),nfloat.MaxValue)).Height;
            if(button.Bounds.Height<44 || measured>button.Bounds.Height-button.ContentEdgeInsets.Top-button.ContentEdgeInsets.Bottom+1)
                throw new InvalidOperationException("Service data row clips its wrapped text.");
        }
    }
    internal void VerifyServicePreview(string name)
    {
        void Capture(string suffix)
        {
            View!.SetNeedsLayout();View.LayoutIfNeeded();content.LayoutIfNeeded();footer.LayoutIfNeeded();
            if(content.ArrangedSubviews.OfType<UIControl>().Any(v=>v.Bounds.Height<44) || footer.ArrangedSubviews.Any(v=>v.Bounds.Height<44))
                throw new InvalidOperationException("Phone service control is smaller than a 44-point touch target.");
            if(!View.Bounds.Contains(footer.Frame) || footer.Frame.IntersectsWith(scroll.Frame) || KeyboardDismiss is null)
                throw new InvalidOperationException("NPC service dismiss control is clipped or overlaps scrolling content.");
            using var renderer=new UIGraphicsImageRenderer(View.Bounds.Size);
            using var image=renderer.CreateImage(_=>View.DrawViewHierarchy(View.Bounds,true));
            using var png=image.AsPNG();File.WriteAllBytes(Path.Combine(Path.GetTempPath(),$"phone-service-{name}-{suffix}.png"),png!.ToArray());
        }
        Capture("normal");View!.Bounds=new CGRect(0,0,320,480);Capture("compact");
        scroll.ContentOffset=new CGPoint(0,Math.Max(0,scroll.ContentSize.Height-scroll.Bounds.Height));Capture("bottom");
    }
#endif
    protected override void Dispose(bool disposing)
    {
        if(disposing){panel?.Dispose();plaque?.Dispose();}
        base.Dispose(disposing);
    }
    protected abstract void Draw();
}
