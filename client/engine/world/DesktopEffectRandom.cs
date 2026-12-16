namespace Endless.Apple.World;

/// <summary>Visual-only64-bit generator recovered from Borland helper62d274.</summary>
internal struct DesktopEffectRandom(ulong seed)
{
    private ulong state=seed;
    internal uint Next()
    {
        state=unchecked(state*0x15a00004e35UL+1);
        return (uint)(state>>32)&0x7fffffffu;
    }
}
