using CoreAnimation;
using CoreGraphics;
using Endless.Apple.Protocol;
using Endless.Apple.World;
using UIKit;
namespace Endless.Apple.iOS;

internal sealed class PhoneBossBars: UIView
{
    private readonly UIImage atlas,flashAtlas;
    private readonly UIImageView[] flashes=new UIImageView[3];
    private readonly UILabel[] names=new UILabel[3];
    private readonly UIImageView[] frames=new UIImageView[3],fills=new UIImageView[3];
    internal PhoneBossBars(string root)
    {
        var art=ClientAssets.For(root).Archive("gfx/gfx003.egf");
        atlas=NativeWorldImage.CreateTransparent(art.Bitmap(11));
        flashAtlas=NativeWorldImage.CreateTransparent(art.Bitmap(42));
        UserInteractionEnabled=false;AccessibilityIdentifier="phone-boss-bars";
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
            names[i].Text=name+(boss.Percent is null?" · Health unknown":"");names[i].Frame=new CGRect(0,y,202,16);
            names[i].AccessibilityLabel=$"{name}, "+(boss.Defeated?"defeated":boss.Percent is {} p?$"{p}% health":"health unknown");
            Region(frames[i],0,0,206,5,new CGRect(0,y+15,206,5));
            int percent=boss.Percent??0,width=2*percent;
            int style=boss.Percent is null?4:percent<21?2:percent<46?1:0;
            if(boss.FlashTicks>0)style=boss.Percent is null?5:3;
            flashes[i].Hidden=boss.FlashTicks==0;
            if(boss.FlashTicks>0)Region(flashes[i],166,0,55,10,new CGRect(12,y+boss.FlashTicks,55,10));
            fills[i].Hidden=width==0;
            if(width>0)Region(fills[i],0,7+3*style,width,2,new CGRect(203-width,y+16,width,2));
        }
    }
    protected override void Dispose(bool disposing)
    {if(disposing){atlas.Dispose();flashAtlas.Dispose();}base.Dispose(disposing);}
}
