namespace Endless.Apple.World;

/// <summary>Exact byte×binary64 products retained by the Windows x87 register.</summary>
internal static class DesktopGlowArithmetic
{
    // Original0.7 at5c0e18 and2.8 at5c0e28 share this53-bit significand.
    // Multiplication by a byte fits61bits. A double would round e.g.100×0.7
    // up to70 before truncating; the original extended product truncates to69.
    private const long Significand=0x16666666666666L;
    internal static int SevenTenths(byte value)=>(int)(value*Significand>>53);
    internal static int FourteenFifths(byte value)=>(int)(value*Significand>>51);
}
