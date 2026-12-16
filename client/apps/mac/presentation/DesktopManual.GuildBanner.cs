#if MACCATALYST
using CoreGraphics;
using Endless.Apple.Protocol;
using Endless.Apple.World;
using UIKit;

namespace Endless.Apple.iOS;

internal sealed partial class DesktopManual
{
    private readonly UIButton banner=new HudButton();
    private DesktopGuildBannerEditor? bannerEditor;
    internal Func<WorldGuildInformation,WorldGuildBanner,bool>? SaveBanner {get;set;}

    internal void UpdateBanner(bool available)
    {
        SetControlVisible(banner,showingGuild && available);
        if(banner.Hidden || !ReferenceEquals(bannerEditor?.Profile,shownProfile))CloseBannerEditor();
    }

    private void ReviewBanner()
    {
        if(banner.Hidden || shownProfile is not {Banner:{} initial} profile ||
            Window?.RootViewController is not {} host || host.PresentedViewController is not null)return;
        bannerEditor=new(assetRoot,labels,profile,initial,value=>
        {
            if(SaveBanner?.Invoke(profile,value)!=true)feedback.Text="The guild interaction changed. Reopen the profile.";
        },()=>bannerEditor=null);
        bannerEditor.ModalPresentationStyle=UIModalPresentationStyle.OverFullScreen;
        bannerEditor.ModalInPresentation=true;
        host.PresentViewController(bannerEditor,true,null);
    }

    private void CloseBannerEditor()=>bannerEditor?.Close();
#if DEBUG
    internal void VerifyBannerReview()
    {
        ReviewBanner();
        (bannerEditor??throw new InvalidOperationException("Missing guild banner editor.")).VerifyPreview();
    }
#endif
}

internal sealed class DesktopGuildBannerEditor(string root,DialogCatalog? labels,WorldGuildInformation profile,WorldGuildBanner initial,
    Action<WorldGuildBanner> submit,Action closed):DesktopServiceForm(labels)
{
    private readonly int[] options=[initial.Letter,initial.Shape,initial.Color];
    private readonly UIButton[] previous=new UIButton[3],next=new UIButton[3];
    private UIButton save=null!;
    private DesktopGuildEmblem emblem=null!;
    private bool closing;
    internal WorldGuildInformation Profile=>profile;
    protected override CGSize? MaximumFormSize=>new CGSize(430,410);

    protected override void Draw()
    {
        View!.BackgroundColor=UIColor.Black.ColorWithAlpha(.45f);
        Label($"Guild banner [{profile.Tag}]",true);
        emblem=new DesktopGuildEmblem(root);
        emblem.Update(profile.Tag,initial);content.AddArrangedSubview(emblem);
        AddOption(0,"Emblem symbol",initial.Letter,WorldGuildBanner.MaxLetter);
        AddOption(1,"Banner design",initial.Shape,WorldGuildBanner.MaxShape);
        AddOption(2,"Banner outline",initial.Color,WorldGuildBanner.MaxColor);
        save=Button("Save banner",Save);save.Enabled=false;
        DismissButton("Cancel",Close);
    }

    private void AddOption(int index,string title,int value,int maximum)
    {
        var label=Label($"{title} {value+1}");
        content.RemoveArrangedSubview(label);label.RemoveFromSuperview();
        var row=new UIStackView{Axis=UILayoutConstraintAxis.Horizontal,Spacing=8,Alignment=UIStackViewAlignment.Center};
        row.AddArrangedSubview(label);content.AddArrangedSubview(row);
        previous[index]=Button("−",()=>Adjust(-1),row);next[index]=Button("+",()=>Adjust(1),row);
        previous[index].AccessibilityLabel=$"Previous {title.ToLowerInvariant()}";
        next[index].AccessibilityLabel=$"Next {title.ToLowerInvariant()}";
        previous[index].WidthAnchor.ConstraintEqualTo(44).Active=true;
        next[index].WidthAnchor.ConstraintEqualTo(44).Active=true;
        Update();
        void Adjust(int delta)
        {
            options[index]=Math.Clamp(options[index]+delta,0,maximum);
            Update();emblem.Update(profile.Tag,Selected);save.Enabled=!closing && Selected!=initial;
        }
        void Update()
        {
            var choice=options[index];
            label.Text=$"{title} {choice+1}";
            previous[index].Enabled=choice>0;next[index].Enabled=choice<maximum;
        }
    }

    private WorldGuildBanner Selected=>new(options[0],options[1],options[2]);
    private void Save()
    {
        if(closing || !save.Enabled)return;
        var selection=Selected;
        Close();submit(selection);
    }

#if DEBUG
    internal void VerifyPreview()
    {
        if(save.Enabled)throw new InvalidOperationException("Unchanged banner can be saved.");
        for(var i=0;i<options.Length;i++)
        {
            next[i].SendActionForControlEvents(UIControlEvent.TouchUpInside);
            if(!save.Enabled || options[i]!=1 || !previous[i].Enabled)
                throw new InvalidOperationException("A changed banner cannot be saved.");
            previous[i].SendActionForControlEvents(UIControlEvent.TouchUpInside);
            if(options[i]!=0 || previous[i].Enabled)throw new InvalidOperationException("Banner bounds are wrong.");
        }
        if(save.Enabled)throw new InvalidOperationException("Returning to the original banner can be saved.");
        VerifyServicePreview("guild-banner");
        Console.WriteLine("Offline guild banner controls passed.");
    }
#endif

    internal void Close()
    {
        if(closing)return;
        closing=true;
        if(PresentingViewController is not null)DismissViewController(false,null);
        closed();
    }
}
#endif
