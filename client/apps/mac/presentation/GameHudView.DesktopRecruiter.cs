#if MACCATALYST
using Endless.Apple.Protocol;
using UIKit;

namespace Endless.Apple.iOS;

public sealed partial class GameHudView
{
    private DesktopConfirmation? recruiterReview;
    private GuildRecruitmentOffer? displayedApplicant;

    internal void UpdateRecruiterReview(RechargedWorldState world)
    {
        var offer=sceneLocked || world.HumanVerificationRequired || world.Player is not {Hp:>0,Downed:false}?null:world.RecruiterOffer;
        if(!ReferenceEquals(displayedApplicant,offer))CloseRecruiterReview();
        if(offer is null || recruiterReview is not null ||
            Window?.RootViewController is not {} host || host.PresentedViewController is not null)return;
        ShowRecruiterReview(host,offer,accept=>
        {
            if(!world.DecideRecruitment(offer,accept))UpdateWorldMessage("Recruitment request has changed.",true);
        });
    }

    private void ShowRecruiterReview(UIViewController host,GuildRecruitmentOffer offer,Action<bool> decide)
    {
        var fee=dialogs?.Label(226)??"Your guild account will be charged 1000";
        DesktopConfirmation? review=null;
        displayedApplicant=offer;
        void Choose(bool accept)
        {
            decide(accept);
        }
        review=new(dialogs,offer.IsInvitation?"Guild invitation":"Guild recruitment",
            offer.IsInvitation?$"{offer.Name} invites you to join a guild. Joining is free.":
                $"{offer.Name} wants to join your guild.\n\n{fee.TrimEnd('.')} eons if you accept.",
            offer.IsInvitation?"Accept invitation":"Accept member",()=>Choose(true),
            ()=>{recruiterReview=null;displayedApplicant=null;},()=>Choose(false),"Decline");
        recruiterReview=review;
        StopControls();review.Open(host);
    }

    private void CloseRecruiterReview()
    {
        recruiterReview?.Close();recruiterReview=null;displayedApplicant=null;
    }

#if DEBUG
    internal void PreviewRecruiterReview(bool invitation=false)
    {
        Foundation.NSTimer.CreateScheduledTimer(TimeSpan.FromMilliseconds(350),_=>
        {
            if(Window?.RootViewController is {} host)
            {
                ShowRecruiterReview(host,new(71,"Visitor",0,invitation),_=>{});
                recruiterReview?.VerifyServicePreview(invitation?"guild-invitation":"guild-recruiter");
            }
        });
    }
#endif
}
#endif
