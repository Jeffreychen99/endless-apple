using Endless.Apple.Protocol;

internal static class SessionTaskSelectionTests
{
    public static async Task<int> RunAsync()
    {
        var count=Run();var frames=0;var started=false;var sent=false;
        var world=new RechargedWorldState(42,timeProvider:new ManualTimeProvider());
        var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,RechargedWireVersion.Current0458);
        using var peer=new SyntheticPeerStream();using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var actor=Enumerable.Repeat((byte)1,52).ToArray();EoWire.Number(42,2).CopyTo(actor,0);EoWire.Number(100,3).CopyTo(actor,18);
        byte[] appearance=[12,49,.."Preview"u8.ToArray(),255,..actor,255];
        void Send(byte[] body,int key)=>peer.Receive(EoWire.Frame(RechargedSession.Transform(body,key,true)));
        Send(appearance,6);Send([5,7,3,4,1,254,254,1,254,254,1,255],6);
        session.PacketReceived+=(_,_,_)=>{if(started)frames++;};
        peer.Written=bytes=>
        {
            var body=RechargedSession.Transform(bytes.AsSpan(2),9,false);
            if(body[0]!=18 || body[1]!=31)return;
            if(frames>6)throw new Exception("Buffered network updates starved a queued movement command.");
            if(EoWire.Number(body.AsSpan(4,1))!=1)throw new Exception("Movement destination changed while dispatching buffered updates.");
            sent=true;count+=2;stop.Cancel();
        };
        try
        {
            await world.RunAsync(peer,session,new RechargedWelcome(1,21,0,0,164){SessionId=42},w=>
            {
                if(!w.Entered || started)return;
                started=true;for(var i=0;i<1000;i++)Send(appearance,20);
                if(!w.RequestMove(3))throw new Exception("Ready synthetic movement was rejected.");
            },stop.Token,(_,_)=>true);
        }
        catch(OperationCanceledException)when(sent){}
        if(!sent)throw new Exception("Buffered session fixture did not dispatch movement.");
        return count+1;
    }
    public static int Run()
    {
        var count=0;void Check(bool ok,string why){if(!ok)throw new Exception(why);count++;}
        var sources=Enumerable.Range(0,6).Select(_=>new TaskCompletionSource()).ToArray();
        var tasks=sources.Select(s=>s.Task).ToArray();var next=0;
        // Each selected source is replaced by new already-ready work, just as
        // buffered network reads and held controls can stay continuously ready.
        foreach(var source in sources)source.SetResult();
        for(var round=0;round<4;round++)for(var slot=0;slot<tasks.Length;slot++)
        {
            Check(SessionTaskSelection.CompletedIndex(tasks,ref next)==slot,"every ready source is served within one bounded round despite continuous network/input readiness");
            tasks[slot]=Task.FromResult(slot);
        }
        var sleeping=new TaskCompletionSource().Task;tasks=[sleeping,Task.CompletedTask,sleeping,Task.FromException(new IOException("Synthetic read error")),sleeping,Task.CompletedTask];next=2;
        Check(SessionTaskSelection.CompletedIndex(tasks,ref next)==3,"faulted ready work is selected so its original consumer observes the error");
        Check(SessionTaskSelection.CompletedIndex(tasks,ref next)==5,"sleeping work never blocks a ready deadline or tick");
        Check(SessionTaskSelection.CompletedIndex(tasks,ref next)==1,"ready input is served across wraparound");
        _ = tasks[3].Exception;return count;
    }
}
