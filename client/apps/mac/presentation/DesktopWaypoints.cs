#if MACCATALYST
using CoreGraphics;
using Endless.Apple.Protocol;
using UIKit;
namespace Endless.Apple.iOS;

internal sealed class DesktopWaypoints(string root,RechargedWorldState world):DesktopBitmapPanel(root,82,new CGRect(290,40,320,250))
{
    private readonly UIScrollView list=new(){Frame=new CGRect(16,44,270,159)};
    private UILabel? header;
    private (WaypointDirectory?,string?,bool,int)? shown;
    public override void ViewDidLoad()
    {
        base.ViewDidLoad();
        header=Text("",new CGRect(17,9,284,24));
        Canvas.AddSubview(list);
        DismissButton("Close",new CGRect(118,210,87,30),()=>{world.CloseWaypoints();DismissViewController(false,null);});
        Refresh();
    }
    internal void Refresh()
    {
        if(header is null || world.Waypoints is not {} directory)return;
        var current=(directory,world.WaypointStatus,world.WaypointPending,world.Waystones);
        if(shown==current)return;shown=current;
        header.Text=world.WaypointStatus??$"Fast travel · {world.Waystones:N0} waystones";
        foreach(var b in list.Subviews.OfType<HudButton>()){b.RemoveFromSuperview();b.Dispose();}
        int y=0;
        foreach(var row in directory.Rows.OrderBy(r=>Name(r.Map),StringComparer.OrdinalIgnoreCase))
        {
            string title=$"{Name(row.Map)} · {(row.Unlocked?"Travel":"Unlock")} · {row.Cost}";
            var b=new HudButton{Frame=new CGRect(0,y,270,20),HorizontalAlignment=UIControlContentHorizontalAlignment.Left,
                AccessibilityLabel=title,Enabled=!world.WaypointPending};
            b.SetTitle(title,UIControlState.Normal);b.TitleLabel!.Font=EoTypography.Body(13);
            b.TouchUpInside+=(_,_)=>Review(row);list.AddSubview(b);y+=20;
        }
        list.ContentSize=new CGSize(270,y);
    }
    private string Name(int map)=>ClientAssets.For(AssetRoot).MapName(map)??$"Map {map}";
    private void Review(Waypoint row)
    {
        if(PresentedViewController is not null)return;
        string action=row.Unlocked?"Travel":"Unlock";
        new DesktopConfirmation(null,$"{action} · {Name(row.Map)}",$"{action} for {row.Cost} waystones? You own {world.Waystones:N0}.",action,()=>
        {
            if(!world.ChooseWaypoint(row))header!.Text="Travel unavailable. Check the location, cost and character status.";
            else Refresh();
        },()=>{}).Open(this);
    }
}
public sealed partial class GameHudView
{
    private DesktopWaypoints? waypointPanel;
    internal void UpdateWaypoints(RechargedWorldState world)
    {
        if(world.Waypoints is null || sceneLocked || world.HumanVerificationRequired)
        {
            if(waypointPanel is {} old){waypointPanel=null;old.DismissViewController(false,old.Dispose);}
            return;
        }
        if(waypointPanel is {} panel){panel.Refresh();return;}
        if(Window?.RootViewController is not {} host || host.PresentedViewController is not null)return;
        waypointPanel=new(desktopAssetRoot,world){ModalPresentationStyle=UIModalPresentationStyle.OverFullScreen,ModalInPresentation=true};
        StopControls();host.PresentViewController(waypointPanel,false,null);
    }
}
#endif
