#if MACCATALYST
using Endless.Apple.Protocol;
using UIKit;

namespace Endless.Apple.iOS;

internal sealed partial class DesktopManual
{
    private readonly UIButton removeMember=new HudButton();
    private string? removalPlayer;
    private DesktopGuildInput? removalDialog;
    internal Func<WorldGuildInformation,string,bool>? RemoveMember {get;set;}
    internal void UpdateRemoval(bool available,string? player)
    {
        SetControlVisible(removeMember,showingGuild && available);removalPlayer=player;
        if(!available || !showingGuild)CloseRemovalDialog();
        else removalDialog?.Refresh();
    }
    internal void ReviewRemoval()
    {
        if(removeMember.Hidden || shownProfile is not {} profile || Window?.RootViewController is not {} host || host.PresentedViewController is not null)return;
        removalDialog=new(labels,$"Remove a member from [{profile.Tag}]?","Member name","Remove member",
            (value,_)=>
            {
                var name=value.Trim();
                var valid=RechargedWorldState.EligibleForRemoval(profile,name,removalPlayer);
                return (valid?$"{name} will lose membership in [{profile.Tag}].":
                    "Enter a name from the member list. Guild leaders cannot be removed.",true,valid);
            },(value,_)=>
            {
                if(RemoveMember?.Invoke(profile,value)!=true)feedback.Text="The roster changed. Review the member again.";
            },()=>removalDialog=null);
        removalDialog.Open(host);
    }
    private void CloseRemovalDialog()=>removalDialog?.Close();
#if DEBUG
    internal void PreviewNamedRemoval()
    {
        ReviewRemoval();
        if(removalDialog is not {} review)throw new InvalidOperationException("Missing removal review");
        var field=review.Field;var submit=review.Submit;
        foreach(var name in new[]{"Marin","Reed"})
        {
            field.Text=name;field.SendActionForControlEvents(UIControlEvent.EditingChanged);
            if(submit.Enabled!=(name=="Reed"))throw new InvalidOperationException("Member-removal eligibility mismatch");
        }
        review.VerifyServicePreview("guild-remove");
    }
#endif
}
#endif
