#if MACCATALYST
using CoreAnimation;
using CoreGraphics;
using Endless.Apple.Protocol;
using Endless.Apple.World;
using UIKit;

namespace Endless.Apple.iOS;

internal sealed class DesktopGuildEmblem : UIView
{
    private readonly EgfArchive archive;
    private readonly UIImageView shield = new(), glyph = new();
    private WorldGuildBanner? shown;
    private int shownGlyph = -1;

    internal DesktopGuildEmblem(string root)
    {
        archive = ClientAssets.For(root).Archive("gfx/gfx003.egf");
        foreach (var layer in new[] { shield, glyph })
        {
            layer.Layer.MagnificationFilter = layer.Layer.MinificationFilter = CALayer.FilterNearest;
            AddSubview(layer);
        }
        IsAccessibilityElement = true;
        AccessibilityLabel = "Guild emblem";
    }

    public override CGSize IntrinsicContentSize => new(96, 124);

    internal void Update(string defaultGlyphText, WorldGuildBanner banner)
    {
        var first = defaultGlyphText.Length == 0 ? 'A' : char.ToUpperInvariant(defaultGlyphText[0]);
        var symbol = banner.Letter == 0 ? Math.Clamp(first - 'A', 0, 25) : banner.Letter + 25;
        if (shown == banner && shownGlyph == symbol) return;
        if (shown is not { } previous || previous.Shape != banner.Shape || previous.Color != banner.Color)
            Replace(shield, DesktopHudArt.Crop(archive.Bitmap(34), banner.Color * 97, banner.Shape * 118, 96, 117, true));
        if (shownGlyph != symbol)
            Replace(glyph, DesktopHudArt.Crop(archive.Bitmap(35), symbol % 13 * 67, symbol / 13 * 68, 66, 67, true));
        shownGlyph = symbol;
        shown = banner;
        SetNeedsLayout();
    }

    public override void LayoutSubviews()
    {
        base.LayoutSubviews();
        var x = Math.Floor((Bounds.Width - 96) / 2);
        shield.Frame = new CGRect(x, 0, 96, 117);
        var shift = shown?.Color switch { 1 => 7, 2 => 9, 3 => -5, 4 => -7, 5 => 13, _ => 0 };
        glyph.Frame = new CGRect(x + 15, 21 + shift, 66, 67);
    }

    private static void Replace(UIImageView view, UIImage? image)
    {
        var previous = view.Image;
        view.Image = image;
        previous?.Dispose();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            Replace(shield, null);
            Replace(glyph, null);
            shield.Dispose();
            glyph.Dispose();
        }
        base.Dispose(disposing);
    }
}
#endif
