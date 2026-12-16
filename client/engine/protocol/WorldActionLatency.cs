namespace Endless.Apple.Protocol;

public enum WorldTimedAction { Movement,Attack }
public readonly record struct WorldActionTiming(long Id,int Scene,WorldTimedAction Action,long InputAt,
    long? SentAt=null,long? WriteCompletedAt=null,long? ConfirmedAt=null,long? PresentedAt=null,WorldActionOutcome Outcome=WorldActionOutcome.Queued);

/// <summary>Opt-in bounded diagnostic samples, never an action scheduler or a prediction source.</summary>
public sealed class WorldActionLatency
{
    private readonly object gate=new();
    private readonly WorldActionTiming[] samples=new WorldActionTiming[32];
    private long serial;
    public long Begin(WorldTimedAction action,int scene,long now)
    {
        lock(gate){var id=++serial;samples[id%samples.Length]=new(id,scene,action,now);return id;}
    }
    public void Sent(long id,long now)
    {
        if(id<=0)return;
        lock(gate){ref var sample=ref samples[id%samples.Length];if(sample.Id==id && now>=sample.InputAt)sample=sample with {SentAt=now,Outcome=WorldActionOutcome.Sent};}
    }
    public void Written(long id,long now)
    {
        if(id<=0)return;
        lock(gate){ref var sample=ref samples[id%samples.Length];if(sample.Id==id && sample.SentAt is {} sent && now>=sent)sample=sample with {WriteCompletedAt=now};}
    }
    public void Cancel(long id)
    {
        if(id<=0)return;
        lock(gate){ref var sample=ref samples[id%samples.Length];if(sample.Id==id && sample.SentAt is null)sample=sample with {Outcome=WorldActionOutcome.Canceled};}
    }
    public void CancelOtherScenes(int scene)
    {
        lock(gate)for(var i=0;i<samples.Length;i++)
            if(samples[i].Id>0 && samples[i].Scene!=scene && samples[i].Outcome is WorldActionOutcome.Queued or WorldActionOutcome.Sent)
                samples[i]=samples[i] with {Outcome=samples[i].SentAt is null?WorldActionOutcome.Canceled:WorldActionOutcome.Uncertain};
    }
    public long Confirm(WorldTimedAction action,int scene,long now)
    {
        lock(gate)
        {
            var index=-1;
            for(var i=0;i<samples.Length;i++)
            {
                var sample=samples[i];
                if(sample.Id==0 || sample.Scene!=scene || sample.Action!=action || sample.Outcome!=WorldActionOutcome.Sent || sample.SentAt>now)continue;
                // Current replies carry no input ID. Do not invent a pairing if multiple writes are outstanding.
                if(index>=0)return 0;
                index=i;
            }
            if(index<0)return 0;
            samples[index]=samples[index] with {ConfirmedAt=now,Outcome=WorldActionOutcome.Confirmed};return samples[index].Id;
        }
    }
    public long LatestConfirmed(WorldTimedAction action,int scene)
    {
        lock(gate){long id=0;foreach(var sample in samples)if(sample.Scene==scene && sample.Action==action && sample.Outcome==WorldActionOutcome.Confirmed)id=Math.Max(id,sample.Id);return id;}
    }
    public void Presented(long id,long now)
    {
        if(id<=0)return;
        lock(gate){ref var sample=ref samples[id%samples.Length];if(sample.Id==id && sample.ConfirmedAt is {} confirmed && sample.PresentedAt is null && now>=confirmed)sample=sample with {PresentedAt=now};}
    }
    public IReadOnlyList<WorldActionTiming> Snapshot()
    {lock(gate)return Array.AsReadOnly(samples.Where(s=>s.Id>0).OrderBy(s=>s.Id).ToArray());}
}
