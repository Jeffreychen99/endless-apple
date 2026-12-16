#if MACCATALYST
using UIKit;
using Endless.Apple.Protocol;

namespace Endless.Apple.iOS;

internal sealed partial class DesktopManual
{
    private readonly UITextView founderUpdates=new(){Editable=false,Hidden=true,Selectable=true,
        BackgroundColor=UIColor.FromRGB(68,53,38),TextColor=UIColor.FromRGB(248,224,178),Font=EoTypography.Body(17),
        TextContainerInset=new UIEdgeInsets(18,18,18,18)};
    private GuildFormationWait? shownFormation;
    internal void UpdateFormationWait(GuildFormationWait? wait)
    {
        if(!showingGuild || Hidden)wait=null;
        if(ReferenceEquals(shownFormation,wait))return;
        shownFormation=wait;founderUpdates.Hidden=wait is null;
        if(wait is null){founderUpdates.Text=null;return;}
        BringSubviewToFront(founderUpdates);
        var instruction=(labels?.Label(223)??"Please wait for all %NEEDED% needed members to join.")
            .Replace("%NEEDED%",wait.RequiredMembers.ToString());
        founderUpdates.Text=$"{wait.Name}\n\n{instruction}\n\n{string.Join("\n",wait.Updates)}";
    }

    private readonly UIButton register=new HudButton();
    private WorldGuildWelcome? founderMaster;
    private GuildRegistration? shownQuote;
    private DesktopGuildRegistrationForm? founderDialog;
    private DesktopGuildFeeForm? founderFee;
    internal Func<GuildRegistration,bool>? BeginRegistration {get;set;}
    internal Func<GuildRegistration,bool,bool>? DecideRegistration {get;set;}

    internal void UpdateFounder(WorldGuildWelcome? master,bool canStart,GuildRegistration? quote)
    {
        if(!ReferenceEquals(founderMaster,master)){CloseFounderDialog();founderMaster=master;}
        SetControlVisible(register,showingGuild && canStart);
        if(ReferenceEquals(shownQuote,quote))return;
        CloseFounderDialog();
        if(quote is null || Hidden || !showingGuild || Window?.RootViewController is not {} host || host.PresentedViewController is not null)return;
        shownQuote=quote;
        founderFee=new(labels,quote,pay=>
        {
            if(DecideRegistration?.Invoke(quote,pay)!=true)feedback.Text="The registration request changed.";
        },()=>founderFee=null);
        founderFee.Open(host);
    }

    internal void ShowRegistrationForm()
    {
        if(founderMaster is not {} master || register.Hidden || Window?.RootViewController is not {} host || host.PresentedViewController is not null)return;
        founderDialog=new(labels,master,draft=>
        {
            if(BeginRegistration?.Invoke(draft)!=true)feedback.Text="The registration request changed.";
        },()=>founderDialog=null);
        founderDialog.Open(host);
    }
    private void CloseFounderDialog()
    {
        founderDialog?.Close();founderFee?.Close();shownQuote=null;
    }
#if DEBUG
    internal void VerifyFounderForm(bool confirm)
    {
        if(confirm)(founderFee??throw new InvalidOperationException("Missing guild fee confirmation.")).VerifyServicePreview("guild-fee");
        else (founderDialog??throw new InvalidOperationException("Missing registration form.")).VerifyRegistrationPreview();
    }
#endif
}
#endif
