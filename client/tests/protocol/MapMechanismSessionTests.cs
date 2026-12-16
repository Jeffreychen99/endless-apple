using Endless.Apple.Protocol;

internal static class MapMechanismSessionTests
{
    public static async Task<int> RunAsync()
    {
        var clock=new ManualTimeProvider();var world=new RechargedWorldState(42,timeProvider:clock);
        var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,RechargedWireVersion.Current0459);
        using var peer=new SyntheticPeerStream();using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var active=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var sent=false;var expired=false;var checks=0;
        void Check(bool value,string reason){if(!value)throw new Exception(reason);checks++;}
        void Send(byte[] body)=>peer.Receive(EoWire.Frame(RechargedSession.Transform(body,world.Entered?20:6,true)));
        var enter=RechargedIdentifiers0459.Outgoing(5,30);
        Send([enter.Action,enter.Family,3,4,1,254,254,1,254,254,1,255]);
        void Changed(RechargedWorldState s)
        {
            if(!s.Entered)return;
            if(!sent){sent=true;Send([16,41,..EoWire.Number(4,1),..EoWire.Number(1,1),..EoWire.Number(2,1),..EoWire.Number(1,2)]);return;}
            if(!s.MapMechanismStates.TryGetValue(4,out var state))return;
            if(state.Active){active.TrySetResult();return;}
            Check(active.Task.IsCompleted,"expiry follows an actual active receipt");
            Check(state.Dial==2 && state.LifetimeUnits==0,"session publishes reset while retaining dial");
            expired=true;stop.Cancel();
        }
        var run=world.RunAsync(peer,session,new RechargedWelcome(1,21,0,0,164){SessionId=42},Changed,stop.Token);
        try
        {
            await active.Task.WaitAsync(stop.Token);
            await peer.WaitForInputIdleAsync(stop.Token);
            await clock.WaitForTimerDueAsync(100,stop.Token);
            clock.AdvanceTo(2000);
            await run;
        }
        catch(OperationCanceledException)when(expired){}
        finally
        {
            stop.Cancel();try{await run;}catch(OperationCanceledException)when(stop.IsCancellationRequested){}
        }
        Check(expired,"session timer resets mechanism without another server packet");
        return checks;
    }
}
