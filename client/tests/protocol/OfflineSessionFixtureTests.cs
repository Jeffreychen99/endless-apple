using Endless.Apple.Protocol;
using Endless.Apple.Testing;
using System.Collections.Concurrent;

internal static class OfflineSessionFixtureTests
{
    public static async Task<int> RunAsync()
    {
        var checks=0;
        void Check(bool ok,string why){if(!ok)throw new Exception("Offline session: "+why);checks++;}
        // Independent pre-extraction bytes protect the existing native fixtures.
        var legacy=Enumerable.Repeat((byte)1,52).ToArray();
        EoWire.Number(42,2).CopyTo(legacy,0);legacy[2]=legacy[3]=5;
        EoWire.Number(100,3).CopyTo(legacy,18);EoWire.Number(100,3).CopyTo(legacy,21);
        Check(OfflineSessionFixture.PlayerPacket(4,4).SequenceEqual((byte[])[13,224,.."Preview"u8.ToArray(),255,..legacy,255]),"legacy identity bytes are unchanged");
        foreach(var offset in new[]{2,3})EoWire.Number(38,1).CopyTo(legacy,offset);
        foreach(var offset in new[]{24,27})EoWire.Number(100,3).CopyTo(legacy,offset);
        Check(OfflineSessionFixture.PlayerPacket(38,38,tp:100,maxTp:100).SequenceEqual((byte[])[13,224,.."Preview"u8.ToArray(),255,..legacy,255]),"current identity bytes are unchanged");
        Check(OfflineSessionFixture.EntryPacket().SequenceEqual(new byte[]{5,30,3,4,1,254,254,1,254,254,1,255}),"entry bytes are unchanged");
        foreach(var replyMs in new[]{100,550})
        {
            var clock=new ManualTimeProvider();clock.AdvanceTo(1000);
            using var peer=new OfflineSessionPeer();using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(15));
            var world=new RechargedWorldState(42,timeProvider:clock){PredictLocalMovement=true,DashCanStep=(_,_,_,_)=>true,
                SkillUseDefinition=_=>new(WorldSkillUseMode.Dash,0){DashDistance=2,CooldownMilliseconds=2000,TpCost=5}};
            var session=OfflineSessionFixture.Session(RechargedWireVersion.Current0458);
            void Receive(byte[] body,int key)=>OfflineSessionFixture.SendCurrent(peer,body,key);
            Receive(OfflineSessionFixture.PlayerPacket(38,38,tp:100,maxTp:100),6);
            Receive(OfflineSessionFixture.EntryPacket(),6);Receive(OfflineSessionFixture.SkillsPacket(6),20);
            var replies=new ConcurrentQueue<(long Due,long Sent,int X,int Y)>();var sent=new ConcurrentQueue<long>();
            var ready=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);long lastDue=0;var firstWrite=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);var dashes=0;var peak=0;var maxReplyDelay=0L;var maxSteadyReplyDelay=0L;
            peer.PacketWritten=body=>
            {
                (int X,int Y)? position=null;
                if(body[0]==18 && body[1]==31){position=world.PendingMoveDestination;sent.Enqueue(clock.GetTimestamp());}
                if(body[0]==20 && body[1]==31 && world.PredictedDashPlayer is {} dashed){position=(dashed.X,dashed.Y);dashes++;}
                if(position is not {} target)return;
                var at=clock.GetTimestamp();
                // Independent measured service rate, not merely a fixed RTT.
                var due=Math.Max(at+replyMs,lastDue+360);lastDue=due;
                replies.Enqueue((due,at,target.X,target.Y));firstWrite.TrySetResult();
            };
            var run=world.RunAsync(peer,session,new RechargedWelcome(1,392,0,0,164){SessionId=42},w=>
            {if(w.Entered && w.Skills is not null)ready.TrySetResult();},stop.Token,(_,_)=>true,canPredictMovement:(_,_)=>true);
            try
            {
                await ready.Task.WaitAsync(stop.Token);Check(world.RequestMove(3),"first step accepted");
                // Start simulated service only after the queued initial write has completed.
                // Otherwise JIT/scheduling can advance the clock between reservation and transport.
                await firstWrite.Task.WaitAsync(stop.Token);
                for(var elapsed=0;elapsed<=14200;elapsed+=20)
                {
                    clock.AdvanceTo(1000+elapsed);
                    while(replies.TryPeek(out var reply) && reply.Due<=clock.GetTimestamp())
                    {
                        replies.TryDequeue(out _);maxReplyDelay=Math.Max(maxReplyDelay,clock.GetTimestamp()-reply.Sent);
                        if(reply.Sent<6000)maxSteadyReplyDelay=Math.Max(maxSteadyReplyDelay,clock.GetTimestamp()-reply.Sent);
                        Receive(OfflineSessionFixture.PositionPacket(reply.X,reply.Y),20);
                    }
                    if(elapsed==5000 || elapsed==9000)Check(world.RequestSkill(6),"Dash accepted during held walking");
                    if(elapsed<13000)world.MaintainHeldMovement(3);
                    else if(elapsed==13000)world.ReleaseManualMovement();
                    peak=Math.Max(peak,world.UnconfirmedMovementCount);
                    await Task.Delay(1,stop.Token);
                    if(run.IsCompleted)await run;
                }
                var dispatches=sent.ToArray();
                Check(dispatches.Length>=28,"sustained real-state held movement makes progress");
                Check(dispatches.Zip(dispatches.Skip(1),(a,b)=>b-a).All(gap=>gap>=360),$"dispatch never outruns measured walking service rate: {string.Join(",",dispatches.Zip(dispatches.Skip(1),(a,b)=>b-a))}");
                Check(maxSteadyReplyDelay<=replyMs+20,"ordinary walking latency does not accumulate before Dash");
                // Each200ms Dash can overlap the360ms synthetic service slot by160ms.
                // This peer shares one service queue for both packet types.
                Check(maxReplyDelay<=replyMs+dashes*160+20,$"reply delay stays bounded across Dash handoffs ({maxReplyDelay}ms)");
                Check(peak<=2 && !world.MovePending,"prediction stays bounded and settles after release");
                Check(dashes==2,"both real-state Dash requests complete");
                var released=sent.Count;clock.AdvanceTo(16000);await Task.Delay(10,stop.Token);
                Check(sent.Count==released,"release never creates an autonomous repeat");
            }
            finally{stop.Cancel();try{await run;}catch(OperationCanceledException)when(stop.IsCancellationRequested){}}
        }
        return checks;
    }
}
