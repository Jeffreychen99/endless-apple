#if MACCATALYST
using CoreGraphics;
using UIKit;
using Endless.Apple.World;
namespace Endless.Apple.iOS;

// NPC panels use the same form sizing, labels and input controls. Each
// service owns its own pages and decides when a server reply changes them.
internal abstract class DesktopServiceForm(DialogCatalog? dialogs):DesktopDialogController
{
    private readonly UIScrollView scroll=new();
    private readonly UIStackView footer=new(){Axis=UILayoutConstraintAxis.Vertical,Spacing=8};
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
        if(MaximumFormSize is {} maximum)
        {
            var formWidth=Math.Min(maximum.Width,area.Width);var formHeight=Math.Min(maximum.Height,area.Height);
            area=new CGRect(area.X+(area.Width-formWidth)/2,area.Y+(area.Height-formHeight)/2,formWidth,formHeight);
            if(background is not null)background.Frame=area;
        }
        var width=Math.Max(1,area.Width-36);
        var footerHeight=footer.SystemLayoutSizeFittingSize(new CGSize(width,0),
            (float)UILayoutPriority.Required,(float)UILayoutPriority.FittingSizeLevel).Height;
        footer.Frame=new CGRect(area.X+18,area.GetMaxY()-14-footerHeight,width,footerHeight);
        scroll.Frame=new CGRect(area.X+18,area.Y+14,width,Math.Max(1,footer.Frame.Y-area.Y-24));
        content.Frame=new CGRect(0,0,width-6,content.SystemLayoutSizeFittingSize(new CGSize(width-6,0),
            (float)UILayoutPriority.Required,(float)UILayoutPriority.FittingSizeLevel).Height);
        scroll.ContentSize=new CGSize(width,content.Frame.Height+4);
    }
    protected void Clear()
    {
        KeyboardDismiss=null;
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
        input.Layer.BorderWidth=1;input.Layer.BorderColor=UIColor.FromRGB(150,115,58).CGColor;
        input.LeftView=new UIView(new CGRect(0,0,7,1));input.LeftViewMode=UITextFieldViewMode.Always;
        input.HeightAnchor.ConstraintEqualTo(32).Active=true;
        input.EditingDidBegin+=(_,_)=>scroll.ScrollRectToVisible(input.ConvertRectToView(input.Bounds,scroll),true);
        content.AddArrangedSubview(input);return input;
    }
    protected UIButton Button(string title,Action action,UIStackView? row=null)
    {
        var b=new HudButton();b.SetTitle(title,UIControlState.Normal);b.TitleLabel!.Font=EoTypography.Body(14);
        b.SetBackgroundImage(plaque,UIControlState.Normal);b.SetTitleColor(UIColor.FromRGB(241,220,175),UIControlState.Normal);
        b.HeightAnchor.ConstraintEqualTo(31).Active=true;b.TouchUpInside+=(_,_)=>action();(row??content).AddArrangedSubview(b);return b;
    }
#if DEBUG
    internal void VerifyServicePreview(string name)
    {
        void Capture(string suffix)
        {
            View!.SetNeedsLayout();View.LayoutIfNeeded();content.LayoutIfNeeded();footer.LayoutIfNeeded();
            if(!View.Bounds.Contains(footer.Frame) || footer.Frame.IntersectsWith(scroll.Frame) || KeyboardDismiss is null)
                throw new InvalidOperationException("NPC service dismiss control is clipped or overlaps scrolling content.");
            using var renderer=new UIGraphicsImageRenderer(View.Bounds.Size);
            using var image=renderer.CreateImage(_=>View.DrawViewHierarchy(View.Bounds,true));
            using var png=image.AsPNG();File.WriteAllBytes($"/tmp/mac-service-{name}-{suffix}.png",png!.ToArray());
        }
        Capture("normal");View!.Bounds=new CGRect(0,0,360,300);Capture("compact");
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
#endif
