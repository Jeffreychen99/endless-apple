using Endless.Apple.World;
internal static class DesktopMapGlowVariantTests
{
    internal static int Run()
    {
        var checks=0;void Check(bool value,string why){if(!value)throw new Exception(why);checks++;}
        Check(DesktopMapGlowPresentation.Diameter(12,10,true)==90 && DesktopMapGlowPresentation.Diameter(12,1,true)==10 &&
            DesktopMapGlowPresentation.Diameter(12,11,true)==93,"variant12 changes the diameter before centering and preserves its minimum");
        Check(DesktopMapGlowPresentation.Strength(12,100,0,false,0,49)==40,"variant12 subtracts bounded noise before native quality truncation");
        Check(DesktopMapGlowPresentation.Strength(12,1,0,false,0,uint.MaxValue)==0,"variant12 handles a zero random divisor");
        Check(DesktopMapGlowPresentation.Strength(15,100,0,false,4,0)==0 && DesktopMapGlowPresentation.Strength(15,100,0,false,0,0)==80,
            "variant15 follows the recovered nine-frame pulse");
        Check(DesktopMapGlowPresentation.Strength(17,100,0,true,0,0)==56 && DesktopMapGlowPresentation.Strength(17,100,0,false,0,0)==40 &&
            DesktopMapGlowPresentation.Strength(17,100,0,false,0,1)==80,"variant17 uses separate alternate and one-in-six flicker rules");
        Check(DesktopMapGlowPresentation.Strength(18,100,0,false,4,0)==40 && DesktopMapGlowPresentation.Strength(18,100,0,false,0,0)==60,
            "variant18 truncates the half-strength operand before pulsing");
        Check(DesktopMapGlowPresentation.Strength(17,99,0,true,0,1)==55,"original0.7 remains extended until truncation at an integer boundary");
        foreach(var kind in new[]{10,11,16,24})foreach(var alternate in new[]{false,true})foreach(var strength in new[]{0,1,37,100,250,255})
            Check(DesktopMapGlowPresentation.Strength(kind,strength,1,alternate,3,7)==DesktopEffectEmission.Strength(strength,0,1,alternate),"plain glow variants retain original byte wrapping and shared quality adjustment");
        foreach(var kind in new[]{12,15,17,18})foreach(var frame in Enumerable.Range(0,9))foreach(var alternate in new[]{false,true})
        {
            var value=unchecked((byte)(137+1+(alternate?1:0)));double pulse=Math.Abs(frame-4)/4.0;
            if(kind==12)value=unchecked((byte)(value-17%(value/2)));
            if(kind==15)value=(byte)(int)(value*pulse);
            if(kind==17 && alternate)value=(byte)(int)(value*.7);
            if(kind==18){value=(byte)(value/2);value=(byte)(int)(value+value*pulse/2);}
            var expected=(byte)(int)(value*(double).8f);
            Check(DesktopMapGlowPresentation.Strength(kind,137,1,alternate,frame,17)==expected,"all native pulse phases match the independent scalar variant reference");
        }
        return checks;
    }
}
