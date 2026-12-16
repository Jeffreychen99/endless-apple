#if MACCATALYST
using CoreGraphics;
using Endless.Apple.Protocol;
using UIKit;

namespace Endless.Apple.iOS;

internal sealed class DesktopInstrument(string root,WorldInstrument instrument,Func<int,bool> play,Action close)
    :DesktopBitmapPanel(root,65,new CGRect(185,176,272,124),instrument.Percussion?124:0)
{
    private static readonly string[] pitches=["C","C sharp","D","D sharp","E","F","F sharp","G","G sharp","A","A sharp","B"];
    public override void ViewDidLoad()
    {
        base.ViewDidLoad();
        var art=new DesktopHudArt(AssetRoot);
        int width=instrument.Percussion?40:20,height=instrument.Percussion?60:20;
        for(int y=0;y<instrument.Rows;y++)
        for(int x=0;x<instrument.Columns;x++)
        {
            int note=instrument.Note(y,x);
            var key=new UIButton{Frame=new CGRect(14+x*width,15+y*height,width,height),
                AccessibilityLabel=instrument.Percussion?$"{pitches[x*2]} 1":$"{pitches[x]} {y+1}"};
            key.SetBackgroundImage(art.Crop(66,x*width,(instrument.Percussion?60:0)+y*height,width,height-1),UIControlState.Highlighted);
            key.TouchDown+=(_,_)=>play(note);Canvas.AddSubview(key);
        }
        DismissButton("Close",new CGRect(93,84,88,26),()=>{close();DismissViewController(false,null);});
    }
}

public sealed partial class GameHudView
{
    private DesktopInstrument? instrumentPanel;
    internal void UpdateInstrument(RechargedWorldState world)
    {
        if(world.Instrument is not {} instrument || sceneLocked || world.HumanVerificationRequired ||
            world.Player is not {} player || world.EquippedInstrument?.Invoke(player)!=instrument)
        {
            world.CloseInstrument();
            if(instrumentPanel is {} old){instrumentPanel=null;old.DismissViewController(false,old.Dispose);}
            return;
        }
        if(instrumentPanel is not null || Window?.RootViewController is not {} host || host.PresentedViewController is not null)return;
        instrumentPanel=new(desktopAssetRoot,instrument,n=>world.PlayInstrument(instrument,n),world.CloseInstrument)
            {ModalPresentationStyle=UIModalPresentationStyle.OverFullScreen,ModalInPresentation=true};
        StopControls();host.PresentViewController(instrumentPanel,false,null);
    }
}
#endif
