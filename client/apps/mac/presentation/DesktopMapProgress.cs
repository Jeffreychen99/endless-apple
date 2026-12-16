#if MACCATALYST
using CoreAnimation;
using CoreGraphics;
using Endless.Apple.Protocol;
using Endless.Apple.World;
using UIKit;

namespace Endless.Apple.iOS;

internal sealed class DesktopMapProgress : UIView
{
    private readonly UIImage atlas;
    private readonly UIImageView frame,fill;
    private readonly UILabel title=new(){Font=EoTypography.Body(12),TextColor=UIColor.LightGray,TextAlignment=UITextAlignment.Center};

    internal DesktopMapProgress(string root)
    {
        atlas=NativeWorldImage.CreateTransparent(ClientAssets.For(root).Archive("gfx/gfx003.egf").Bitmap(39));
        frame=new(atlas);fill=new(atlas);
        frame.Layer.MagnificationFilter=fill.Layer.MagnificationFilter=CALayer.FilterNearest;
        UserInteractionEnabled=false;IsAccessibilityElement=true;
        AddSubviews(frame,fill,title);
    }

    internal void Set(WorldMapProgress meter)
    {
        int theme=meter.Kind switch {3=>2,4 or 5=>1,_=>0};
        SetSlice(frame,9,350,8,0,0);
        int width=meter.Maximum==0?0:(350*meter.Current)/meter.Maximum;
        fill.Hidden=width==0;
        if(width>0)SetSlice(fill,19+21*theme,width,5,1,2);
        title.Frame=new CGRect(0,12,350,18);title.Text=meter.Title;
        AccessibilityLabel=$"{meter.Title}, {meter.Current} of {meter.Maximum}";
    }

    private void SetSlice(UIImageView image,int top,int width,int height,int x,int y)
    {
        image.Layer.ContentsRect=new CGRect(0,top/atlas.Size.Height,width/atlas.Size.Width,height/atlas.Size.Height);
        image.Frame=new CGRect(x,y,width,height);
    }
}

public sealed partial class GameHudView
{
    private WorldMapProgress? shownMapProgress;
    private DesktopMapProgress? progressDisplay;
    internal void UpdateMapProgress(WorldMapProgress? value)
    {
        if(value==shownMapProgress)return;
        shownMapProgress=value;
        if(value is null){if(progressDisplay is {} existing)existing.Hidden=true;return;}
        if(progressDisplay is null)
        {
            progressDisplay=new(desktopAssetRoot){Frame=new CGRect((World.Bounds.Width-350)/2,22,350,30),
                AutoresizingMask=UIViewAutoresizing.FlexibleLeftMargin|UIViewAutoresizing.FlexibleRightMargin};
            World.AddSubview(progressDisplay);
        }
        progressDisplay.Set(value);progressDisplay.Hidden=false;
    }
}
#endif
