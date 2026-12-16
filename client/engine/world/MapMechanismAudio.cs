using Endless.Apple.Protocol;
namespace Endless.Apple.World;

public static class MapMechanismAudio
{
    // Current46f5d0..46f663 uses client124 for all due IDs, including silent
    // activation switches. Only the nearest eligible position contributes gain.
    public static WorldSoundCue? Countdown(IReadOnlyList<MapMechanism> mechanisms,IReadOnlyList<int> ids,int listenerX,int listenerY)
    {
        var gain=0f;
        foreach(var mechanism in mechanisms)
            if(ids.Contains(mechanism.Id))gain=Math.Max(gain,WorldSoundCue.DistanceGain(mechanism.X,mechanism.Y,listenerX,listenerY));
        return gain>0?new WorldSoundCue(124,gain){Bank=WorldSoundBank.Client}:null;
    }
    // Current468434: one cue per receipt, maximum positional gain, last nonzero
    // override in map order. The override applies only to activation value1.
    public static WorldSoundCue? Receipt(IReadOnlyList<MapMechanism> mechanisms,int id,int activation,int listenerX,int listenerY)
    {
        var sound=activation==0?2:1;var gain=0f;
        foreach(var mechanism in MapMechanismIndex.For(mechanisms).WithId(id))
        {
            if(mechanism.Silent)continue;
            gain=Math.Max(gain,WorldSoundCue.DistanceGain(mechanism.X,mechanism.Y,listenerX,listenerY));
            if(activation==1 && mechanism.ActivationSound>0)sound=mechanism.ActivationSound;
        }
        return gain>0?new WorldSoundCue(sound,gain){Bank=WorldSoundBank.Switch}:null;
    }
}
