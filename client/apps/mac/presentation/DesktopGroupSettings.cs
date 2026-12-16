#if MACCATALYST
using CoreGraphics;
using Endless.Apple.Protocol;
using UIKit;
namespace Endless.Apple.iOS;

internal sealed class DesktopGroupSettings(RechargedWorldState world,GroupSettings settings,string root)
    :DesktopBitmapPanel(root,61,new CGRect(185,22,284,250))
{
    internal GroupSettings Settings=>settings;
    private GroupModes draft=settings.Modes;
    private UIButton? save;
    public override void ViewDidLoad()
    {
        base.ViewDidLoad();
        Text(settings.Name+"’s Group",new CGRect(22,9,240,24));
        Text("Group Settings",new CGRect(24,42,226,22));
        Choice(70,"Invite mode","Leader","Everyone",()=>draft.LeaderInvites,v=>draft=draft with {LeaderInvites=v},settings.CanEditGroup);
        Choice(92,"Drop mode","Shared","No share",()=>draft.SharedDrops,v=>draft=draft with {SharedDrops=v},settings.CanEditGroup);
        Text("Personal Settings",new CGRect(24,141,226,22));
        Choice(170,"Location","Shared","No share",()=>draft.ShareLocation,v=>draft=draft with {ShareLocation=v},true);
        save=Button("Save",new CGRect(47,211,90,28),()=>{world.SaveGroupSettings(settings,draft);Refresh();});
        DismissButton("Close",new CGRect(147,211,90,28),()=>{world.CloseGroupSettings();DismissViewController(false,null);});
        Refresh();
    }
    private void Choice(int y,string title,string yes,string no,Func<bool> read,Action<bool> write,bool editable)
    {
        Text(title,new CGRect(20,y-3,86,23));
        var first=Button(yes,new CGRect(106,y-4,66,24));
        var second=Button(no,new CGRect(174,y-4,82,24));
        first.TouchUpInside+=(_,_)=>Set(true);second.TouchUpInside+=(_,_)=>Set(false);
        first.Enabled=second.Enabled=editable;Paint();
        void Paint(){first.SetTitle((read()?"● ":"○ ")+yes,UIControlState.Normal);second.SetTitle((read()?"○ ":"● ")+no,UIControlState.Normal);}
        void Set(bool value){if(world.GroupSettingsPending)return;write(value);Paint();Refresh();}
    }
    internal void Refresh(){if(save is not null)save.Enabled=!world.GroupSettingsPending && draft!=settings.Modes;}
}
public sealed partial class GameHudView
{
    private DesktopGroupSettings? groupSettingsPanel;
    internal void UpdateGroupSettings(RechargedWorldState world)
    {
        var settings=sceneLocked || world.HumanVerificationRequired?null:world.GroupOptions;
        if(groupSettingsPanel is {} old)
        {
            if(ReferenceEquals(old.Settings,settings)){old.Refresh();return;}
            groupSettingsPanel=null;old.DismissViewController(false,old.Dispose);
        }
        if(settings is null || Window?.RootViewController is not {} host || host.PresentedViewController is not null)return;
        groupSettingsPanel=new(world,settings,desktopAssetRoot){ModalPresentationStyle=UIModalPresentationStyle.OverFullScreen,ModalInPresentation=true};
        StopControls();host.PresentViewController(groupSettingsPanel,false,null);
    }
}
#endif
