using CoreGraphics;
using UIKit;
using Endless.Apple.Protocol;
namespace Endless.Apple.iOS;

internal sealed class BoardComposerView:UIView
{
    private readonly UIView panel=new();
    private readonly UILabel heading=Label(19),status=Label(14);
    private readonly UITextField subject=new(){Font=EoTypography.Body(17),TextColor=UIColor.FromRGB(245,225,178),BackgroundColor=UIColor.FromRGB(49,38,22),Placeholder="Subject",AccessibilityIdentifier="board-subject"};
    private readonly UITextView body=new(){Font=EoTypography.Body(16),TextColor=UIColor.FromRGB(245,225,178),BackgroundColor=UIColor.FromRGB(49,38,22),AccessibilityIdentifier="board-body"};
    private readonly UIButton cancel=new HudButton(),accept=new HudButton();
    private readonly UIImage wood,button,toolbarArt;
    private WorldBoard? board;
    private bool reviewing;
    private string draftBody="";
    public nfloat KeyboardTop {get;set;}=nfloat.MaxValue;
    public Func<bool>? CanPost {get;set;}
    public event Action<WorldBoard,WorldBoardDraft>? Requested;
    private static UILabel Label(float size)=>new(){Font=EoTypography.Body(size),TextColor=UIColor.FromRGB(245,225,178),Lines=0};
    public BoardComposerView(UIImage panelArt,UIImage buttonArt,UIImage keyboardArt)
    {
        Hidden=true;AccessibilityViewIsModal=true;AccessibilityIdentifier="board-compose";
        wood=panelArt;button=buttonArt;toolbarArt=keyboardArt;
        panel.AddSubview(new UIImageView(wood));AddSubview(panel);panel.AddSubviews(heading,subject,body,status,cancel,accept);
        foreach(var field in new UIView[]{subject,body}){field.Layer.BorderWidth=1;field.Layer.BorderColor=UIColor.Black.CGColor;}
        subject.LeftView=new UIView(new CGRect(0,0,8,1));subject.LeftViewMode=UITextFieldViewMode.Always;
        using var plainTextType=new Foundation.NSString(string.Empty);subject.TextContentType=plainTextType;subject.KeyboardType=UIKeyboardType.ASCIICapable;body.TextContentType=plainTextType;body.KeyboardType=UIKeyboardType.ASCIICapable;
        subject.AutocorrectionType=UITextAutocorrectionType.No;subject.SpellCheckingType=UITextSpellCheckingType.No;subject.SmartQuotesType=UITextSmartQuotesType.No;subject.SmartDashesType=UITextSmartDashesType.No;subject.ReturnKeyType=UIReturnKeyType.Next;
        body.AutocorrectionType=UITextAutocorrectionType.No;body.SpellCheckingType=UITextSpellCheckingType.No;body.SmartQuotesType=UITextSmartQuotesType.No;body.SmartDashesType=UITextSmartDashesType.No;body.TextContainerInset=new UIEdgeInsets(8,5,8,5);
        subject.ShouldReturn=_=>{body.BecomeFirstResponder();return false;};
        subject.EditingChanged+=(_,_)=>RefreshAvailability();body.Changed+=(_,_)=>RefreshAvailability();
        foreach(var b in new[]{cancel,accept})Style(b);
        cancel.AccessibilityIdentifier="board-compose-cancel";accept.AccessibilityIdentifier="board-compose-confirm";
        cancel.TouchUpInside+=(_,_)=>{if(reviewing){body.Text=draftBody;reviewing=false;Refresh();}else Hide();};
        accept.TouchUpInside+=(_,_)=>
        {
            var draft=new WorldBoardDraft(subject.Text??"",reviewing?draftBody:body.Text??"");
            if(board is not {} current || CanPost?.Invoke()!=true || draft.Validate() is not null)return;
            if(!reviewing){draftBody=draft.Body;DismissKeyboard();reviewing=true;Refresh();return;}
            Hide();Requested?.Invoke(current,draft);
        };
        var toolbar=new UIView(new CGRect(0,0,390,44)){AutoresizingMask=UIViewAutoresizing.FlexibleWidth};
        var toolbarWood=new UIImageView(toolbarArt){Frame=toolbar.Bounds,AutoresizingMask=UIViewAutoresizing.FlexibleWidth|UIViewAutoresizing.FlexibleHeight};toolbarWood.Layer.MagnificationFilter=CoreAnimation.CALayer.FilterNearest;toolbar.AddSubview(toolbarWood);toolbar.Layer.BorderWidth=1;toolbar.Layer.BorderColor=UIColor.Black.CGColor;
        var done=new HudButton{Frame=new CGRect(294,0,88,44),AutoresizingMask=UIViewAutoresizing.FlexibleLeftMargin,AccessibilityIdentifier="board-keyboard-done"};Style(done);done.SetTitle("Done",UIControlState.Normal);done.TouchUpInside+=(_,_)=>DismissKeyboard();toolbar.AddSubview(done);subject.InputAccessoryView=body.InputAccessoryView=toolbar;
    }
    private void Style(UIButton b)
    {b.SetBackgroundImage(button,UIControlState.Normal);b.TitleLabel!.Font=EoTypography.Body(17);b.SetTitleColor(UIColor.FromRGB(245,225,178),UIControlState.Normal);b.SetTitleColor(UIColor.FromRGB(143,123,87),UIControlState.Disabled);}
    private void DismissKeyboard(){subject.ResignFirstResponder();body.ResignFirstResponder();}
    public void Show(WorldBoard value){board=value;subject.Text=body.Text=draftBody="";reviewing=false;Hidden=false;Refresh();}
    public void Hide(){DismissKeyboard();Hidden=true;board=null;subject.Text=body.Text=draftBody="";reviewing=false;}
    public void Update(WorldBoard? current,bool available){if(!Hidden && (!ReferenceEquals(board,current) || !available))Hide();}
    private void Refresh()
    {
        heading.Text=reviewing?"Review notice":"Write a notice";subject.Hidden=reviewing;body.Editable=!reviewing;body.Selectable=true;
        if(reviewing)body.Text=$"{subject.Text}\n\n{draftBody}";
        cancel.SetTitle(reviewing?"Back":"Cancel",UIControlState.Normal);accept.SetTitle(reviewing?"Post":"Continue",UIControlState.Normal);
        body.SetContentOffset(CGPoint.Empty,false);RefreshAvailability();SetNeedsLayout();
    }
    private void RefreshAvailability()
    {
        var draft=new WorldBoardDraft(subject.Text??"",reviewing?draftBody:body.Text??"");var issue=draft.Validate();
        status.Text=reviewing?"Post this notice on the public board?":issue??$"Subject {draft.Title.Length}/32 · Notice {draft.WireBody.Length}/450";
        accept.Enabled=CanPost?.Invoke()==true && issue is null;
    }
    public override void LayoutSubviews()
    {
        base.LayoutSubviews();var top=SafeAreaInsets.Top+12;var bottom=Math.Min(Bounds.Height-SafeAreaInsets.Bottom-12,KeyboardTop-8);
        var w=Math.Min(430,Bounds.Width-28);var h=Math.Min(550,Math.Max(300,bottom-top));panel.Frame=new CGRect((Bounds.Width-w)/2,top,w,h);panel.Subviews[0].Frame=panel.Bounds;
        heading.Frame=new CGRect(16,12,w-32,44);subject.Frame=new CGRect(16,64,w-32,44);
        body.Frame=new CGRect(16,reviewing?64:120,w-32,h-(reviewing?186:242));status.Frame=new CGRect(16,h-110,w-32,40);
        var half=(w-42)/2;cancel.Frame=new CGRect(14,h-58,half,44);accept.Frame=new CGRect(w/2+7,h-58,half,44);
    }
    protected override void Dispose(bool disposing){if(disposing){toolbarArt.Dispose();}base.Dispose(disposing);}
}
