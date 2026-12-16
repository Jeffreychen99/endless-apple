namespace Endless.Apple.World;

/// <summary>Current embedded wall-header pixels; archive-owned rasters stay unchanged.</summary>
internal sealed record WallArtwork(Raster Sprite,int Frames,bool DoorFrames,int HeaderVariant,int StyleOperand,int StrengthOperand)
{
    internal static WallArtwork Read(Raster source,bool objectSheet=false)
    {
        var fallback=objectSheet?1:PreparedScenery.WallFrameCount(source.Width);
        if(source.Width<2 || source.Rgba.Length<8 || source.Rgba[0]!=8 || source.Rgba[1]!=8 || source.Rgba[2] is not (8 or 16))
            return new(source,fallback,false,0,0,0);
        // Embedded RGB(8,8,8/16) at(0,0), operands at(1,0).
        // Current object loader618fc0 retains separate frame/blend operands.
        var mode=source.Rgba[4];var strength=source.Rgba[6];
        var frames=mode switch {8=>!objectSheet && source.Width==64?2:1,16=>2,24=>8,_=>4};
        if(source.Width%frames!=0)return new(source,fallback,false,0,0,0);
        var pixels=(byte[])source.Rgba.Clone();
        // The original restores both header pixels from pixel2 when its
        // red+2*green exceeds32, otherwise replaces them with the color key.
        if(source.Width>2 && source.Rgba[8]+2*source.Rgba[9]>32)
        {source.Rgba.AsSpan(8,4).CopyTo(pixels.AsSpan(0,4));source.Rgba.AsSpan(8,4).CopyTo(pixels.AsSpan(4,4));}
        else pixels.AsSpan(0,8).Clear();
        return new(new(source.Width,source.Height,pixels),frames,!objectSheet && mode==8 && source.Width==64,source.Rgba[2],source.Rgba[5],strength);
    }
}
