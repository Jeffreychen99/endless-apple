using Endless.Apple.Protocol;

namespace Endless.Apple.World;

/// <summary>Original rain repeats one intensity-matched sample; snow and frost are silent.</summary>
public struct WeatherSoundCadence
{
    // 710a00 compares a Delphi date fraction equal to 1300ms.
    private const int PeriodMilliseconds=1300;
    private long next,nextThunderRoll;
    private const int ThunderRollMilliseconds=100;

    public WorldSoundCue? Sample(MapWeather weather,bool active,long now)
    {
        if(!active || weather.Kind!=7 || !weather.Active || now<next)return null;
        // Late/background ticks produce one current sample, never a backlog.
        next=now+PeriodMilliseconds;
        return new WorldSoundCue(7,1){Bank=WorldSoundBank.Weather,Variant=weather.Level};
    }

    public WorldSoundCue? SampleThunder(MapWeather weather,bool active,long now,Random rng)
    {
        if(!active || weather.Kind!=7 || !weather.Active || now<nextThunderRoll)return null;
        nextThunderRoll=now+ThunderRollMilliseconds;
        return rng.Next(30-weather.Level*5)==0?new WorldSoundCue(131+rng.Next(3),1){Bank=WorldSoundBank.Client}:null;
    }
}
