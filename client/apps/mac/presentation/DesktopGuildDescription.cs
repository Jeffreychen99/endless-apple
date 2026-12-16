#if MACCATALYST
using CoreGraphics;
using Endless.Apple.Protocol;
using Endless.Apple.World;
using UIKit;

namespace Endless.Apple.iOS;

internal sealed class DesktopGuildDescription(DialogCatalog? labels,GuildDescriptionDraft draft,
    Action<string?> decide,Action closed):DesktopServiceForm(labels)
{
    private UITextView text=null!;
    private UILabel count=null!;
    private UIButton save=null!;
    private bool closing;
    protected override CGSize? MaximumFormSize=>new CGSize(450,360);
    internal void Open(UIViewController host)
    {
        ModalPresentationStyle=UIModalPresentationStyle.OverFullScreen;ModalInPresentation=true;
        host.PresentViewController(this,true,null);
    }
    protected override void Draw()
    {
        View!.BackgroundColor=UIColor.Black.ColorWithAlpha(.45f);
        Label($"Guild description [{draft.Tag.Trim()}]",true);
        text=new UITextView{Text=draft.Text,Font=EoTypography.Body(15),TextColor=UIColor.FromRGB(241,220,175),
            BackgroundColor=UIColor.FromRGB(37,29,20),AccessibilityLabel="Guild description",
            AutocorrectionType=UITextAutocorrectionType.No};
        text.Layer.BorderWidth=1;text.Layer.BorderColor=UIColor.FromRGB(150,115,58).CGColor;
        text.HeightAnchor.ConstraintEqualTo(150).Active=true;content.AddArrangedSubview(text);
        count=Label("");save=Button("Save",()=>Finish(true));
        DismissButton("Cancel",()=>Finish(false));text.Changed+=(_,_)=>Review();Review();
    }
    private void Review()
    {
        var value=text.Text??"";
        count.Text=$"{value.Length} / 240 characters";
        save.Enabled=!closing && value!=draft.Text && RechargedWorldState.ValidGuildDescription(value);
    }
    internal void Close()=>Finish(null);
    private void Finish(bool? accept)
    {
        if(closing || accept==true && !save.Enabled)return;closing=true;
        var value=text?.Text??"";ViewIfLoaded?.EndEditing(true);
        if(PresentingViewController is not null)DismissViewController(false,null);
        closed();if(accept is {} answer)decide(answer?value:null);
    }
#if DEBUG
    internal void VerifyDescriptionPreview()
    {
        if(save.Enabled)throw new InvalidOperationException("Unchanged description enabled.");
        text.Text=new string('x',241);Review();
        if(save.Enabled)throw new InvalidOperationException("Oversized description enabled.");
        text.Text="An ocean exploration guild.\nAll members welcome.";Review();
        if(save.Enabled)throw new InvalidOperationException("Control characters accepted in guild description.");
        text.Text="An ocean exploration guild. All members welcome.";Review();
        if(!save.Enabled)throw new InvalidOperationException("Valid wrapped description rejected.");
        VerifyServicePreview("guild-description");
    }
#endif
}

#endif
