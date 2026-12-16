using System.Threading;

/// <summary>Per-fixture clock and timer queue. Advancement never waits for wall time.</summary>
internal sealed class ManualTimeProvider : TimeProvider
{
    private readonly object gate=new();
    private readonly List<ManualTimer> timers=[];
    private readonly List<(long Due,TaskCompletionSource Signal)> waiters=[];
    private long now;
    public override long TimestampFrequency=>1000;
    public override long GetTimestamp(){lock(gate)return now;}
    public override DateTimeOffset GetUtcNow()=>DateTimeOffset.UnixEpoch.AddMilliseconds(GetTimestamp());
    public override ITimer CreateTimer(TimerCallback callback,object? state,TimeSpan dueTime,TimeSpan period)
    {
        ArgumentNullException.ThrowIfNull(callback);
        var timer=new ManualTimer(this,callback,state);timer.Change(dueTime,period);return timer;
    }
    public Task WaitForTimerDueAsync(long due,CancellationToken token)
    {
        lock(gate)
        {
            if(timers.Any(t=>t.Due==due))return Task.CompletedTask;
            var signal=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            waiters.Add((due,signal));return signal.Task.WaitAsync(token);
        }
    }
    public void AdvanceTo(long target)
    {
        while(true)
        {
            ManualTimer? timer;
            lock(gate)
            {
                if(target<now)throw new ArgumentOutOfRangeException(nameof(target));
                timer=timers.Where(t=>!t.Disposed && t.Due!=long.MaxValue && t.Due<=target).OrderBy(t=>t.Due).FirstOrDefault();
                if(timer is null){now=target;return;}
                now=timer.Due;timer.Due=timer.Period>0?checked(now+timer.Period):long.MaxValue;
            }
            timer.Callback(timer.State);
        }
    }
    private sealed class ManualTimer(ManualTimeProvider owner,TimerCallback callback,object? state) : ITimer
    {
        public TimerCallback Callback {get;}=callback;
        public object? State {get;}=state;
        public long Due=long.MaxValue,Period;
        public bool Disposed;
        public bool Change(TimeSpan dueTime,TimeSpan period)
        {
            if(dueTime<Timeout.InfiniteTimeSpan || period<Timeout.InfiniteTimeSpan)throw new ArgumentOutOfRangeException(nameof(dueTime));
            lock(owner.gate)
            {
                if(Disposed)return false;
                Due=dueTime==Timeout.InfiniteTimeSpan?long.MaxValue:checked(owner.now+(long)dueTime.TotalMilliseconds);
                Period=(long)period.TotalMilliseconds;
                if(!owner.timers.Contains(this))owner.timers.Add(this);
                for(var i=owner.waiters.Count-1;i>=0;i--)
                    if(owner.waiters[i].Due==Due){owner.waiters[i].Signal.TrySetResult();owner.waiters.RemoveAt(i);}
                return true;
            }
        }
        public void Dispose(){lock(owner.gate){Disposed=true;owner.timers.Remove(this);}}
        public ValueTask DisposeAsync(){Dispose();return ValueTask.CompletedTask;}
    }
}
