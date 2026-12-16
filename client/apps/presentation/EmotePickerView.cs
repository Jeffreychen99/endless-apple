using CoreGraphics;
using Endless.Apple.Protocol;
using Endless.Apple.World;
using UIKit;
namespace Endless.Apple.iOS;

internal sealed class EmotePickerView:UIView
{
    private readonly UIControl dismiss=new();private readonly UIView panel=new();
    private readonly List<UIImage> images=[];private readonly List<UIButton> choices=[];
    private readonly UIButton close=new HudButton();
    private readonly ActionTitleLabel title=new(){AttributedText=EoTypography.Title("Emotes",22)};
    internal static UIImage Icon(Raster sheet,int kind)
    {
        var row=WorldEmote.Row(kind);var pixels=new byte[50*50*4];
        var key=(row*50*sheet.Width+50)*4;
        for(var y=0;y<50;y++)for(var x=0;x<50;x++)
        {
            var source=((row*50+y)*sheet.Width+50+x)*4;var target=(y*50+x)*4;
            Array.Copy(sheet.Rgba,source,pixels,target,4);
            if(pixels[target]==sheet.Rgba[key] && pixels[target+1]==sheet.Rgba[key+1] && pixels[target+2]==sheet.Rgba[key+2])pixels[target+3]=0;
        }
        return NativeWorldImage.CreateTransparent(new Raster(50,50,pixels));
    }
    public EmotePickerView(string root,Action<int> select)
    {
        AccessibilityIdentifier="emote-picker";AccessibilityViewIsModal=true;
        AddSubview(dismiss);dismiss.TouchUpInside+=(_,_)=>Hide();AddSubview(panel);
        var background=new DesktopLoginArt(root).CleanPanel();var button=new DesktopHudArt(root).Button();images.Add(background);images.Add(button);var control=new DesktopHudArt(root).ControlButton();images.Add(control);
        panel.AddSubview(new UIImageView(background){Frame=panel.Bounds,AutoresizingMask=UIViewAutoresizing.FlexibleWidth|UIViewAutoresizing.FlexibleHeight});panel.AddSubview(title);
        var sheet=new WorldArtwork(root).EmoteSheet;
        foreach(var (kind,name) in new[]{(1,"Happy"),(3,"Sad"),(6,"Surprised"),(5,"Confused"),(8,"Sleepy"),(4,"Angry"),(7,"Love"),(2,"Heartbroken"),(10,"Embarrassed"),(11,"Dizzy"),(14,"Playful"),(9,"Gloomy")})
        {
            var choice=new HudButton();choice.SetBackgroundImage(control,UIControlState.Normal);choice.AccessibilityLabel=name;choice.AccessibilityIdentifier="emote-"+kind;
            if(sheet is not null){var icon=Icon(sheet,kind);images.Add(icon);var view=new UIImageView(icon){ContentMode=UIViewContentMode.ScaleAspectFit,UserInteractionEnabled=false};view.Layer.MagnificationFilter=CoreAnimation.CALayer.FilterNearest;choice.AddSubview(view);}
            choice.TouchUpInside+=(_,_)=>{Hide();select(kind);};panel.AddSubview(choice);choices.Add(choice);
        }
        close.SetBackgroundImage(button,UIControlState.Normal);close.SetTitle("Close",UIControlState.Normal);EoTypography.StyleAction(close,16.5f);close.SetTitleColor(UIColor.FromRGB(245,225,178),UIControlState.Normal);close.AccessibilityLabel="Close emotes";close.TouchUpInside+=(_,_)=>Hide();panel.AddSubview(close);
    }
    internal event Action? Closed;
    internal void Hide(){RemoveFromSuperview();Closed?.Invoke();Closed=null;Dispose();}
    public override void LayoutSubviews()
    {
        base.LayoutSubviews();dismiss.Frame=Bounds;var width=Math.Min(320,Bounds.Width-32);panel.Frame=new CGRect((Bounds.Width-width)/2,Math.Max(SafeAreaInsets.Top+8,(Bounds.Height-356)/2),width,356);
        title.Frame=new CGRect(16,10,width-32,32);var cell=(width-40)/3;
        for(var i=0;i<choices.Count;i++){var b=choices[i];b.Frame=new CGRect(16+i%3*(cell+4),50+i/3*60,cell,54);foreach(var icon in b.Subviews)icon.Frame=new CGRect((cell-44)/2,5,44,44);}
        close.Frame=new CGRect(width-112,300,96,44);
    }
    protected override void Dispose(bool disposing){if(disposing)foreach(var image in images)image.Dispose();base.Dispose(disposing);}
}
