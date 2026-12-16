namespace Endless.Apple.World;

/// <summary>Current wall blend modes; deterministic time replaces the desktop per-draw RNG.</summary>
internal static class WallPresentation
{
    internal static (int Mode,int Strength) Blend(int style,int strength,int tileType,long now,DesktopSceneryBlendClock? desktop=null)
    {
        if(style==0 && tileType is <54 or >57)return (0,255);
        var amount=tileType is >=54 and <=57?80:strength;
        if(tileType==57)amount=100;
        else
        {
            var tick=(ulong)Math.Max(0,now)/50;
            var sample=unchecked((uint)tick*0x9e3779b9u);sample^=sample>>16;
            var percent=desktop?.Percent(style)??((style%6) switch
            {
                2=>80+(int)(sample%21),
                3=>sample%3==0?0:50+(int)(sample%51),
                4=>20+(int)(tick%20<=10?tick%20:20-tick%20)*8,
                5=>(int)(tick%40<=20?tick%40:40-tick%40)*3,
                _=>100
            });
            // The desktop stores the scaled operand as float, then uses
            // TruncateExtendedToInt64(62cc14), rather than nearest rounding.
            amount=desktop is null?(int)Math.Round(amount*percent/100.0):(int)(float)(amount*percent/100.0);
        }
        return (style<=5?4:5,Math.Clamp(amount,0,255));
    }
}
