#if MACCATALYST
using CoreGraphics;
using Endless.Apple.Protocol;
using Endless.Apple.World;
using UIKit;
namespace Endless.Apple.iOS;

internal sealed class DesktopMarriageOffice(RechargedWorldState world,MarriageOffice office,DialogCatalog? dialogs):DesktopServiceForm(dialogs)
{
    internal MarriageOffice Offer=>office;
    private MarriageService? service;
    private UITextField? partner;
    private UIButton? confirm;
    private UILabel? status;
    private bool submitted;
    protected override void Draw()
    {
        Clear();confirm=null;partner=null;Label(Caption(321,"Registration service"),true);
        if(service is {} choice)
        {
            bool marry=choice==MarriageService.Approval;
            Label(Caption(marry?327:330,marry?"Request marriage approval":"Request divorce"));
            Label(Caption(marry?328:331,marry?"Approval costs 500 eons.":"Divorce costs 10,000 eons."));
            partner=Input("Partner’s name");partner.AutocapitalizationType=UITextAutocapitalizationType.None;
            confirm=Button(Caption(marry?329:332,marry?"Buy approval":"Buy divorce").TrimStart('*'),()=>
            {
                if(world.RequestMarriageRegistration(office,choice,partner.Text?.Trim()??""))
                {submitted=true;Refresh();}
                else if(status is not null)status.Text="Enter your partner’s character name.";
            });
        }
        else
        {
            Button(Caption(323,"Marriage"),()=>{service=MarriageService.Approval;Draw();});
            Button(Caption(325,"Divorce"),()=>{service=MarriageService.Divorce;Draw();});
        }
        status=Label("");DismissButton(service is null?"Close":"Back",()=>
        {
            if(service is not null && !world.LawyerPending){service=null;Draw();return;}
            world.CloseLawyer();DismissViewController(false,null);
        });
        PreferredContentSize=new CGSize(420,service is null?235:320);View!.SetNeedsLayout();Refresh();
    }
#if DEBUG
    internal void PreviewApproval(){service=MarriageService.Approval;Draw();}
#endif
    internal void Refresh()
    {
        if(!IsViewLoaded)return;
        if(submitted && !world.LawyerPending){submitted=false;service=null;Draw();return;}
        if(confirm is not null)confirm.Enabled=!world.LawyerPending;
        if(status is not null)status.Text=world.MarriageNotice??(world.MarriageDialogId is {} id?DialogText(id,"Registration service replied."):"");
    }
}
public sealed partial class GameHudView
{
    private DesktopMarriageOffice? lawForm;
    internal void UpdateMarriageOffice(RechargedWorldState world)
    {
        var office=sceneLocked || world.HumanVerificationRequired?null:world.Lawyer;
        if(lawForm is {} active)
        {
            if(ReferenceEquals(office,active.Offer)){active.Refresh();return;}
            lawForm=null;active.DismissViewController(false,active.Dispose);
        }
        if(office is null || Window?.RootViewController is not {} host || host.PresentedViewController is not null)return;
        var panel=new DesktopMarriageOffice(world,office,dialogs){ModalPresentationStyle=UIModalPresentationStyle.FormSheet,ModalInPresentation=true,PreferredContentSize=new CGSize(420,235)};
        StopControls();lawForm=panel;host.PresentViewController(panel,true,null);
    }
    internal string? MarriageMessage(RechargedWorldState world)=>world.MarriageNotice??
        (world.MarriageDialogId is {} id?dialogs?.Find(id)?.Text:null);
}
#endif
