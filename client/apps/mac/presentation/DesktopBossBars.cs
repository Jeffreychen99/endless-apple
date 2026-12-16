#if MACCATALYST
using CoreAnimation;
using CoreGraphics;
using Endless.Apple.Protocol;
using Endless.Apple.World;
using UIKit;
namespace Endless.Apple.iOS;

internal sealed class DesktopBossBars: UIView
{
    private readonly UIImage atlas;
    private readonly UIImageView[] flashes=new UIImageView[3];
    private readonly UILabel[] names=new UILabel[3];
    private readonly UIImageView[] frames=new UIImageView[3],fills=new UIImageView[3];
    internal DesktopBossBars(string root)
    {
        var art=ClientAssets.For(root).Archive("gfx/gfx003.egf");
        atlas=NativeWorldImage.CreateTransparent(art.Bitmap(11));
        var flashAtlas=NativeWorldImage.CreateTransparent(art.Bitmap(42));
        UserInteractionEnabled=false;AccessibilityIdentifier="desktop-boss-bars";
        for(int i=0;i<3;i++)
        {
            names[i]=new UILabel{Font=EoTypography.Body(12),TextColor=UIColor.White,TextAlignment=UITextAlignment.Right};
            frames[i]=Sprite(atlas);fills[i]=Sprite(atlas);flashes[i]=Sprite(flashAtlas);
            AddSubviews(frames[i],fills[i],names[i],flashes[i]);
        }
    }
    private static UIImageView Sprite(UIImage image)
    {
        var view=new UIImageView(image){ContentMode=UIViewContentMode.ScaleToFill};
        view.Layer.MagnificationFilter=CALayer.FilterNearest;return view;
    }
    private void Region(UIImageView view,int x,int y,int w,int h,CGRect destination)
    {
        var size=view.Image!.Size;
        view.Layer.ContentsRect=new CGRect(x/size.Width,y/size.Height,w/size.Width,h/size.Height);
        view.Frame=destination;
    }
    internal void Set(IReadOnlyList<BossBar> values,NpcCatalog catalog)
    {
        for(int i=0;i<names.Length;i++)
        {
            bool absent=i>=values.Count;
            names[i].Hidden=frames[i].Hidden=fills[i].Hidden=flashes[i].Hidden=absent;
            if(absent)continue;
            var boss=values[i];int y=i*24;
            var name=catalog.Name(boss.Definition)??$"Boss {boss.Definition}";
            names[i].Text=name;names[i].Frame=new CGRect(0,y,202,16);
            names[i].AccessibilityLabel=$"{name}, "+(boss.Defeated?"defeated":boss.Percent is {} p?$"{p}% health":"health unknown");
            Region(frames[i],0,0,206,5,new CGRect(0,y+15,206,5));
            int percent=boss.Percent??100,width=2*percent;
            int style=boss.Percent is null?4:percent<21?2:percent<46?1:0;
            if(boss.FlashTicks>0)style=boss.Percent is null?5:3;
            flashes[i].Hidden=boss.FlashTicks==0;
            if(boss.FlashTicks>0)Region(flashes[i],166,0,55,10,new CGRect(12,y+boss.FlashTicks,55,10));
            fills[i].Hidden=width==0;
            if(width>0)Region(fills[i],0,7+3*style,width,2,new CGRect(203-width,y+16,width,2));
        }
    }
}
public sealed partial class GameHudView
{
    private DesktopBossBars? bossDisplay;
    private IReadOnlyList<BossBar>? displayedBosses;
    internal void UpdateBossBars(IReadOnlyList<BossBar> values,NpcCatalog catalog)
    {
        if(ReferenceEquals(values,displayedBosses))return;
        displayedBosses=values;
        if(values.Count==0){if(bossDisplay is {} hidden)hidden.Hidden=true;return;}
        if(bossDisplay is null)
        {
            bossDisplay=new DesktopBossBars(desktopAssetRoot){Frame=new CGRect(Math.Max(0,World.Bounds.Width-214),8,206,72),
                AutoresizingMask=UIViewAutoresizing.FlexibleLeftMargin};World.AddSubview(bossDisplay);
        }
        bossDisplay.Hidden=false;bossDisplay.Set(values,catalog);
    }
}
#endif
