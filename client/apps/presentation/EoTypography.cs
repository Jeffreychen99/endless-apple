using UIKit;
using Foundation;
namespace Endless.Apple.iOS;

/// <summary>Desktop body text and the approved hand-painted bitmap action family.</summary>
internal static class EoTypography
{
    internal static UIColor ActionOutline=>UIColor.FromRGB(55,32,8);
    public static UIFont Body(nfloat size)=>UIFont.FromName("EODesktopPixel-Regular",size)
        ?? throw new InvalidOperationException("The bundled EO desktop font is missing.");
    internal static float OutlineWidth(nfloat size)=>-(float)(100*Math.Max(.8,(double)size*.10)/Math.Max(1,(double)size));
    public static UIFont Action(nfloat size)=>UIFont.FromName("EOHandPaintedPixel-Regular",size) ?? throw new InvalidOperationException("The bundled hand-painted action font is missing.");
    public static void StyleAction(UIButton button,nfloat size)
    {
        button.TitleLabel!.Font=Action(size*1.35f);
        button.TitleLabel.AdjustsFontSizeToFitWidth=true;button.TitleLabel.MinimumScaleFactor=.7f;
        if(button is HudButton hud)hud.UseActionLettering(size);
    }
    // Shared opaque parchment lettering; the font contours carry the subtle pixel grid.
    public static NSAttributedString Title(string text,nfloat size)=>new(text,new UIStringAttributes
    {
        Font=Action(size),
        ForegroundColor=UIColor.FromRGB(222,196,144),StrokeColor=ActionOutline,StrokeWidth=OutlineWidth(size)
    });
}
