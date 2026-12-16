using UIKit;

namespace Endless.Apple.iOS;

internal static class WindowCloseButton
{
    internal static UIButton Create(UIImage background,string identifier,string label,Action dismiss)
    {
        var button=new HudButton{IsTextAction=false,AccessibilityIdentifier=identifier,AccessibilityLabel=label};
        button.SetBackgroundImage(background,UIControlState.Normal);
        button.SetTitle("×",UIControlState.Normal);button.TitleLabel!.Font=EoTypography.Body(22);
        button.SetTitleColor(UIColor.FromRGB(245,225,178),UIControlState.Normal);
        button.TouchUpInside+=(_,_)=>dismiss();
        return button;
    }
}
