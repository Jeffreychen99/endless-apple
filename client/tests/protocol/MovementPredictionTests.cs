using Endless.Apple.Protocol;
using Endless.Apple.World;
using System.Threading.Channels;

internal static class MovementPredictionTests
{
    public static async Task<int> RunAsync()
    {
        var checks=await ConfirmedMovementCadenceAsync()+await ConfirmedMovementDeadlineAsync();
        void Check(bool ok,string why){if(!ok)throw new Exception("Movement prediction: "+why);checks++;}
        foreach(var scenario in new[]{"straight","portal-entry","corner","correction","cumulative","wall","occupied","boundary","reverse","cancel","transition","posture","death","broadcast"})
        {
            var clock=new ManualTimeProvider();clock.AdvanceTo(1000);
            var state=new RechargedWorldState(42,timeProvider:clock){PredictLocalMovement=true};
            var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,RechargedWireVersion.Current0458);
            using var peer=new Peer();using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(5));
            var started=false;var finished=false;var walks=0;var acknowledged=false;
            var pipelines=scenario is "straight" or "portal-entry" or "corner" or "correction" or "cumulative" or "transition" or "posture" or "death" or "broadcast";
            void Receive(byte[] body,int key)=>peer.Receive(EoWire.Frame(RechargedSession.Transform(body,key,true)));
            void Ack(int x,int y)=>Receive([2,31,..EoWire.Number(x,1),..EoWire.Number(y,1),1],20);
            var actor=Enumerable.Repeat((byte)1,52).ToArray();EoWire.Number(42,2).CopyTo(actor,0);EoWire.Number(100,3).CopyTo(actor,18);
            Receive([12,49,.."Fixture"u8.ToArray(),255,..actor,255],6);
            if(scenario=="occupied")Receive([12,45,..EoWire.Number(7,2),..EoWire.Number(1,2),3,1,1,255],6);
            Receive([5,7,3,4,1,254,254,1,254,254,1,255],6);
            peer.Written=bytes=>
            {
                var body=RechargedSession.Transform(bytes.AsSpan(2),9,false);
                var walk=RechargedIdentifiers.Outgoing(21,206);var inspect=RechargedIdentifiers.Outgoing(1,227);
                if((body[0],body[1])==(walk.Action,walk.Family))
                {
                    walks++;
                    Check(state.Player is {X:0,Y:0} && state.MovePending,"wire send leaves authoritative coordinates untouched");
                    Check(state.DisplayPlayer!.X==walks && state.UnconfirmedMovementCount==walks || scenario=="corner" && walks==2 && state.DisplayPlayer is {X:1,Y:1},"display follows sent legal destinations");
                    if(walks==1)
                    {
                        Check(!state.CanRequestMovement && !state.RequestMove(3),"local cadence rejects an immediate extra step");
                        clock.AdvanceTo(1360);
                        var accepted=state.RequestMove(scenario=="corner"?0:scenario=="reverse"?1:3);
                        Check(accepted==(scenario!="boundary"),"special-tile fence prevents further prediction");
                        if(scenario=="cancel")state.CancelMovementIntent();
                        Check(state.RequestPaperdoll(42),"ordered sentinel queues behind movement");
                    }
                    else
                    {
                        Check(pipelines && walks==2,"only legal bounded second step is sent before a reply");
                        clock.AdvanceTo(1720);Check(!state.RequestMove(3),"unconfirmed window caps at two steps");
                    }
                }
                if((body[0],body[1])==(inspect.Action,inspect.Family))
                {
                    Check(walks==(pipelines?2:1),"blocked, occupied, reversed and released input never sends an extra step");
                    if(scenario=="transition")
                    {state.Apply([3,216,1]);Check(state.UnconfirmedMovementCount==0 && state.PendingMoveDestination is null,"map transition clears prediction");finished=true;stop.Cancel();}
                    else if(scenario=="posture")
                    {Receive([2,32,..EoWire.Number(42,2),2,1,1],20);}
                    else if(scenario=="death")
                    {var ids=RechargedIdentifiers.Outgoing(21,232);Receive([ids.Action,ids.Family,..EoWire.Number(0,3),..EoWire.Number(0,3),..EoWire.Number(0,2)],20);}
                    else if(scenario=="broadcast")
                    {var ids=RechargedIdentifiers.Outgoing(21,206);Receive([ids.Action,ids.Family,..EoWire.Number(42,2),4,3,1],20);}
                    else if(scenario=="cumulative")Ack(2,0);
                    else Ack(scenario=="correction"?0:1,0);
                }
            };
            try
            {
                await state.RunAsync(peer,session,new RechargedWelcome(1,21,0,0,164){SessionId=42},world=>
                {
                    if(world.Entered && !started){started=true;Check(world.RequestMove(3),"initial step queues");}
                    if(walks==0)return;
                    if(scenario=="posture" && world.Player!.Sitting || scenario=="death" && world.Player!.Hp==0)
                    {Check(world.UnconfirmedMovementCount==0 && !world.CanRequestMovement,"posture clears prediction before publication");finished=true;stop.Cancel();return;}
                    if(world.Player!.X==1 && pipelines && !acknowledged && scenario!="correction")
                    {
                        acknowledged=true;Check(world.MovePending && world.UnconfirmedMovementCount==1,"first reply preserves later sent step");
                        Check(world.DisplayPlayer!.X==(scenario=="corner"?1:2),"matching reply never rewinds display");
                        Ack(scenario=="corner"?1:2,scenario=="corner"?1:0);
                    }
                    if(scenario=="correction" && world.MovementCorrectionRevision>0)
                    {Check(world.UnconfirmedMovementCount==0 && world.DisplayPlayer!.X==0 && !world.MovePending,"unexpected authoritative coordinate cancels prediction");finished=true;stop.Cancel();}
                    else if(walks>0 && !world.MovePending && scenario is not ("transition" or "posture" or "death"))
                    {Check(world.UnconfirmedMovementCount==0 && world.DisplayPlayer==world.Player,"settled display is authoritative");finished=true;stop.Cancel();}
                },stop.Token,(x,y)=>x>=0 && y>=0 && (scenario!="wall" || x!=2),canPredictMovement:(x,y)=>scenario!="boundary" && (scenario!="portal-entry" || x<2),canPredictEntry:(x,y)=>scenario=="portal-entry" && x==2);
            }
            catch(OperationCanceledException)when(finished){}
            catch(OperationCanceledException){throw new Exception($"Prediction {scenario} stalled: walks={walks}, x={state.Player?.X}, packets={string.Join(',',state.PacketCounts)}");}
            Check(finished,$"{scenario} completes");
        }
        // A missing reply bounds the oldest sent step, not the most recent one.
        // Recovery asks for position once and never blindly resends either step.
        foreach(var recover in new[]{false,true})
        {
            var clock=new ManualTimeProvider();clock.AdvanceTo(1000);
            var state=new RechargedWorldState(42,timeProvider:clock){PredictLocalMovement=true};
            var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,RechargedWireVersion.Current0458);
            using var peer=new Peer();using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(5));
            var recovered=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);var sawRecovery=false;
            var twoSent=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);var walks=0;var started=false;
            var actor=Enumerable.Repeat((byte)1,52).ToArray();EoWire.Number(42,2).CopyTo(actor,0);EoWire.Number(100,3).CopyTo(actor,18);
            void Receive(byte[] body,int key=6)=>peer.Receive(EoWire.Frame(RechargedSession.Transform(body,key,true)));
            Receive([12,49,.."Fixture"u8.ToArray(),255,..actor,255]);Receive([5,7,3,4,1,254,254,1,254,254,1,255]);
            peer.Written=bytes=>
            {
                var body=RechargedSession.Transform(bytes.AsSpan(2),9,false);var walk=RechargedIdentifiers.Outgoing(21,206);
                if((body[0],body[1])!=(walk.Action,walk.Family))return;
                walks++;if(walks==1){clock.AdvanceTo(1360);Check(state.RequestMove(3),"timeout fixture queues second step");}
                else twoSent.TrySetResult();
            };
            var running=state.RunAsync(peer,session,new RechargedWelcome(1,21,0,0,164){SessionId=42},world=>
            {
                if(world.Entered && !started){started=true;Check(world.RequestMove(3),"timeout fixture starts");}
                if(world.MovementRecoveryPending && !sawRecovery)
                {sawRecovery=true;if(recover)Receive([2,31,..EoWire.Number(2,1),..EoWire.Number(0,1),1],20);}
                if(sawRecovery && !world.MovePending && !world.MovementRecoveryPending)recovered.TrySetResult();
            },stop.Token,(_,_)=>true,canPredictMovement:(_,_)=>true);
            await twoSent.Task.WaitAsync(stop.Token);
            // The initial write callback advanced time before its deadline was
            // armed; first-packet deadline reservation must still use send time.
            await clock.WaitForTimerDueAsync(3000,stop.Token);clock.AdvanceTo(3000);
            if(recover)
            {
                await recovered.Task.WaitAsync(stop.Token);Check(sawRecovery && !state.MovementRecoveryPending,"position recovery notice clears on an authoritative cumulative acknowledgement");
                stop.Cancel();try{await running;}catch(OperationCanceledException){}
                Check(walks==2,"presentation recovery never adds a movement request");continue;
            }
            await clock.WaitForTimerDueAsync(5000,stop.Token);clock.AdvanceTo(5000);
            try{await running;throw new Exception("Prediction timeout did not end the session.");}
            catch(IOException error){Check(error.Message.Contains("did not confirm movement"),"missing confirmation ends with a bounded recovery error");}
            Check(sawRecovery && !state.MovementRecoveryPending && walks==2 && state.UnconfirmedMovementCount==0 && !state.Entered,"timeout never replays movement and clears predicted state");
        }
        // A delayed rendered frame may see both destinations at once. Traverse
        // the retained corner instead of snapping or cutting diagonally across it.
        var motion=new WorldMotion();motion.SetLocalIntent(42,true,0);
        motion.Update([(false,42,0,0)],0);
        motion.Update([(false,42,1,1)],.25,null,(1,0),true);
        var halfway=motion.Position(false,42,.61);
        Check(halfway is {X:1,Y:0},"dropped-frame prediction preserves the cardinal corner");
        Check(motion.Position(false,42,.97) is {X:1,Y:1},"two-step prediction reaches destination without replay");
        var skipped=new WorldMotion();skipped.SetLocalIntent(42,true,0);skipped.Update([(false,42,0,0)],0);
        skipped.Update([(false,42,1,0)],.1,null,null,true);
        skipped.Update([(false,42,2,1)],.2,null,(1,1),true);
        for(var t=.2;t<.85;t+=.01)
        {
            var p=skipped.Position(false,42,t);
            Check(p.Y==0 && p.X<=1 || p.X==1 || p.Y==1 && p.X>=1,"skipped frames preserve both corners of an unfinished path");
        }
        return checks;
    }
    // A fast acknowledgement is position evidence, not permission to walk faster.
    // Exercise both the phone prediction mode and the headless farmer mode.
    private static async Task<int> ConfirmedMovementCadenceAsync()
    {
        var checks=0;
        void Check(bool ok,string why){if(!ok)throw new Exception("Confirmed movement cadence: "+why);checks++;}
        foreach(var predict in new[]{false,true})
        {
            var clock=new ManualTimeProvider();clock.AdvanceTo(1000);
            var state=new RechargedWorldState(42,timeProvider:clock){PredictLocalMovement=predict};
            var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,RechargedWireVersion.Current0458);
            using var peer=new Peer();using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(5));
            var started=false;var second=false;var finished=false;var walks=0;
            void Receive(byte[] body,int key=6)=>peer.Receive(EoWire.Frame(RechargedSession.Transform(body,key,true)));
            var actor=Enumerable.Repeat((byte)1,52).ToArray();EoWire.Number(42,2).CopyTo(actor,0);EoWire.Number(100,3).CopyTo(actor,18);
            Receive([12,49,.."Fixture"u8.ToArray(),255,..actor,255]);
            Receive([5,7,3,4,1,254,254,1,254,254,1,255]);
            peer.Written=bytes=>
            {
                var body=RechargedSession.Transform(bytes.AsSpan(2),9,false);var walk=RechargedIdentifiers.Outgoing(21,206);
                if((body[0],body[1])!=(walk.Action,walk.Family))return;
                walks++;
                Check(state.PendingMoveAgeMilliseconds==0,"pending clock starts at dispatch");
                Check(walks==1 || clock.GetTimestamp()==1360,"second write waits for the full cadence");
                Receive([2,31,..EoWire.Number(walks,1),1,1],20);
            };
            try
            {
                await state.RunAsync(peer,session,new RechargedWelcome(1,21,0,0,164){SessionId=42},world=>
                {
                    if(world.Entered && !started){started=true;Check(world.RequestMove(3),"first step queues");return;}
                    if(world.MovePending || walks==0)return;
                    if(!second)
                    {
                        second=true;Check(world.Player?.X==1 && world.PendingMoveAgeMilliseconds is null,"fast reply settles position and pending age");
                        Check(!world.RequestMove(3),"immediate repeat is rejected even after acknowledgement");
                        clock.AdvanceTo(1359);Check(!world.RequestMove(3),"cadence holds until the final millisecond");
                        clock.AdvanceTo(1360);Check(world.RequestMove(3),"next step is admitted at 360 milliseconds");
                    }
                    else if(world.Player?.X==2){finished=true;stop.Cancel();}
                },stop.Token,(_,_)=>true,canPredictMovement:(_,_)=>true);
            }
            catch(OperationCanceledException)when(finished){}
            Check(finished && walks==2,"both modes complete two acknowledged steps without a timeout");
        }
        return checks;
    }
    private static async Task<int> ConfirmedMovementDeadlineAsync()
    {
        var checks=0;
        void Check(bool ok,string why){if(!ok)throw new Exception("Confirmed movement deadline: "+why);checks++;}
        var clock=new ManualTimeProvider();clock.AdvanceTo(1000);
        var state=new RechargedWorldState(42,timeProvider:clock);
        var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,RechargedWireVersion.Current0458);
        using var peer=new Peer();using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var started=false;var finished=false;var walks=0;var snapshots=0;
        void Receive(byte[] body,int key=6)=>peer.Receive(EoWire.Frame(RechargedSession.Transform(body,key,true)));
        var actor=Enumerable.Repeat((byte)1,52).ToArray();EoWire.Number(42,2).CopyTo(actor,0);EoWire.Number(100,3).CopyTo(actor,18);
        Receive([12,49,.."Fixture"u8.ToArray(),255,..actor,255]);
        Receive([5,7,3,4,1,254,254,1,254,254,1,255]);
        peer.Written=bytes=>
        {
            var body=RechargedSession.Transform(bytes.AsSpan(2),9,false);
            var walk=RechargedIdentifiers.Outgoing(21,206);var appearance=RechargedIdentifiers.Outgoing(1,218);
            if((body[0],body[1])==(walk.Action,walk.Family)){walks++;clock.AdvanceTo(1900);}
            if((body[0],body[1])!=(appearance.Action,appearance.Family))return;
            snapshots++;
            Check(clock.GetTimestamp()==3000 && state.PendingMoveAgeMilliseconds==2000,"write time is included in the two-second confirmation budget");
            Check(state.MovePending && state.MovementRecoveryPending,"requesting position does not prematurely unlock movement");
            Receive([2,31,2,1,1],20);
        };
        var running=state.RunAsync(peer,session,new RechargedWelcome(1,21,0,0,164){SessionId=42},world=>
        {
            if(world.Entered && !started){started=true;Check(world.RequestMove(3),"fixture starts");}
            if(snapshots>0 && !world.MovePending){finished=true;stop.Cancel();}
        },stop.Token,(_,_)=>true);
        await clock.WaitForTimerDueAsync(3000,stop.Token);clock.AdvanceTo(3000);
        try{await running;}catch(OperationCanceledException)when(finished){}
        Check(finished && walks==1 && snapshots==1,"authoritative recovery completes without replay");
        return checks;
    }
    private sealed class Peer:Stream
    {
        private readonly Channel<byte> incoming=Channel.CreateUnbounded<byte>();public Action<byte[]>? Written;
        public void Receive(byte[] bytes){foreach(var b in bytes)incoming.Writer.TryWrite(b);}
        public override async ValueTask<int> ReadAsync(Memory<byte> b,CancellationToken token=default){var value=await incoming.Reader.ReadAsync(token);b.Span[0]=value;return 1;}
        public override ValueTask WriteAsync(ReadOnlyMemory<byte> b,CancellationToken token=default){token.ThrowIfCancellationRequested();Written?.Invoke(b.ToArray());return ValueTask.CompletedTask;}
        public override bool CanRead=>true;public override bool CanWrite=>true;public override bool CanSeek=>false;public override long Length=>throw new NotSupportedException();public override long Position{get=>throw new NotSupportedException();set=>throw new NotSupportedException();}
        public override void Flush(){}public override int Read(byte[] b,int o,int c)=>throw new NotSupportedException();public override void Write(byte[] b,int o,int c)=>throw new NotSupportedException();public override long Seek(long o,SeekOrigin s)=>throw new NotSupportedException();public override void SetLength(long value)=>throw new NotSupportedException();
    }
}
