#if MACCATALYST
using Endless.Apple.Protocol;
using UIKit;

namespace Endless.Apple.iOS;

internal sealed partial class DesktopManual
{
    private readonly UIButton transferOwner=new HudButton();
    internal Func<WorldGuildWelcome,string,string,bool>? TransferOwnership {get;set;}
    internal void UpdateOwnership(bool available)
    {
        SetControlVisible(transferOwner,showingGuild && available);
        if(transferOwner.Hidden)CloseOwnershipDialog();
    }
    private DesktopGuildInput? ownershipDialog;
    internal void ReviewOwnership()
    {
        if(transferOwner.Hidden || leaveTarget is not {} target || Window?.RootViewController is not {} host || host.PresentedViewController is not null)return;
        var tag=target.Tag.Trim();
        var prompt=labels?.Label(902)??"Enter the name of an existing guild leader.";
        ownershipDialog=new(labels,$"Transfer ownership of [{tag}]?","New owner","Transfer ownership",
            (value,_)=>
            {
                var name=value.Trim();
                var valid=RechargedWorldState.ValidRecruiterName(name);
                return (valid?$"{name} will become the founder of [{tag}]. You will give up ownership.":prompt,true,valid);
            },(value,_)=>
            {
                if(TransferOwnership?.Invoke(target.Master,target.Tag,value)!=true)
                    feedback.Text="Check the recipient and reopen the Guild Master.";
            },()=>ownershipDialog=null);
        ownershipDialog.Open(host);
    }
    private void CloseOwnershipDialog()=>ownershipDialog?.Close();
#if DEBUG
    internal void VerifyOwnershipReview()
    {
        var dialog=ownershipDialog??throw new InvalidOperationException("Missing ownership review.");
        var field=dialog.Field;var submit=dialog.Submit;
        if(submit.Enabled)throw new InvalidOperationException("Empty ownership transfer enabled.");
        field.Text="Reed";field.SendActionForControlEvents(UIControlEvent.EditingChanged);
        if(!submit.Enabled || dialog.Detail.Text?.Contains("Reed")==false)throw new InvalidOperationException("No named ownership review.");
        dialog.VerifyServicePreview("guild-owner");
    }
#endif
}
#endif
