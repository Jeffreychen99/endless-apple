#if MACCATALYST
using CoreGraphics;
using Endless.Apple.Protocol;
using Endless.Apple.World;
using UIKit;

namespace Endless.Apple.iOS;

internal sealed class DesktopGuildRegistrationForm(DialogCatalog? labels,WorldGuildWelcome master,
    Action<GuildRegistration> submit,Action closed):DesktopServiceForm(labels)
{
    private UITextField tag=null!,name=null!;
    private UITextView description=null!;
    private UIButton request=null!;
    private bool closing;
    protected override CGSize? MaximumFormSize=>new CGSize(450,460);
    internal void Open(UIViewController host)
    {
        ModalPresentationStyle=UIModalPresentationStyle.OverFullScreen;ModalInPresentation=true;
        host.PresentViewController(this,true,null);
    }
    protected override void Draw()
    {
        View!.BackgroundColor=UIColor.Black.ColorWithAlpha(.45f);
        Label("Register a guild",true);
        Label($"Registration fee: {master.RegistrationFee:N0} Eons. The Guild Master requires {master.RequiredMembers} founding members in the room.");
        tag=Input("Guild tag (2–3 letters)");name=Input("Guild name (4–24 letters)");
        Label("Description");
        description=new UITextView{Font=EoTypography.Body(15),TextColor=UIColor.FromRGB(241,220,175),
            BackgroundColor=UIColor.FromRGB(37,29,20),AccessibilityLabel="Guild description",
            AutocorrectionType=UITextAutocorrectionType.No};
        description.Layer.BorderWidth=1;description.Layer.BorderColor=UIColor.FromRGB(150,115,58).CGColor;
        description.HeightAnchor.ConstraintEqualTo(110).Active=true;content.AddArrangedSubview(description);
        request=Button("Request registration",()=>Finish(true));
        DismissButton("Cancel",()=>Finish(false));
        tag.EditingChanged+=(_,_)=>Review();name.EditingChanged+=(_,_)=>Review();description.Changed+=(_,_)=>Review();
        Review();
    }
    private GuildRegistration Draft()=>new(master,(tag.Text??"").Trim().ToUpperInvariant(),
        (name.Text??"").Trim(),(description.Text??"").Trim());
    private void Review()
    {
        var draft=Draft();
        request.Enabled=!closing && RechargedWorldState.ValidRegistration(draft.Tag,draft.Name,draft.Description);
    }
    internal void Close()=>Finish(false);
    private void Finish(bool accept)
    {
        if(closing || accept && !request.Enabled)return;
        var draft=Draft();closing=true;ViewIfLoaded?.EndEditing(true);
        if(PresentingViewController is not null)DismissViewController(false,null);
        closed();if(accept)submit(draft);
    }
#if DEBUG
    internal void VerifyRegistrationPreview()
    {
        if(request.Enabled)throw new InvalidOperationException("Empty guild registration enabled.");
        tag.Text="SEA";name.Text="Seafarers";description.Text="Ocean exploration";Review();
        if(!request.Enabled)throw new InvalidOperationException("Valid registration rejected.");
        name.Text="Not matching";Review();
        if(request.Enabled)throw new InvalidOperationException("Tag/name mismatch accepted.");
        name.Text="Seafarers";Review();VerifyServicePreview("guild-register");
    }
#endif
}

internal sealed class DesktopGuildFeeForm(DialogCatalog? labels,GuildRegistration quote,
    Action<bool> decide,Action closed):DesktopServiceForm(labels)
{
    private bool closing;
    protected override CGSize? MaximumFormSize=>new CGSize(430,310);
    internal void Open(UIViewController host)
    {
        ModalPresentationStyle=UIModalPresentationStyle.OverFullScreen;ModalInPresentation=true;
        host.PresentViewController(this,true,null);
    }
    protected override void Draw()
    {
        View!.BackgroundColor=UIColor.Black.ColorWithAlpha(.45f);
        Label($"Register {quote.Name} [{quote.Tag}]?",true);
        if(!string.IsNullOrWhiteSpace(quote.ConfirmationText))Label(quote.ConfirmationText);
        Label($"The Guild Master charges {quote.Master.RegistrationFee:N0} Eons to create this guild.");
        Button($"Pay {quote.Master.RegistrationFee:N0} Eons",()=>Finish(true));
        DismissButton("Cancel",()=>Finish(false));
    }
    internal void Close()=>Finish(null);
    private void Finish(bool? pay)
    {
        if(closing)return;closing=true;
        if(PresentingViewController is not null)DismissViewController(false,null);
        closed();if(pay is {} answer)decide(answer);
    }
}
#endif
