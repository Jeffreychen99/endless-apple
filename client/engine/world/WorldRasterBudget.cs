namespace Endless.Apple.World;

/// <summary>Preserve zoom-out detail with a bounded two-times reference raster.</summary>
public static class WorldRasterBudget
{
    public const int ReferenceWidth=320;
    public static int Width(double magnification)
    {
        if(!double.IsFinite(magnification) || magnification<=0)throw new ArgumentOutOfRangeException(nameof(magnification));
        return Math.Max(1,(int)Math.Round(ReferenceWidth/Math.Max(.5,magnification)));
    }
}
