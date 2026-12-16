/// <summary>Drive installed 100ms session ticks in order, waiting for each tick before advancing.
/// This is a fixture driver, never an alternate game clock or production scheduler.</summary>
internal sealed class VirtualSessionPump(ManualTimeProvider clock,Func<CancellationToken,Task>? drainInput=null)
{
    private TaskCompletionSource? pulse;
    public void Tick()=>pulse?.TrySetResult();
    public async Task RunAsync(Task session,CancellationToken token)
    {
        async Task<bool> Until(Task milestone)
        {
            if(await Task.WhenAny(milestone,session).WaitAsync(token)==session){await session;return false;}
            await milestone.WaitAsync(token);return true;
        }
        for(var due=100;!session.IsCompleted;due+=100)
        {
            if(due>60000)throw new Exception("Synthetic session did not finish within 60 virtual seconds.");
            if(drainInput is not null && !await Until(drainInput(token)))return;
            if(!await Until(clock.WaitForTimerDueAsync(due,token)))return;
            pulse=new(TaskCreationOptions.RunContinuationsAsynchronously);clock.AdvanceTo(due);
            if(!await Until(pulse.Task))return;
        }
        await session;
    }
}
