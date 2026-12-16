#if MACCATALYST
using CoreGraphics;
using Endless.Apple.Protocol;
using UIKit;
namespace Endless.Apple.iOS;

internal sealed class DesktopJukebox(string root,RechargedWorldState world):DesktopBitmapPanel(root,60,new CGRect(185,53,272,202))
{
    private UILabel? status;
    private UIButton? browse,play;
    private int selection;
    private (WorldJukebox?,string?,bool,int)? shown;
    public override void ViewDidLoad()
    {
        base.ViewDidLoad();
        status=Text("",new CGRect(21,16,228,25));
        browse=Button("",new CGRect(17,52,235,36),()=>{selection=(selection+1)%WorldJukebox.SongCount;Refresh();});
        play=Button("Play the selected song",new CGRect(17,89,235,36),Review);
        DismissButton("Close",new CGRect(93,155,88,26),()=>{world.CloseJukebox();DismissViewController(false,null);});
        Refresh();
    }
    internal void Refresh()
    {
        if(world.Jukebox is not {} box || status is null || play is null || browse is null)return;
        var next=(box,world.JukeboxStatus,world.JukeboxPending,selection);
        if(shown==next)return;
        shown=next;
        status.Text=world.JukeboxStatus??(box.Playing?(box.Owner.Length>0?$"Playing request · {box.Owner}":"Playing request"):"Jukebox is ready");
        browse.SetTitle($"Browse songs · {selection+1}/{WorldJukebox.SongCount}",UIControlState.Normal);
        play.Enabled=!world.JukeboxPending;
    }
    private void Review()
    {
        if(world.Jukebox is not {} box || PresentedViewController is not null)return;
        bool canBuy=world.CanBuySong;
        int song=selection;
        string message=canBuy?$"Play song {song+1} for {WorldJukebox.Price} Eons?":
            box.Playing?"Someone else already requested a song.":$"A song requires {WorldJukebox.Price} available Eons.";
        new DesktopConfirmation(null,"Request song",message,canBuy?"Request":null,
            ()=>{world.RequestSong(box,song);Refresh();},()=>{},cancelTitle:canBuy?"Cancel":"Close").Open(this);
    }
}
public sealed partial class GameHudView
{
    private DesktopJukebox? jukeboxPanel;
    internal void UpdateJukebox(RechargedWorldState world)
    {
        if(world.Jukebox is null || sceneLocked || world.HumanVerificationRequired)
        {
            if(jukeboxPanel is {} old){jukeboxPanel=null;old.DismissViewController(false,old.Dispose);}
            return;
        }
        if(jukeboxPanel is {} view){view.Refresh();return;}
        if(Window?.RootViewController is not {} host || host.PresentedViewController is not null)return;
        jukeboxPanel=new(desktopAssetRoot,world){ModalPresentationStyle=UIModalPresentationStyle.OverFullScreen,ModalInPresentation=true};
        StopControls();host.PresentViewController(jukeboxPanel,false,null);
    }
}
#endif
