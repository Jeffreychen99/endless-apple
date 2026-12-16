#if MACCATALYST
using CoreAnimation;
using CoreGraphics;
using Endless.Apple.Protocol;
using UIKit;
namespace Endless.Apple.iOS;

internal sealed class DesktopDungeonBoard(string root,DungeonBoard board,Action close)
    :DesktopBitmapPanel(root,78,new CGRect(62,14,484,290))
{
    public override void ViewDidLoad()
    {
        base.ViewDidLoad();
        Text($"Lvl {board.Level}",new CGRect(25,10,46,24));
        Text(board.Name,new CGRect(72,10,174,24));
        DismissButton("Close",new CGRect(342,252,90,30),()=>{close();DismissViewController(false,null);});
    }
}
public sealed partial class GameHudView
{
    private DesktopDungeonBoard? dungeonPanel;
    internal void UpdateDungeonBoard(RechargedWorldState world)
    {
        if(world.DungeonBoard is not {} board || sceneLocked || world.HumanVerificationRequired)
        {
            if(dungeonPanel is {} old){dungeonPanel=null;old.DismissViewController(false,old.Dispose);}
            return;
        }
        if(dungeonPanel is not null || Window?.RootViewController is not {} host || host.PresentedViewController is not null)return;
        dungeonPanel=new(desktopAssetRoot,board,world.CloseDungeonBoard){ModalPresentationStyle=UIModalPresentationStyle.OverFullScreen,
            ModalInPresentation=true,PreferredContentSize=new CGSize(484,290)};
        StopControls();host.PresentViewController(dungeonPanel,true,null);
    }
}
#endif
