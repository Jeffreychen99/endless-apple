#if MACCATALYST
using CoreGraphics;
using UIKit;
using Endless.Apple.Protocol;
using Endless.Apple.World;
namespace Endless.Apple.iOS;

internal sealed class DesktopWedding(RechargedWorldState world,WeddingPrompt prompt,DialogCatalog? dialogs):DesktopServiceForm(dialogs)
{
    internal WeddingPrompt Prompt=>prompt;
    private UIButton? submit;
    private UILabel? notice;
    private UITextField? partner;
    protected override void Draw()
    {
        Clear();
        Label(DialogTitle(112,"Wedding ceremony"),true);
        switch(prompt.Step)
        {
            case WeddingStep.Priest:
                Label(DialogText(112,"Ask the priest to perform a wedding ceremony."));
                partner=Input("Partner’s name");partner.AutocapitalizationType=UITextAutocapitalizationType.None;break;
            case WeddingStep.Invitation:
                Label(prompt.Partner+Caption(320," wants to marry you. Do you accept?"));break;
            case WeddingStep.Vows:
                Label(DialogText(116,"Do you accept this marriage?"));break;
        }
        string action=prompt.Step switch{WeddingStep.Priest=>"Request ceremony",
            WeddingStep.Invitation=>"Accept invitation",_=>"Accept marriage"};
        submit=Button(action,()=>
        {
            if(!world.SubmitWedding(prompt,partner?.Text?.Trim()??""))
            {if(notice is not null)notice.Text="The wedding request is unavailable. Check the partner name.";return;}
            Refresh();
        });
        notice=Label("");DismissButton(prompt.Step is WeddingStep.Invitation or WeddingStep.Vows?"Decline":"Close",()=>
        {world.CloseWedding();DismissViewController(false,null);});
        PreferredContentSize=new CGSize(410,290);View!.SetNeedsLayout();Refresh();
    }
    internal void Refresh()
    {
        if(!IsViewLoaded)return;
        if(submit is not null)submit.Enabled=!world.WeddingPending;
        if(notice is not null)notice.Text=world.WeddingPending?"Waiting for the priest…":"";
    }
}
public sealed partial class GameHudView
{
    private (WeddingPrompt Prompt,UIViewController View,Action Refresh,Action? CloseReview)? ceremonyForm;
    internal void UpdateWedding(RechargedWorldState world)
    {
        var prompt=sceneLocked || world.HumanVerificationRequired?null:world.Wedding;
        if(ceremonyForm is {} prior)
        {
            if(ReferenceEquals(prompt,prior.Prompt)){prior.Refresh();return;}
            ceremonyForm=null;prior.CloseReview?.Invoke();prior.View.DismissViewController(false,()=>
            {prior.View.Dispose();if(prompt is not null && ReferenceEquals(prompt,world.Wedding))UpdateWedding(world);});return;
        }
        if(prompt is null || Window?.RootViewController is not {} host || host.PresentedViewController is not null)return;
        if(prompt.Step==WeddingStep.Options)
        {
            var checklist=new DesktopWeddingChecklist(desktopAssetRoot,dialogs,prompt,
                flags=>world.CanSubmitWeddingOptions(prompt,flags),flags=>world.SubmitWedding(prompt,choices:flags),world.CloseWedding)
                {ModalPresentationStyle=UIModalPresentationStyle.OverFullScreen,ModalInPresentation=true};
            ceremonyForm=(prompt,checklist,checklist.Refresh,checklist.CloseReview);
        }
        else
        {
            var service=new DesktopWedding(world,prompt,dialogs)
                {ModalPresentationStyle=UIModalPresentationStyle.FormSheet,ModalInPresentation=true,PreferredContentSize=new CGSize(410,290)};
            ceremonyForm=(prompt,service,service.Refresh,null);
        }
        StopControls();host.PresentViewController(ceremonyForm.Value.View,false,null);
    }
    internal string? WeddingMessage(RechargedWorldState world)=>world.WeddingNotice??
        (world.WeddingDialog is {} id?dialogs?.Find(id)?.Text:null);
}
#endif
