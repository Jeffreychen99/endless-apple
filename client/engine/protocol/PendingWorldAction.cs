namespace Endless.Apple.Protocol;

/// <summary>Single-writer request bookkeeping; owners retain eligibility and outcome policy.</summary>
internal sealed class PendingWorldAction<TCommand> where TCommand:struct
{
    public WorldActionOutcome Outcome {get;private set;}
    public TCommand? Command {get;private set;}
    public bool Sent=>Outcome==WorldActionOutcome.Sent;
    public long Deadline {get;private set;}
    public void Begin(TCommand command,long now)
    {Command=command;Outcome=WorldActionOutcome.Queued;Deadline=now+WorldRequestTimeouts.InteractionMilliseconds;}
    public void MarkSent(long now)
    {Outcome=WorldActionOutcome.Sent;Deadline=now+WorldRequestTimeouts.InteractionMilliseconds;}
    public bool IsDue(long now)=>Deadline>0 && now>=Deadline;
    public void Clear(WorldActionOutcome outcome=WorldActionOutcome.Idle){Command=null;Deadline=0;Outcome=outcome;}
}
