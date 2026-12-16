namespace Endless.Apple.Protocol;

public sealed partial class RechargedWorldState
{
    private readonly Queue<WorldSoundCue> mechanismSounds=[];
    public Func<int,int,WorldSoundCue?>? MechanismSound {get;set;}
    public Func<IReadOnlyList<int>,WorldSoundCue?>? MechanismTimerSound {get;set;}
    private bool TickMechanismSounds(long now)
    {
        var ids=switches.TakeTimerSoundIds(now);
        if(ids.Count==0 || TransitionPending || mechanismSounds.Count>=32 || MechanismTimerSound?.Invoke(ids) is not {} cue || cue.Gain<=0)return false;
        mechanismSounds.Enqueue(cue);return true;
    }
    public WorldSoundCue[] TakeMechanismSoundCues()=>QueueSnapshot.Drain(mechanismSounds);
    private bool ReceiveMechanism(ReadOnlySpan<byte> data)
    {
        if(!switches.ApplyMechanism(data,NowMilliseconds))return false;
        // Admission follows complete packet validation, never partial decoding.
        if(!TransitionPending && mechanismSounds.Count<32 &&
           MechanismSound?.Invoke(EoWire.Number(data[..1]),EoWire.Number(data.Slice(1,1))) is {} cue && cue.Gain>0)
            mechanismSounds.Enqueue(cue);
        return true;
    }
}
