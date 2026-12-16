using CoreGraphics;
using Foundation;
using UIKit;
namespace Endless.Apple.iOS;

// Action headings need the same opaque fill pass as button captions. UIKit's
// single attributed stroke pass otherwise consumes the cream interior.
internal static class ActionCaption
{
    internal static UIImage Render(NSAttributedString title,bool enabled,nfloat displayScale)
    {
        using var edgeTitle=new NSMutableAttributedString(title);
        if(!enabled)edgeTitle.AddAttribute(UIStringAttributeKey.ForegroundColor,UIColor.FromRGB(148,128,90),new NSRange(0,edgeTitle.Length));
        using var fill=new NSMutableAttributedString(edgeTitle);
        fill.RemoveAttribute(UIStringAttributeKey.StrokeWidth,new NSRange(0,fill.Length));
        fill.RemoveAttribute(UIStringAttributeKey.StrokeColor,new NSRange(0,fill.Length));
        using var ink=new UILabel{AttributedText=fill,BackgroundColor=UIColor.Clear};
        var size=ink.SizeThatFits(new CGSize(10000,1000));
        var canvas=new CGSize(Math.Ceiling(size.Width)+8,Math.Ceiling(size.Height)+8);
        ink.Frame=new CGRect(4,4,Math.Ceiling(size.Width),Math.Ceiling(size.Height));
        using var edge=new UILabel{AttributedText=edgeTitle,BackgroundColor=UIColor.Clear,Frame=ink.Frame,ClipsToBounds=false};
        using var format=new UIGraphicsImageRendererFormat{Opaque=false,Scale=(nfloat)Math.Max(3,displayScale)};
        using var renderer=new UIGraphicsImageRenderer(canvas,format);
        return renderer.CreateImage(context=>
        {
            context.CGContext.TranslateCTM(4,4);
            edge.DrawText(edge.Bounds);
            ink.DrawText(ink.Bounds);
        });
    }
}
internal sealed class ActionTitleLabel:UILabel
{
    private NSAttributedString? rendered;
    private UIImage? image;
    public override void DrawText(CGRect rect)
    {
        if(AttributedText is not {} title){base.DrawText(rect);return;}
        if(!Equals(rendered,title))
        {
            var next=ActionCaption.Render(title,true,TraitCollection.DisplayScale);
            image?.Dispose();image=next;rendered=title;
        }
        var size=image!.Size;var scale=Math.Min(1,Math.Min(rect.Width/size.Width,rect.Height/size.Height));
        var width=size.Width*scale;var height=size.Height*scale;
        var x=TextAlignment==UITextAlignment.Center?(rect.Width-width)/2:TextAlignment==UITextAlignment.Right?rect.Width-width:0;
        image.Draw(new CGRect(rect.X+x,rect.Y+(rect.Height-height)/2,width,height));
    }
    protected override void Dispose(bool disposing)
    {if(disposing){image?.Dispose();image=null;}base.Dispose(disposing);}
}
