namespace Endless.Apple.World;

public static class WorldEffectArtwork
{
    // Current72c4d4 selects PE resource101+(graphic-1)*10+layer.
    // EgfArchive accepts graphic IDs with the PE100 offset already removed.
    public static int Graphic(EffectDefinition definition,int layer)=>checked(1+(definition.Graphic-1)*10+layer);

    internal const int NativeHalfBlend=6; // 5c8710 truncates both channel halves before addition.
    public static byte BlendChannel(byte source,byte destination,int mode,int strength)
    {
        if(mode==1)return source;
        if(mode==NativeHalfBlend)return (byte)((source>>1)+(destination>>1));
        if(mode is not (2 or 3 or 4 or 5))return destination;
        var amount=mode>=4?Math.Clamp(strength,0,255):strength>0?Math.Clamp(strength,0,255):120;
        // Current mode2 interpolates source/destination; mode3 interpolates
        // toward their channel maximum (5c28b0). Both use a256 denominator.
        var goal=mode is 3 or 5?Math.Max(source,destination):source;
        return (byte)(destination+((goal-destination)*amount>>8));
    }
}
