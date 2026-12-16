#if MACCATALYST
using CoreGraphics;
using Endless.Apple.Protocol;
using Endless.Apple.World;
using Foundation;
using UIKit;

namespace Endless.Apple.iOS;

internal sealed class DesktopCharacterDesigner:DesktopDialogController
{
    private readonly WorldArtwork artwork;
    private readonly Func<NewCharacterDraft,bool>? submit;
    private readonly CharacterCreationLimits limits;
    internal DesktopCharacterDesigner(WorldArtwork artwork,CharacterCreationLimits limits,Func<NewCharacterDraft,bool>? submit=null)
    {
        this.artwork=artwork;this.limits=limits;this.submit=submit;
        ModalPresentationStyle=UIModalPresentationStyle.FormSheet;
        PreferredContentSize=new CGSize(720,408);
    }
    // Gfx001/20 is the official 465x257 Recharged character creation dialog.
    private readonly UIView board=new();
    private readonly UIImageView background=new(),preview=new(){ContentMode=UIViewContentMode.ScaleAspectFit};
    private readonly UITextField name=new(){AccessibilityLabel="Character name",Placeholder="Name",
        TextColor=UIColor.FromRGB(245,227,182),AutocorrectionType=UITextAutocorrectionType.No,
        AutocapitalizationType=UITextAutocapitalizationType.None,ReturnKeyType=UIReturnKeyType.Done};
    private readonly List<(UIView View,CGRect Rect)> regions=[];
    private readonly UIButton[] colors=new UIButton[12];
    private readonly UILabel skin=Label(),hair=Label();
    private readonly UIButton gender=new HudButton();
    private UIImage? portrait;
    private readonly UIButton iron=new HudButton(),survival=new HudButton(),save=new HudButton();
    private bool ironMode,survivalMode,pending;
    private NewCharacterDraft Draft=>new(name.Text?.Trim()??"",draft.Gender,draft.Skin,draft.HairStyle,draft.HairColor,ironMode,survivalMode);
    private WorldActor draft=new(0,"",0,0,0,0,0,0,0,0,0,Array.Empty<int>());

    public override void ViewDidLoad()
    {
        base.ViewDidLoad();
        View!.BackgroundColor=UIColor.FromRGB(42,34,24);View.AddSubview(board);
        var art=new DesktopLoginArt(ClientBundle.WorldAssets);
        background.Image=art.Crop(20,0,0,465,257);
        background.Layer.MagnificationFilter=CoreAnimation.CALayer.FilterNearest;
        board.AddSubview(background);
        void Place(UIView view,int x,int y,int w,int h)
        {board.AddSubview(view);regions.Add((view,new CGRect(x,y,w,h)));}
        gender.TouchUpInside+=(_,_)=>Change(0,1);gender.AccessibilityLabel="Change gender";
        Place(gender,34,25,38,37);
        name.ShouldChangeCharacters=(_,range,replacement)=>(name.Text?.Length??0)-range.Length+replacement.Length<=limits.MaxNameLength;
        name.ShouldReturn=_=>{name.ResignFirstResponder();return true;};Place(name,118,35,144,26);
        Place(Arrow("‹",()=>Change(1,-1)),36,82,36,26);Place(skin,74,82,201,26);Place(Arrow("›",()=>Change(1,1)),276,82,36,26);
        Place(Arrow("‹",()=>Change(2,-1)),36,122,36,40);Place(hair,74,122,201,40);Place(Arrow("›",()=>Change(2,1)),276,122,36,40);
        for(int i=0;i<colors.Length;i++)
        {
            var index=i;var b=colors[i]=new HudButton();b.AccessibilityLabel=$"Hair color {i+1}";
            b.TouchUpInside+=(_,_)=>{draft=draft with{HairColor=index};Render();};
            Place(b,44+i*22,164,21,21);
        }
        preview.UserInteractionEnabled=true;preview.AccessibilityLabel="Rotate character";
        preview.Layer.MagnificationFilter=CoreAnimation.CALayer.FilterNearest;
        preview.AddGestureRecognizer(new UITapGestureRecognizer(()=>{draft=draft with{Direction=(draft.Direction+1)%4};Render();}));
        Place(preview,350,49,100,110);
        var back=Arrow("Back to characters",()=>DismissViewController(true,null));back.SetBackgroundImage(art.BlankPlaque(),UIControlState.Normal);
        KeyboardDismiss=back;Place(back,35,214,130,27);
        void Mode(UIButton button,string title,Action toggle)
        {
            button.SetTitle(title,UIControlState.Normal);
            button.TouchUpInside+=(_,_)=>{toggle();Render();};
            button.SetTitleColor(UIColor.FromRGB(247,226,176),UIControlState.Normal);
        }
        Mode(iron,"Iron mode",()=>ironMode=!ironMode);Mode(survival,"Survival",()=>survivalMode=!survivalMode);
        Place(iron,35,191,90,22);Place(survival,130,191,95,22);
        save.SetTitle("Create character",UIControlState.Normal);save.SetBackgroundImage(art.BlankPlaque(),UIControlState.Normal);
        save.TouchUpInside+=(_,_)=>ConfirmCreation();Place(save,266,214,158,27);
        name.EditingChanged+=(_,_)=>UpdateSave();
        Render();
    }
    public override void ViewDidLayoutSubviews()
    {
        base.ViewDidLayoutSubviews();
        var area=View!.SafeAreaLayoutGuide.LayoutFrame;
        var scale=Math.Min(2,Math.Min((area.Width-24)/465,(area.Height-24)/257));
        if(scale<=0)return;
        board.Frame=new CGRect(area.GetMidX()-465*scale/2,area.GetMidY()-257*scale/2,465*scale,257*scale);
        background.Frame=board.Bounds;
        foreach(var (v,r) in regions)
        {
            v.Frame=new CGRect(r.X*scale,r.Y*scale,r.Width*scale,r.Height*scale);
            if(v is UILabel label)label.Font=EoTypography.Body((nfloat)(13*scale));
            if(v is UIButton button && button.TitleLabel is {} title)title.Font=EoTypography.Body((nfloat)(13*scale));
        }
        name.Font=EoTypography.Body((nfloat)(13*scale));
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
        var alert=new DesktopConfirmation(null,"Choose another name",reason,"Edit name",()=>
        {
            if(reopen())save.SetTitle("Opening…",UIControlState.Normal);
            else PresentingViewController?.DismissViewController(true,null);
        },()=>{},()=>PresentingViewController?.DismissViewController(true,null),"Back to characters");
        void Show()
        {
            if(ViewIfLoaded?.Window is not null && !IsBeingDismissed)alert.Open(this);
        }
        // A local server can answer while the Create confirmation is still dismissing.
        if(PresentedViewController is {} confirmation)confirmation.DismissViewController(false,Show);
        else Show();
    }
    internal void ResumeNaming()
    {
        pending=false;board.UserInteractionEnabled=true;ModalInPresentation=false;
        save.SetTitle("Create character",UIControlState.Normal);UpdateSave();
        name.BecomeFirstResponder();name.SelectAll(null);
    }
#if DEBUG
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
        new DesktopConfirmation(null,"Create character",message,"Create",()=>
        {
            if(!submit(value))return;
            pending=true;board.UserInteractionEnabled=false;ModalInPresentation=true;
            save.SetTitle("Creating…",UIControlState.Normal);UpdateSave();
        },()=>{}).Open(this);
    }
    private void Render()
    {
        iron.SetTitle((ironMode?"☑ ":"☐ ")+"Iron mode",UIControlState.Normal);
        survival.SetTitle((survivalMode?"☑ ":"☐ ")+"Survival",UIControlState.Normal);
        UpdateSave();
        gender.SetTitle(draft.Gender==1?"M":"F",UIControlState.Normal);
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
    protected override void Dispose(bool disposing){if(disposing)portrait?.Dispose();base.Dispose(disposing);}
}
#endif
