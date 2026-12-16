using Endless.Apple.Protocol;
namespace Endless.Apple.World;

public static class CharacterLifePresentation
{
    // 40c03c oscillates by three from 0 to 60 on viewport renders.
    // Downed actors use this value plus 140 at 410c05, independent of skin.
    internal const int DesktopCycleFrames=40;
    internal static int DesktopOpacity(int phase)=>140+3*Math.Min(phase,DesktopCycleFrames-phase);
    internal static int SkullFrame(long started,long now)
    {
        long ticks=Math.Max(0,now/RechargedWorldState.ActorTickMilliseconds-started/RechargedWorldState.ActorTickMilliseconds);
        return (ticks%4) switch {0=>1,1=>4,2=>3,_=>2};
    }
    // Windows 5b66da seeds eight ticks and 5ace01 decrements on the actor timer.
    internal static int RecoveryTicks(long? started,long now)
        =>started is {} at && at<=now
            ?(int)Math.Max(0,8-(now/RechargedWorldState.ActorTickMilliseconds-at/RechargedWorldState.ActorTickMilliseconds)):0;

    // Mobile transition: retain the confirmed body until the server replaces it.
    // Skin7 is original ghost artwork; never manufacture a ghost or a respawn.
    public static int Opacity(WorldActor actor,long now)=>actor.Dead && actor.Skin!=7 && actor.DeathStartedMilliseconds is {} started
        ?255-(int)Math.Clamp(now-started,0,500)*127/500:255;
}
