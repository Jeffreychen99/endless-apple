using UIKit;

namespace Endless.Apple.iOS;

/// <summary>The supplied framed artwork owns a panel's outline and bevel.</summary>
internal static class WoodPanelStyle
{
    internal const int ContentInset=12;
    internal static void Apply(UIView panel)
    {
        panel.Layer.BorderWidth=0;
        panel.Layer.CornerRadius=0;
    }
}
