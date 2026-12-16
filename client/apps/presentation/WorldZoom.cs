using Endless.Apple.World;

namespace Endless.Apple.iOS;

/// <summary>One visible magnification range, independent of render-buffer density.</summary>
internal static class WorldZoom
{
    public const double Minimum=.25,Maximum=2.5,ReferenceWidth=WorldRasterBudget.ReferenceWidth;
    public static double Clamp(double zoom)=>Math.Clamp(zoom,Minimum,Maximum);
    public static double Magnification(WorldView view)=>view.Scale*ReferenceWidth/view.Camera.Width;
    public static double Scale(double zoom,int width)=>zoom*width/ReferenceWidth;
    public static int RasterWidth(double zoom)=>WorldRasterBudget.Width(zoom);
}
