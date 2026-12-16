using CoreGraphics;
using UIKit;
using Foundation;
namespace Endless.Apple.iOS;

internal readonly record struct DesktopAccountField(string Label,bool Secure=false,
    UIKeyboardType Keyboard=UIKeyboardType.Default,string Initial="",NSString? ContentType=null,
    Func<IReadOnlyList<string>,string?>? Error=null);

// Account forms share presentation and secret cleanup, while their caller owns
// validation and the single server operation. Closing never submits a request.
internal sealed class DesktopAccountForm:DesktopDialogController
{
    private readonly string title,message,submitCaption;
    private readonly DesktopAccountField[] definitions;
    private readonly Func<IReadOnlyList<string>,bool> valid;
    private readonly Action<IReadOnlyList<string>> submitted;
    private readonly Action? canceled;
    private readonly string? alternateCaption;
    private readonly Action? alternate;
    private readonly UIScrollView scroll=new(){AlwaysBounceVertical=false,KeyboardDismissMode=UIScrollViewKeyboardDismissMode.OnDrag};
    private readonly UIStackView content=new(){Axis=UILayoutConstraintAxis.Vertical,Spacing=9};
    private readonly UIStackView actions=new(){Axis=UILayoutConstraintAxis.Vertical,Spacing=8};
    private readonly List<UITextField> fields=[];
    private readonly List<UIImage> images=[];
    private readonly UIButton save=new HudButton();
    private bool finished,checkingName;
    private readonly Action<IReadOnlyList<string>>? changed;
    private readonly Func<string,CancellationToken,Task<string>>? checkName;
    private readonly CancellationTokenSource lifetime=new();
    private readonly List<UILabel> errors=[];
    private readonly HashSet<int> touched=[];
    private UIButton? nameCheck;
    private UILabel? nameResult;
    internal DesktopAccountForm(string title,string message,DesktopAccountField[] definitions,string submitCaption,
        Func<IReadOnlyList<string>,bool> valid,Action<IReadOnlyList<string>> submitted,Action? canceled=null,
        string? alternateCaption=null,Action? alternate=null,Action<IReadOnlyList<string>>? changed=null,
        Func<string,CancellationToken,Task<string>>? checkName=null)
    {
        this.title=title;this.message=message;this.definitions=definitions;this.submitCaption=submitCaption;
        this.valid=valid;this.submitted=submitted;this.canceled=canceled;
        this.alternateCaption=alternateCaption;this.alternate=alternate;this.changed=changed;this.checkName=checkName;
        ModalPresentationStyle=UIModalPresentationStyle.FormSheet;ModalInPresentation=true;
        PreferredContentSize=new CGSize(540,Math.Min(650,210+definitions.Length*62));
    }
    public override void ViewDidLoad()
    {
        base.ViewDidLoad();
        var art=new DesktopLoginArt(ClientBundle.WorldAssets);
        var panel=art.CleanPanel();images.Add(panel);
        var background=new UIImageView(panel){Frame=View!.Bounds,
            AutoresizingMask=UIViewAutoresizing.FlexibleWidth|UIViewAutoresizing.FlexibleHeight};
        background.Layer.MagnificationFilter=CoreAnimation.CALayer.FilterNearest;
        background.Layer.MinificationFilter=CoreAnimation.CALayer.FilterNearest;
        View.AddSubview(background);View.AddSubview(scroll);View.AddSubview(actions);scroll.AddSubview(content);
        Label(title,22);Label(message,14);
        for(var i=0;i<definitions.Length;i++)
        {
            var definition=definitions[i];var index=i;
            Label(definition.Label,14);
            var input=new UITextField{AccessibilityLabel=definition.Label,SecureTextEntry=definition.Secure,
                Text=definition.Initial,KeyboardType=definition.Keyboard,
                AutocorrectionType=UITextAutocorrectionType.No,AutocapitalizationType=UITextAutocapitalizationType.None,
                SpellCheckingType=UITextSpellCheckingType.No,TextColor=UIColor.FromRGB(245,227,182),
                Font=definition.Secure?UIFont.SystemFontOfSize(17):EoTypography.Body(17),BackgroundColor=UIColor.FromRGB(37,29,20),
                ReturnKeyType=i==definitions.Length-1?UIReturnKeyType.Done:UIReturnKeyType.Next};
            if(definition.ContentType is {} contentType)input.TextContentType=contentType;
            if(definition.ContentType==UITextContentType.NewPassword)
                input.PasswordRules=UITextInputPasswordRules.Create("minlength: 6; maxlength: 16; required: upper; required: lower; required: digit; allowed: ascii;");
            input.Layer.BorderColor=UIColor.FromRGB(150,115,58).CGColor;input.Layer.BorderWidth=1;
            input.LeftView=new UIView(new CGRect(0,0,8,1));input.LeftViewMode=UITextFieldViewMode.Always;
            input.HeightAnchor.ConstraintEqualTo(44).Active=true;
            input.EditingChanged+=(_,_)=>{touched.Add(index);if(index==0 && nameResult is not null)nameResult.Text="";changed?.Invoke(Values());RefreshValidity();};
            input.EditingDidEnd+=(_,_)=>{touched.Add(index);RefreshValidity();};
            input.EditingDidBegin+=(_,_)=>scroll.ScrollRectToVisible(input.ConvertRectToView(input.Bounds,scroll),true);
            input.ShouldReturn=_=>{if(index+1<fields.Count)fields[index+1].BecomeFirstResponder();
                else if(save.Enabled)Complete(true);return true;};
            fields.Add(input);content.AddArrangedSubview(input);
            var error=new UILabel{Lines=0,Hidden=true,Font=EoTypography.Body(13),TextColor=UIColor.FromRGB(255,204,150)};
            errors.Add(error);content.AddArrangedSubview(error);
            if(i==0 && checkName is not null)
            {
                nameCheck=new HudButton();nameCheck.SetTitle("Check name",UIControlState.Normal);
                nameCheck.SetTitleColor(UIColor.FromRGB(246,225,175),UIControlState.Normal);
                EoTypography.StyleAction(nameCheck,14);nameCheck.HeightAnchor.ConstraintEqualTo(44).Active=true;
                var plaque=art.BlankPlaque();images.Add(plaque);nameCheck.SetBackgroundImage(plaque,UIControlState.Normal);
                nameCheck.TouchUpInside+=async (_,_)=>await CheckName();content.AddArrangedSubview(nameCheck);
                nameResult=new UILabel{Lines=0,Font=EoTypography.Body(13),TextColor=UIColor.FromRGB(241,220,175)};
                content.AddArrangedSubview(nameResult);
            }
        }
        void Button(UIButton button,string caption,Action action)
        {
            button.SetTitle(caption,UIControlState.Normal);EoTypography.StyleAction(button,16);button.TitleLabel.AdjustsFontSizeToFitWidth=true;button.TitleLabel.MinimumScaleFactor=.7f;
            var plaque=art.BlankPlaque();images.Add(plaque);button.SetBackgroundImage(plaque,UIControlState.Normal);
            button.SetTitleColor(UIColor.FromRGB(246,225,175),UIControlState.Normal);
            button.SetTitleColor(UIColor.FromRGB(148,128,90),UIControlState.Disabled);
            button.HeightAnchor.ConstraintEqualTo(44).Active=true;
            button.TouchUpInside+=(_,_)=>action();actions.AddArrangedSubview(button);
        }
        Button(save,submitCaption,()=>Complete(true));
        if(alternate is not null && alternateCaption is not null)
            Button(new HudButton(),alternateCaption,()=>Close(alternate));
        KeyboardDismiss=new HudButton();Button(KeyboardDismiss,"Cancel",()=>Complete(false));
        RefreshValidity();
    }
    private void Label(string text,nfloat size)
        =>content.AddArrangedSubview(new UILabel{Text=text,Lines=0,Font=EoTypography.Body(size),
            TextColor=UIColor.FromRGB(241,220,175)});
    private string[] Values()=>fields.Select(f=>f.Text??"").ToArray();
    private void RefreshValidity()
    {
        var values=Values();save.Enabled=!finished && !checkingName && valid(values);
        for(var i=0;i<fields.Count;i++)
        {
            var message=touched.Contains(i)?definitions[i].Error?.Invoke(values):null;
            errors[i].Text=message;errors[i].Hidden=string.IsNullOrEmpty(message);
        }
        if(nameCheck is not null)nameCheck.Enabled=!finished && !checkingName &&
            Endless.Apple.Protocol.RechargedAccountNameCheck.ValidInput(values[0]);
        ViewIfLoaded?.SetNeedsLayout();
    }
    private async Task CheckName()
    {
        if(checkName is null || checkingName || finished || nameCheck?.Enabled!=true)return;
        var proposed=fields[0].Text??"";checkingName=true;nameResult!.Text="Checking…";RefreshValidity();
        try
        {
            var result=await checkName(proposed,lifetime.Token);
            if(!finished && fields[0].Text==proposed)nameResult.Text=result;
        }
        catch(OperationCanceledException){}
        finally{checkingName=false;if(!finished)RefreshValidity();}
    }
    private void Complete(bool submit)
    {
        if(finished)return;
        var values=Values();
        if(submit && !valid(values))return;
        Close(()=>{if(submit)submitted(values);else canceled?.Invoke();});
    }
    private void Close(Action after)
    {
        if(finished)return;changed?.Invoke(Values());finished=true;lifetime.Cancel();ClearSecrets();save.Enabled=false;
        DismissViewController(false,after);
    }
    internal void ClearSecrets(){foreach(var field in fields)field.Text="";save.Enabled=false;ViewIfLoaded?.EndEditing(true);}
    public override void ViewDidDisappear(bool animated)
    {
        ClearSecrets();base.ViewDidDisappear(animated);
    }
    public override void ViewDidLayoutSubviews()
    {
        base.ViewDidLayoutSubviews();var area=View!.SafeAreaLayoutGuide.LayoutFrame;
        var keyboardTop=View.KeyboardLayoutGuide.LayoutFrame.Y;
        if(keyboardTop>area.Y)area.Height=(nfloat)Math.Min(area.Height,keyboardTop-area.Y);
        var width=Math.Max(1,area.Width-40);
        var actionHeight=actions.SystemLayoutSizeFittingSize(new CGSize(width,0),
            (float)UILayoutPriority.Required,(float)UILayoutPriority.FittingSizeLevel).Height;
        actions.Frame=new CGRect(area.X+20,area.GetMaxY()-16-actionHeight,width,actionHeight);
        scroll.Frame=new CGRect(area.X+20,area.Y+16,width,Math.Max(1,actions.Frame.Y-area.Y-28));
        width=Math.Max(1,width-8);
        var height=content.SystemLayoutSizeFittingSize(new CGSize(width,0),
            (float)UILayoutPriority.Required,(float)UILayoutPriority.FittingSizeLevel).Height;
        content.Frame=new CGRect(0,0,width,height);scroll.ContentSize=new CGSize(width,height+8);
        content.LayoutIfNeeded();
        if(fields.FirstOrDefault(field=>field.IsFirstResponder) is {} focused)
            scroll.ScrollRectToVisible(focused.ConvertRectToView(focused.Bounds,scroll),false);
    }
#if DEBUG
    internal void VerifyPreview(string name,string[] values)
    {
        if(save.Enabled)throw new InvalidOperationException("An empty account form allowed submission.");
        for(var i=0;i<fields.Count;i++)
        {
            if(fields[i].SecureTextEntry!=definitions[i].Secure)throw new InvalidOperationException("Account secret field lost secure entry.");
            if(definitions[i].ContentType is {} contentType && fields[i].TextContentType!=contentType)
                throw new InvalidOperationException("Account AutoFill hint was lost.");
            fields[i].Text=values[i];fields[i].SendActionForControlEvents(UIControlEvent.EditingChanged);
        }
        if(!save.Enabled)throw new InvalidOperationException("Valid synthetic account form was refused.");
        var size=View!.Bounds.Size;
        void Capture(string suffix)
        {
            View.SetNeedsLayout();View.LayoutIfNeeded();content.LayoutIfNeeded();
            if(scroll.ContentSize.Height<content.Frame.Height || fields.Any(f=>f.Bounds.Height<30) ||
                !View.Bounds.Contains(actions.Frame) || actions.Frame.IntersectsWith(scroll.Frame))
                throw new InvalidOperationException("Account fields are clipped by form geometry.");
            using var renderer=new UIGraphicsImageRenderer(View.Bounds.Size);
            using var image=renderer.CreateImage(_=>View.DrawViewHierarchy(View.Bounds,true));
            using var png=image.AsPNG();File.WriteAllBytes($"/tmp/mac-account-{name}-{suffix}.png",png!.ToArray());
        }
        Capture("top");
        scroll.ContentOffset=new CGPoint(0,Math.Max(0,scroll.ContentSize.Height-scroll.Bounds.Height));Capture("bottom");
        View.Bounds=new CGRect(0,0,360,360);scroll.ContentOffset=CGPoint.Empty;Capture("compact");
        scroll.ContentOffset=new CGPoint(0,Math.Max(0,scroll.ContentSize.Height-scroll.Bounds.Height));Capture("compact-bottom");
        View.Bounds=new CGRect(CGPoint.Empty,size);View.SetNeedsLayout();View.LayoutIfNeeded();
        fields[0].Text="";RefreshValidity();
        if(save.Enabled)throw new InvalidOperationException("Invalid edited account form retained submit permission.");
        if(definitions[0].Error is not null && errors[0].Hidden)
            throw new InvalidOperationException("Invalid account field did not display its inline error.");
        fields[0].Text=values[0];RefreshValidity();
        Complete(true);Complete(true);
        if(fields.Any(f=>f.Text?.Length>0) || save.Enabled)
            throw new InvalidOperationException("Account close retained field contents or submission permission.");
    }
    internal void VerifyCancelPreview()=>Complete(false);
#endif
    protected override void Dispose(bool disposing)
    {
        if(disposing){lifetime.Cancel();ClearSecrets();foreach(var image in images)image.Dispose();lifetime.Dispose();}
        base.Dispose(disposing);
    }
}
