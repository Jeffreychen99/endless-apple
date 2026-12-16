using Endless.Apple.Protocol;

namespace Endless.Apple.World;

/// <summary>Map-authored 100 ms lightning bursts and the corresponding tinted light field.</summary>
internal sealed class DesktopLightFlicker(Random? random=null)
{
    private readonly Random random=random??Random.Shared;
    private IReadOnlyList<MapTile>[]? layers;
    private long nextTransition;
    private bool flashing;

    internal static bool UsesClock(WorldMap map)=>map.LightMode!=0 && map.AuthoredWeather.Kind==13;

    internal bool Update(WorldMap map,long now,ICollection<WorldSoundCue>? sounds)
    {
        if(!UsesClock(map)){layers=null;return map.LightMode==3;}
        if(!ReferenceEquals(layers,map.Layers))
        {
            layers=map.Layers;
            flashing=false;
            nextTransition=now+100*(12+random.Next(20));
        }
        if(now>=nextTransition)
        {
            flashing=!flashing;
            if(!flashing)nextTransition=now+100*(12+random.Next(20));
            else if(random.Next(6)<4)nextTransition=now+100*(2+random.Next(2));
            else
            {
                nextTransition=now+100*(4+random.Next(4));
                sounds?.Add(new WorldSoundCue(125,1){Bank=WorldSoundBank.Client});
            }
        }
        return flashing || map.LightMode==3;
    }

    internal static uint Shade(uint pixel,uint level,bool mutedRedGreen)
    {
        uint warm=mutedRedGreen?(level*2+1)/3:level;
        return (pixel&0xff000000u) | (((pixel&0x0000ff00u)*warm>>8)&0x0000ff00u)
            | (((pixel&0xffu)*warm>>8)&0xffu) | (((pixel&0x00ff0000u)*level>>8)&0x00ff0000u);
    }
}
