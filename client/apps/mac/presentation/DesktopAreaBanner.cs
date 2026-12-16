#if MACCATALYST
using CoreAnimation;
using CoreGraphics;
using Endless.Apple.Protocol;
using Endless.Apple.World;
using Foundation;
using UIKit;
namespace Endless.Apple.iOS;

public sealed partial class GameHudView
{
    private readonly HashSet<MapAreaBanner> seenAreaBanners=[];
    private int bannerScene=-1;
    private (int X,int Y,int? Level)? bannerPosition;
    private UIView? activeBanner;
    private NSTimer? bannerExpiry;
    internal void UpdateAreaBanners(IReadOnlyList<MapAreaBanner> banners,int scene,WorldActor? player,int? level)
    {
        if(scene!=bannerScene)
        {
            ClearAreaBanner();seenAreaBanners.Clear();bannerPosition=null;bannerScene=scene;
        }
        if(player is null){ClearAreaBanner();bannerPosition=null;return;}
        var position=(player.X,player.Y,level);
        if(bannerPosition==position)return;
        bannerPosition=position;
        foreach(var trigger in banners)
            if(trigger.Contains(player.X,player.Y,level) && seenAreaBanners.Add(trigger))ShowAreaBanner(trigger.Graphic);
    }
    private void ClearAreaBanner()
    {
        bannerExpiry?.Invalidate();bannerExpiry?.Dispose();bannerExpiry=null;
        if(activeBanner is {} previous){activeBanner=null;previous.RemoveFromSuperview();previous.Dispose();}
    }
    private void ShowAreaBanner(int id)
    {
        ClearAreaBanner();
        var sprite=ClientAssets.For(desktopAssetRoot).Archive("gfx/gfx034.egf").OptionalBitmap(id);
        if(sprite is null || World.Bounds.IsEmpty)return;
        using var image=NativeWorldImage.CreateTransparent(sprite);
        double sx=World.Bounds.Width/620d,sy=World.Bounds.Height/300d;
        var region=new UIView{Frame=new CGRect(160*sx,232*sy,sprite.Width*sx,sprite.Height*sy),
            ClipsToBounds=true,UserInteractionEnabled=false,AccessibilityElementsHidden=true,Alpha=200/255f};
        var ink=new UIImageView(image){Frame=region.Bounds};
        ink.Layer.MagnificationFilter=ink.Layer.MinificationFilter=CALayer.FilterNearest;
        region.AddSubview(ink);World.AddSubview(region);activeBanner=region;
        var bottom=new CGPoint(region.Frame.Left,region.Frame.Bottom);
        region.Layer.AnchorPoint=new CGPoint(0,1);region.Layer.Position=bottom;
        double reveal=Math.Ceiling(sprite.Height/5d)*.1;
        var grow=CABasicAnimation.FromKeyPath("bounds.size.height");
        grow.From=NSNumber.FromDouble(0);grow.To=NSNumber.FromDouble(region.Bounds.Height);grow.Duration=reveal;
        grow.TimingFunction=CAMediaTimingFunction.FromName(CAMediaTimingFunction.Linear);
        region.Layer.AddAnimation(grow,"area-reveal");
        bannerExpiry=NSTimer.CreateScheduledTimer(TimeSpan.FromSeconds(reveal+6),_=>ClearAreaBanner());
    }
}
#endif
