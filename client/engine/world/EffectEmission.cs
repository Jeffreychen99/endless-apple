namespace Endless.Apple.World;

/// <summary>Official0.4.59 5c14c8: an attached effect's separate radial color field.</summary>
internal readonly record struct EffectEmission(int Size,int Strength,int Color)
{
    internal static EffectEmission? At(EffectDefinition definition,long age)
    {
        var frame=definition.FrameAt(age);
        if(frame is null || frame.Mode<1)return null;
        var operands=frame.Mode==1?definition.AuxiliaryOperands:frame.ExtendedOperands;
        return operands.Count>=3 && operands[0]>0 && operands[1]>0
            ?new(operands[0],operands[1],operands[2]):null;
    }

    private static readonly (byte R,byte G,byte B)[] Colors=
    [(255,255,255),(255,245,180),(255,255,0),(255,195,50),(255,180,0),(255,0,0),
     (255,0,127),(255,155,100),(200,60,240),(127,0,255),(0,0,255),(175,200,255),
     (220,245,255),(100,255,255),(100,255,200),(0,255,0),(175,255,50),(100,100,100),(8,8,8)];

    internal static (byte R,byte G,byte B) DesktopColor(int color)=>Colors[Math.Min(unchecked((byte)color),Colors.Length-1)];

    internal void DrawDesktop(Raster target,int x,int y,double scale,long now,int identity,bool alternate)
    {
        // Keep visual flicker stable between100ms environment frames, including
        // higher-frequency movement draws; each attached identity gets its own sample.
        var sample=unchecked((uint)(now/100)*0x9e3779b9u^(uint)identity*0x85ebca6bu);sample^=sample>>16;
        var diameter=DesktopEffectEmission.Diameter(Size);
        var left=x+6-diameter/2;var top=y+8-diameter/2;
        var x0=target.Width/2.0+(left-target.Width/2.0)*scale;
        var y0=target.Height/2.0+(top-target.Height/2.0)*scale;
        if(x0>=target.Width || y0>=target.Height || x0+diameter*scale<=0 || y0+diameter*scale<=0)return;
        var strength=DesktopEffectEmission.Strength(Strength,(int)(sample%10),(int)(sample/10%2),alternate);
        var color=DesktopColor(Color);
        DesktopGlowMask.Get(diameter,strength).Blend(target,left,top,color.R,color.G,color.B,scale);
    }

    internal void Draw(Raster target,int x,int y,double scale,long now)
    {
        var diameter=Size<=10?Size*10:(Size*150-1500)/40+100;
        diameter=Math.Clamp(diameter,1,250);
        var radius=diameter/2.0;
        var cx=target.Width/2.0+(x+6-target.Width/2.0)*scale;
        var cy=target.Height/2.0+(y+8-target.Height/2.0)*scale;
        var sample=unchecked((uint)(now/100)*0x9e3779b9u);sample^=sample>>16;
        var strength=Math.Clamp(Strength+(int)(sample%10),0,100)*255/100.0;
        var color=Colors[Math.Clamp(Color,0,Colors.Length-1)];
        var mask=scale==1?RadialEmissionMask.Get(diameter):null;
        for(var py=Math.Max(0,(int)Math.Floor(cy-radius*scale));py<Math.Min(target.Height,(int)Math.Ceiling(cy+radius*scale));py++)
        for(var px=Math.Max(0,(int)Math.Floor(cx-radius*scale));px<Math.Min(target.Width,(int)Math.Ceiling(cx+radius*scale));px++)
        {
            var dx=(px-cx)/scale;var dy=(py-cy)/scale;
            var radial=mask is null?Math.Max(0,1-Math.Sqrt(dx*dx+dy*dy)/radius):mask.Values[((int)dy+mask.Extent)*mask.Width+(int)dx+mask.Extent];
            var amount=(int)Math.Round(radial*strength);
            if(amount<=0)continue;
            var offset=(py*target.Width+px)*4;
            target.Rgba[offset]=(byte)(target.Rgba[offset]+((color.R-target.Rgba[offset])*amount>>8));
            target.Rgba[offset+1]=(byte)(target.Rgba[offset+1]+((color.G-target.Rgba[offset+1])*amount>>8));
            target.Rgba[offset+2]=(byte)(target.Rgba[offset+2]+((color.B-target.Rgba[offset+2])*amount>>8));
        }
    }
}
