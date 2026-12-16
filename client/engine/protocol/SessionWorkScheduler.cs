namespace Endless.Apple.Protocol;

internal enum SessionWork { Network,Input,MovementTimeout,TransitionTimeout,PickupTimeout,Tick,HeldMovement }

/// <summary>Fair ready-work selection; never dispatches commands or changes world state.</summary>
internal sealed class SessionWorkScheduler
{
    private readonly Task[] pending=new Task[7];
    private int next,networkBatch;
    private readonly Task sleeping=new TaskCompletionSource().Task;
    // Read-ahead can make every read complete synchronously. Give the owning
    // context a turn after a bounded burst so it can process touch/display work.
    public bool YieldAfterNetwork()
    {if(++networkBatch<16)return false;networkBatch=0;return true;}
    public Task<Task> WaitAsync(Task reading,Task input,Task movement,
        Task transition,Task pickup,Task tick,Task? heldMovement=null)
    {
        pending[0]=reading;pending[1]=input;pending[2]=movement;
        pending[3]=transition;pending[4]=pickup;pending[5]=tick;pending[6]=heldMovement??sleeping;
        return Task.WhenAny(pending);
    }
    public SessionWork TakeReady()=>(SessionWork)SessionTaskSelection.CompletedIndex(pending,ref next);
}
