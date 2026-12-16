using Endless.Apple.Protocol;

internal static class ClientReliabilityTests
{
    public static int Run()
    {
        var checks=0;
        void Check(bool value,string why){if(!value)throw new Exception(why);checks++;}
        void Reject(Action action){try{action();throw new Exception("Invalid transfer accepted.");}catch(InvalidDataException){checks++;}}
        var action=new PendingWorldAction<int>();
        action.Begin(7,0);Check(action.Outcome==WorldActionOutcome.Queued,"queued is not sent");
        action.MarkSent(3);Check(action.Outcome==WorldActionOutcome.Sent,"sent is not confirmed");
        action.Clear(WorldActionOutcome.Uncertain);Check(action.Command is null && action.Outcome==WorldActionOutcome.Uncertain,"uncertainty survives removal from pending queue");
        action.Begin(8,4);action.Clear(WorldActionOutcome.Rejected);Check(action.Outcome==WorldActionOutcome.Rejected,"definite refusal differs from uncertainty");
        Check(WorldTransferReconciliation.Accepted(495,0,250,245,495,false,true)==245,"live-reported partial bank limit conserves every ore");
        Check(WorldTransferReconciliation.Accepted(250,245,495,0,245,true)==245,"matching withdrawal conserves items");
        Check(WorldTransferReconciliation.Accepted(100,200,80,220,20,false)==20,"bank currency transfer uses same conservation check");
        Reject(()=>WorldTransferReconciliation.Accepted(495,0,250,495,495,false,true));
        Reject(()=>WorldTransferReconciliation.Accepted(495,0,250,245,495,false));
        Reject(()=>WorldTransferReconciliation.Accepted(10,0,11,1,2,false,true));
        Reject(()=>WorldTransferReconciliation.Accepted(10,5,10,5,2,false,true));
        Reject(()=>WorldTransferReconciliation.Accepted(0,int.MaxValue,int.MaxValue,-1,int.MaxValue,true));
        var owner=new ConnectionAttemptOwner();using var first=new CancellationTokenSource();using var second=new CancellationTokenSource();
        owner.Attach(first);owner.Cancel();Check(first.IsCancellationRequested && ReferenceEquals(owner.Current,first),"cancel retains ownership through teardown");
        try{owner.Attach(second);throw new Exception("Overlapping connection admitted.");}catch(InvalidOperationException){checks++;}
        owner.Complete(first);owner.Attach(second);owner.Complete(first);Check(ReferenceEquals(owner.Current,second),"old cleanup cannot release a newer session");
        owner.Cancel();owner.Complete(second);Check(second.IsCancellationRequested && owner.Current is null,"explicit cleanup releases next connection");
        var trace=new WorldActionLatency();var id=trace.Begin(WorldTimedAction.Attack,1,1000);
        trace.Sent(id,1100);trace.Written(id,1105);Check(trace.Confirm(WorldTimedAction.Attack,1,1120)==id,"one write can correlate a server outcome");
        var frameId=trace.LatestConfirmed(WorldTimedAction.Attack,1);trace.Presented(frameId,1136);
        var sample=trace.Snapshot().Single();Check(sample.WriteCompletedAt==1105 && sample.SentAt-sample.InputAt==100 && sample.ConfirmedAt-sample.SentAt==20 && sample.PresentedAt-sample.ConfirmedAt==16,"separate queue, server and frame latency");
        trace.Presented(frameId,1200);Check(trace.Snapshot().Single().PresentedAt==1136,"later frames never overwrite first presentation");
        var a=trace.Begin(WorldTimedAction.Movement,1,1200);var b=trace.Begin(WorldTimedAction.Movement,1,1201);trace.Sent(a,1202);trace.Sent(b,1203);
        Check(trace.Confirm(WorldTimedAction.Movement,1,1210)==0,"ambiguous server reply is not assigned an invented input ID");
        trace.CancelOtherScenes(2);Check(trace.Snapshot().Where(s=>s.Action==WorldTimedAction.Movement).All(s=>s.Outcome==WorldActionOutcome.Uncertain),"sent old-scene commands stay uncertain");
        Check(trace.LatestConfirmed(WorldTimedAction.Attack,2)==0,"old scene feedback never marks a new frame");
        var queued=trace.Begin(WorldTimedAction.Attack,2,1300);trace.Cancel(queued);trace.Presented(queued,1301);Check(trace.Snapshot().Last().PresentedAt is null,"unsent canceled action has no displayed confirmation");
        for(var i=0;i<100;i++)trace.Begin(WorldTimedAction.Attack,2,1400+i);
        Check(trace.Snapshot().Count==32,"diagnostics stay bounded for indefinite sessions");
        trace.Presented(id,2000);Check(trace.Snapshot().All(s=>s.PresentedAt is null),"expired frame ID cannot overwrite a reused ring slot");
        return checks;
    }
}
