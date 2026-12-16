#if MACCATALYST
using CoreGraphics;

namespace Endless.Apple.iOS;

// Shipped Windows credits, decoded from 441870 with the 4f7118 text transform.
internal sealed class DesktopCredits(Action dismissed):DesktopServiceForm(null)
{
    protected override CGSize? MaximumFormSize=>new CGSize(400,400);
    protected override void Draw()
    {
        Label("Endless Online",true);
        Label("Code · Vult-r");
        Label("Artwork · Amandapanda, Sakura");
        Label("Music · Dwd Chaos");
        Label("Team · Aengie, Laine, Mizzy, Teror, Rexor");
        Label("Special Thanks",true);
        Label("Shopbob and the Endless Online community");
        Label("Endless Online © Vult-r\nAll rights reserved");
        DismissButton("Back",()=>DismissViewController(false,dismissed));
    }
}
#endif
