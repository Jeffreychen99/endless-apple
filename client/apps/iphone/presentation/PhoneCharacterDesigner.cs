using CoreGraphics;
using Endless.Apple.Protocol;
using Endless.Apple.World;
using Foundation;
using UIKit;

namespace Endless.Apple.iOS;

internal sealed class PhoneCharacterDesigner:DesktopDialogController
{
    private readonly WorldArtwork artwork;
    private readonly Func<NewCharacterDraft,bool>? submit;
    private readonly CharacterCreationLimits limits;
    internal PhoneCharacterDesigner(WorldArtwork artwork,CharacterCreationLimits limits,Func<NewCharacterDraft,bool>? submit=null)
    {
        this.artwork=artwork;this.limits=limits;this.submit=submit;
        ModalPresentationStyle=UIModalPresentationStyle.FormSheet;
        PreferredContentSize=new CGSize(720,408);
    }
    // Portrait touch layout; the shared renderer supplies the actual character appearance.
    private readonly UIView board=new();
    private readonly UIImageView background=new(),preview=new(){ContentMode=UIViewContentMode.ScaleAspectFit};
    private readonly UITextField name=new(){AccessibilityLabel="Character name",Placeholder="Name",
        TextColor=UIColor.FromRGB(245,227,182),AutocorrectionType=UITextAutocorrectionType.No,
        AutocapitalizationType=UITextAutocapitalizationType.None,ReturnKeyType=UIReturnKeyType.Done};
    private readonly UIButton[] colors=new UIButton[12];
    private readonly UILabel skin=Label(),hair=Label();
    private readonly UIButton gender=new HudButton();
    private UIImage? portrait;
    private readonly ModeToggle iron=new("Iron mode"),survival=new("Survival");
    private readonly UIButton save=new HudButton();
    private bool ironMode,survivalMode,pending;
    private NewCharacterDraft Draft=>new(name.Text?.Trim()??"",draft.Gender,draft.Skin,draft.HairStyle,draft.HairColor,ironMode,survivalMode);
    private WorldActor draft=new(0,"",0,0,0,0,0,0,0,0,0,Array.Empty<int>());

    private readonly UIScrollView scroll=new(){KeyboardDismissMode=UIScrollViewKeyboardDismissMode.OnDrag};
    private readonly UIStackView content=new(){Axis=UILayoutConstraintAxis.Vertical,Spacing=10};
    private UIImage? panel,plaque,controlPlaque;
    public override void ViewDidLoad()
    {
        base.ViewDidLoad();
        var art=new DesktopLoginArt(ClientBundle.WorldAssets);
        panel=art.CleanPanel();plaque=art.BlankPlaque();controlPlaque=art.BlankPlaque(control:true);
        background.Image=panel;View!.AddSubview(background);View.AddSubview(scroll);
        scroll.AddSubview(board);board.AddSubview(content);
        void Add(UIView v,int height=44){v.HeightAnchor.ConstraintEqualTo(height).Active=true;content.AddArrangedSubview(v);}
        void Style(UIButton b,bool control=false){b.SetBackgroundImage(control?controlPlaque:plaque,UIControlState.Normal);EoTypography.StyleAction(b,16);b.TitleLabel.AdjustsFontSizeToFitWidth=true;b.TitleLabel.MinimumScaleFactor=.7f;b.SetTitleColor(UIColor.FromRGB(244,223,174),UIControlState.Normal);}
        var title=Label();title.Text="Create character";title.Font=EoTypography.Body(22);Add(title);
        preview.UserInteractionEnabled=true;preview.AccessibilityLabel="Rotate character preview";
        preview.Layer.MagnificationFilter=CoreAnimation.CALayer.FilterNearest;
        preview.AddGestureRecognizer(new UITapGestureRecognizer(()=>{draft=draft with{Direction=(draft.Direction+1)%4};Render();}));Add(preview,130);
        var nameHint=Label();nameHint.Text=$"Name: 1–{limits.MaxNameLength} letters or numbers";nameHint.Font=EoTypography.Body(14);Add(nameHint,24);
        name.Font=EoTypography.Body(18);name.BackgroundColor=UIColor.FromRGB(37,29,20);
        name.Layer.BorderWidth=1;name.Layer.BorderColor=UIColor.FromRGB(150,115,58).CGColor;
        name.LeftView=new UIView(new CGRect(0,0,8,44));name.LeftViewMode=UITextFieldViewMode.Always;
        name.AccessibilityIdentifier="new-character-name";
        name.ShouldChangeCharacters=(_,range,replacement)=>(name.Text?.Length??0)-range.Length+replacement.Length<=limits.MaxNameLength && replacement.All(char.IsAsciiLetterOrDigit);
        name.ShouldReturn=_=>{name.ResignFirstResponder();return true;};
        name.EditingDidBegin+=(_,_)=>scroll.ScrollRectToVisible(name.ConvertRectToView(name.Bounds,scroll),true);
        name.EditingChanged+=(_,_)=>UpdateSave();Add(name);
        gender.TouchUpInside+=(_,_)=>Change(0,1);gender.AccessibilityLabel="Change gender";Style(gender);Add(gender);
        void Choice(UILabel label,int field,string caption)
        {
            label.Font=EoTypography.Body(16);
            var row=new UIStackView{Axis=UILayoutConstraintAxis.Horizontal,Spacing=8};
            foreach(var delta in new[]{-1,1})
            {
                var button=Arrow(delta<0?"‹":"›",()=>Change(field,delta));Style(button,true);
                button.AccessibilityLabel=(delta<0?"Previous ":"Next ")+caption;
                button.WidthAnchor.ConstraintEqualTo(48).Active=true;
                if(delta>0)row.AddArrangedSubview(label);row.AddArrangedSubview(button);
            }
            Add(row);
        }
        Choice(skin,1,"skin");Choice(hair,2,"hair style");
        var colorLabel=Label();colorLabel.Text="Hair color";colorLabel.Font=EoTypography.Body(16);Add(colorLabel,24);
        for(int rowIndex=0;rowIndex<2;rowIndex++)
        {
            var row=new UIStackView{Axis=UILayoutConstraintAxis.Horizontal,Spacing=4,Distribution=UIStackViewDistribution.FillEqually};
            for(int column=0;column<6;column++)
            {
                int index=rowIndex*6+column;var button=colors[index]=new HudButton{IsTextAction=false};
                button.SetBackgroundImage(controlPlaque,UIControlState.Normal);button.TitleLabel!.Font=EoTypography.Body(16);
                button.SetTitleColor(UIColor.FromRGB(244,223,174),UIControlState.Normal);
                button.SetTitleColor(UIColor.FromRGB(148,128,90),UIControlState.Disabled);
                button.SetTitle((index+1).ToString(),UIControlState.Normal);button.AccessibilityLabel=$"Hair color {index+1}";
                button.TouchUpInside+=(_,_)=>{draft=draft with{HairColor=index};Render();};row.AddArrangedSubview(button);
            }
            Add(row);
        }
        Style(iron);Style(survival);iron.TouchUpInside+=(_,_)=>{ironMode=!ironMode;Render();};
        survival.TouchUpInside+=(_,_)=>{survivalMode=!survivalMode;Render();};Add(iron);Add(survival);
        Style(save);save.SetTitle("Create character",UIControlState.Normal);save.TouchUpInside+=(_,_)=>ConfirmCreation();Add(save);
        var back=Arrow("Back to characters",()=>DismissViewController(true,null));Style(back);KeyboardDismiss=back;Add(back);
        Render();
    }
    public override void ViewDidLayoutSubviews()
    {
        base.ViewDidLayoutSubviews();background.Frame=View!.Bounds;
        var area=View.SafeAreaLayoutGuide.LayoutFrame;var keyboardTop=View.KeyboardLayoutGuide.LayoutFrame.Y;
        if(keyboardTop>area.Y)area.Height=(nfloat)Math.Min(area.Height,keyboardTop-area.Y);
        scroll.Frame=area;var width=Math.Max(1,area.Width-32);
        var height=content.SystemLayoutSizeFittingSize(new CGSize(width,0),(float)UILayoutPriority.Required,(float)UILayoutPriority.FittingSizeLevel).Height;
        board.Frame=new CGRect(16,0,width,height+24);content.Frame=new CGRect(0,12,width,height);
        scroll.ContentSize=new CGSize(area.Width,height+24);content.LayoutIfNeeded();
        if(name.IsFirstResponder)scroll.ScrollRectToVisible(name.ConvertRectToView(name.Bounds,scroll),false);
    }
    private static UILabel Label()=>new(){TextAlignment=UITextAlignment.Center,TextColor=UIColor.FromRGB(244,223,174)};
    private static UIButton Arrow(string label,Action action)
    {
        var button=new HudButton();button.SetTitle(label,UIControlState.Normal);
        button.SetTitleColor(UIColor.FromRGB(244,223,174),UIControlState.Normal);
        button.TouchUpInside+=(_,_)=>action();return button;
    }
    private bool HasHair(WorldActor appearance)
    {
        if(appearance.HairStyle==0)return true;
        var layer=CharacterAppearance.Standing(appearance).FirstOrDefault(l=>l.Archive is 12 or 13);
        return layer is not null && artwork.Archive(layer.Archive).BitmapSize(layer.Graphic) is not null;
    }
    private void Change(int field,int delta)
    {
        if(field==0)
        {
            draft=draft with{Gender=1-draft.Gender};
            if(!HasHair(draft))draft=draft with{HairStyle=0};
        }
        else if(field==1)
        {
            var count=Math.Min(limits.SkinCount,Math.Clamp((artwork.Archive(11).BitmapSize(1)?.Height??58)/58,0,16));
            if(count<=0)return;
            draft=draft with{Skin=(draft.Skin+delta+count)%count};
        }
        else
        {
            int count=1+Math.Min(300,limits.HairStyles);
            for(var i=1;i<=count;i++)
            {
                var option=draft with{HairStyle=(draft.HairStyle+count+delta*i)%count};
                if(HasHair(option)){draft=option;break;}
            }
        }
        Render();
    }
    internal void ReviewRejectedName(string reason,Func<bool> reopen)
    {
        var alert=new DesktopAccountForm("Choose another name",reason,[],"Edit name",_=>true,_=>
        {
            if(reopen())save.SetTitle("Opening…",UIControlState.Normal);
            else DismissViewController(true,null);
        },()=>DismissViewController(true,null));
        void Show(){if(ViewIfLoaded?.Window is not null && !IsBeingDismissed)PresentViewController(alert,true,null);}
        if(PresentedViewController is {} confirmation)confirmation.DismissViewController(false,Show);else Show();
    }
    internal void ResumeNaming()
    {
        pending=false;board.UserInteractionEnabled=true;ModalInPresentation=false;
        save.SetTitle("Create character",UIControlState.Normal);UpdateSave();
        name.BecomeFirstResponder();name.SelectAll(null);
    }
#if DEBUG
    internal void PreviewStyle(UIImage frame,UIImage action,UIImage control,bool bottom)
    {
        background.Image=frame;name.Text="Traveler";ironMode=true;Render();
        void Material(UIView view)
        {
            if(view is UIButton b)b.SetBackgroundImage(colors.Contains(b) || b.Title(UIControlState.Normal) is "‹" or "›"?control:action,UIControlState.Normal);
            foreach(var child in view.Subviews)Material(child);
        }
        Material(board);ViewDidLayoutSubviews();content.LayoutIfNeeded();
        scroll.ContentOffset=new CGPoint(0,bottom?Math.Max(0,scroll.ContentSize.Height-scroll.Bounds.Height):0);
    }
    internal void PreviewNameCorrection(bool resume)
    {
        name.Text="Example";Change(0,1);Change(1,1);Change(2,1);
        ironMode=true;survivalMode=true;Render();
        var original=Draft;
        pending=true;board.UserInteractionEnabled=false;ModalInPresentation=true;UpdateSave();
        if(resume)
        {
            ResumeNaming();
            if(Draft!=original || pending || !board.UserInteractionEnabled || ModalInPresentation ||
                name.SelectedTextRange is not {} range || name.TextInRange(range)!=original.Name)
                throw new InvalidOperationException("Character draft was lost while correcting the name.");
        }
        else ReviewRejectedName("That character name is already taken. Choose another name.",()=>
        {
            BeginInvokeOnMainThread(ResumeNaming);return true;
        });
    }
#endif
    private void UpdateSave()=>save.Enabled=!pending && submit is not null && limits.Allows(Draft);
    private void ConfirmCreation()
    {
        var value=Draft;
        if(!limits.Allows(value) || submit is null || pending)return;
        var message=$"Create {value.Name}?" +
            (value.Iron?" Iron mode restricts trading and picking up other players’ items.":"")+
            (value.Survival?" Survival tracks whether an NPC has defeated this character.":"");
        if(PresentedViewController is not null)return;
        var alert=new DesktopAccountForm("Create character",message,[],"Create",_=>true,_=>
        {
            if(!submit(value))return;
            pending=true;board.UserInteractionEnabled=false;ModalInPresentation=true;
            save.SetTitle("Creating…",UIControlState.Normal);UpdateSave();
        });
        PresentViewController(alert,true,null);
    }
    private void Render()
    {
        iron.SetChecked(ironMode);survival.SetChecked(survivalMode);
        UpdateSave();
        gender.SetTitle(draft.Gender==1?"Male":"Female",UIControlState.Normal);
        gender.AccessibilityValue=draft.Gender==1?"Male":"Female";
        skin.Text=$"Skin {draft.Skin+1}";hair.Text=draft.HairStyle==0?"No hair":$"Hair style {draft.HairStyle}";
        for(var i=0;i<colors.Length;i++)
        {
            var button=colors[i];button.Enabled=HasHair(draft with{HairColor=i});
            button.Selected=i==draft.HairColor;button.Layer.BorderWidth=button.Selected?2:0;
            button.Layer.BorderColor=UIColor.FromRGB(251,230,173).CGColor;
        }
        using var data=NSData.FromArray(WorldRenderer.Png(WorldRenderer.Portrait(draft,artwork)));
        var image=UIImage.LoadFromData(data);preview.Image=image;portrait?.Dispose();portrait=image;
    }
    // The body atlas contains the original pixel checkboxes; the action font does not.
    // Keep the indicator separate so the approved decorative caption never falls back.
    private sealed class ModeToggle:HudButton
    {
        private readonly UILabel indicator=new(){Font=EoTypography.Body(22),
            TextColor=UIColor.FromRGB(244,223,174),TextAlignment=UITextAlignment.Center,
            UserInteractionEnabled=false,IsAccessibilityElement=false};
        internal ModeToggle(string caption)
        {
            SetTitle(caption,UIControlState.Normal);AccessibilityLabel=caption;
            ContentEdgeInsets=new UIEdgeInsets(0,40,0,12);AddSubview(indicator);SetChecked(false);
        }
        internal void SetChecked(bool value)
        {indicator.Text=value?"☑":"☐";AccessibilityValue=value?"On":"Off";}
        public override void LayoutSubviews()
        {base.LayoutSubviews();indicator.Frame=new CGRect(12,0,24,Bounds.Height);}
    }
    protected override void Dispose(bool disposing){if(disposing){portrait?.Dispose();panel?.Dispose();plaque?.Dispose();controlPlaque?.Dispose();}base.Dispose(disposing);}
}
