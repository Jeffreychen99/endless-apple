internal static class ManualTimeProviderTests
{
    public static int Run()
    {
        var checks=0;
        void Check(bool ok,string why){if(!ok)throw new Exception("Manual clock: "+why);checks++;}
        var clock=new ManualTimeProvider();var other=new ManualTimeProvider();
        var order=new List<long>();
        using var timer=clock.CreateTimer(_=>order.Add(clock.GetTimestamp()),null,TimeSpan.FromMilliseconds(10),TimeSpan.FromMilliseconds(10));
        clock.AdvanceTo(9);Check(order.Count==0,"no early callback");
        clock.AdvanceTo(10);Check(order.SequenceEqual([10L]),"exact deadline fires");
        clock.AdvanceTo(30);Check(order.SequenceEqual([10L,20L,30L]),"periodic timers fire at each due timestamp");
        Check(other.GetTimestamp()==0 && clock.GetUtcNow()==DateTimeOffset.UnixEpoch.AddMilliseconds(30),"fixtures isolated; wall and monotonic clocks advance together");
        timer.Change(Timeout.InfiniteTimeSpan,Timeout.InfiniteTimeSpan);clock.AdvanceTo(40);Check(order.Count==3,"disabled timer does not fire");
        timer.Change(TimeSpan.FromMilliseconds(5),Timeout.InfiniteTimeSpan);clock.AdvanceTo(45);clock.AdvanceTo(100);Check(order.Count==4 && order[^1]==45,"changed one-shot fires only once");
        timer.Dispose();Check(!timer.Change(TimeSpan.Zero,TimeSpan.Zero),"disposed timer cannot be rearmed");
        using var cancel=new CancellationTokenSource();var canceled=Task.Delay(TimeSpan.FromSeconds(20),clock,cancel.Token);cancel.Cancel();clock.AdvanceTo(20100);Check(canceled.IsCanceled,"cancellation removes scheduled delay");
        var delay=Task.Delay(TimeSpan.FromMilliseconds(100),clock);clock.AdvanceTo(20199);Check(!delay.IsCompleted,"Task.Delay observes virtual just-before boundary");
        clock.AdvanceTo(20200);Check(delay.IsCompletedSuccessfully,"Task.Delay wakes at virtual deadline");
        try{clock.AdvanceTo(20199);throw new Exception("Backwards clock accepted");}catch(ArgumentOutOfRangeException){checks++;}
        return checks;
    }
}
