using Foundation;
using UIKit;

namespace Endless.Apple.iOS;

/// <summary>iPhone bundles are flat; Catalyst resources live under Contents/Resources.</summary>
internal static class ClientBundle
{
    public static string ResourceRoot=>NSBundle.MainBundle.ResourcePath??NSBundle.MainBundle.BundlePath;
    public static string WorldAssets=>File("WorldAssets");
    public static string File(string relativePath)=>Path.Combine(ResourceRoot,relativePath);
    // Callers own the returned native image; missing artwork must fail at its actual path.
    public static UIImage Image(string relativePath)=>UIImage.FromFile(File(relativePath))
        ??throw new InvalidDataException($"Bundled artwork is missing: {relativePath}.");
}
