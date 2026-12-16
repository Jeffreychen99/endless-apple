using Endless.Apple.Protocol;

namespace Endless.Apple.World;

/// <summary>Original gfx003/5 fishing rod and float crops (6f1b0c,6f4048,449224).</summary>
internal static class FishingPresentation
{
    // The mobile crop offsets predate the desktop ground projection audit.
    // 40cd60/40cd89 draw floor top-left at (278,134), so its center is (310,150).
    // 6f3040 passes (310,102), adding 18 X when facing right. With the
    // offsets in 6f4048 the float lands at (-45, -30) or (33, -30) from
    // floor center for front-facing poses. The back-facing Y is -66.
    internal static (int X,int Y) DesktopAdjustment=>(9,-6);
    // The right/front rod uses (-27,-2) from the float, unlike the
    // right/back rod's (-30,-4) at 6f4180 and 6f41e9.
    internal static (int X,int Y) DesktopRodAdjustment(int direction)=>(direction&3)==3?(12,-4):DesktopAdjustment;
    // CharacterLayer.Top is relative to the shared 58-pixel player-body anchor.
    private static readonly CharacterLayer[] rods=[
        new(3,5,-52,32,false,0,44,34,11),
        new(3,5,-52,-4,false,35,44,38,42),
        new(3,5,-6,-6,false,74,44,34,42),
        new(3,5,-6,30,false,0,57,34,11)];
    private static readonly CharacterLayer[][] floats=Enumerable.Range(0,4).Select(direction=>Enumerable.Range(0,15)
        .Select(frame=>new CharacterLayer(3,5,direction<2?-54:24,direction is 0 or 3?34:-2,false,frame*10,0,9,42)).ToArray()).ToArray();
    internal static CharacterLayer Rod(int direction)=>rods[direction&3];
    internal static CharacterLayer Float(int direction,WorldFishing fishing,long now)=>Float(direction,Frame(fishing,now));
    internal static CharacterLayer Float(int direction,int frame)=>floats[direction&3][Math.Clamp(frame,0,14)];
    internal static CharacterLayer? Ripple(int direction,DesktopFishingClock.Sample sample)
    {
        if(sample.Ripple==0)return null;
        var x=direction<2?-54:24;var y=direction is 0 or 3?34:-2;
        return sample.Ripple==1?new(3,5,x-6,y+34,false,114,43+sample.RippleFrame*13,21,12,178):
            new(3,5,x+(sample.Ripple==2?-11:9),y+35,false,137,44+(sample.RippleFrame+(sample.Ripple==2?-1:1))*10,10,8,76);
    }
    internal static int Frame(WorldFishing fishing,long now)
    {
        return FrameAtTick(fishing.Event,(int)Math.Clamp(fishing.TickAt(now),0,35));
    }
    internal static int FrameAtTick(int kind,int tick)
    {
        if(tick==0)return 0;
        return kind switch
        {
            // Preserve assignment order in5ac468: these are not linear sequences.
            1 when tick<=21=>tick<5?8:tick>19?7:9,
            3 when tick<=34=>tick<3?6:tick<4?10:tick<5?11:tick<6?12:tick<7?13:tick<30?14:tick<31?6:tick<32?7:tick<33?8:9,
            _=>0
        };
    }
    internal static (int X,int Y)? Catch(int direction,WorldFishing fishing,long now)
    {
        var tick=fishing.TickAt(now);
        if(fishing.CurrentEvent(now)!=3 || fishing.ItemId<=0 || tick is <4 or >=25)return null;
        var lift=tick switch{4=>18,5=>12,6=>6,_=>0};
        return ((direction&3)<2?-50:28,(direction&3) is 0 or 3?24+fishing.Lift+lift:-12+fishing.Lift+lift);
    }
}
