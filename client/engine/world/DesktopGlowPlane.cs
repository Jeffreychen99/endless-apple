namespace Endless.Apple.World;

/// <summary>Bounded row-major view of the native column-major glow plane.</summary>
internal static class DesktopGlowPlane
{
    internal static byte Read(ReadOnlySpan<byte> alpha,int diameter,int x,int y)
        =>(uint)x<(uint)diameter && (uint)y<(uint)diameter?alpha[y*diameter+x]:(byte)0;
    internal static void Write(Span<byte> alpha,int diameter,int x,int y,byte value)
    {if((uint)x<(uint)diameter && (uint)y<(uint)diameter)alpha[y*diameter+x]=value;}
}
