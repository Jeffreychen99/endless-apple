using Endless.Apple.Protocol;
using System.Threading.Channels;

internal static class AttackMovementTests
{
    public static async Task<int> RunAsync()
    {
        var checks=0;
        void Check(bool ok,string why){if(!ok)throw new Exception("Attack after movement: "+why);checks++;}
        foreach(var scenario in new[]{"tap","queued-behind-step","queue-pressure","queued-expired","repeated","cancel","expired","corrected","restriction","sitting","interaction","turn-attack","turn-release","turn-expired","turn-corrected","turn-cancel","echo"})
        {
            var expected=scenario is "tap" or "queued-behind-step" or "queue-pressure" or "repeated" or "turn-attack" or "turn-release" or "echo";
            var clock=new ManualTimeProvider();clock.AdvanceTo(1000);
            var state=new RechargedWorldState(42,timeProvider:clock){ActionLatency=new(),PredictLocalMovement=scenario.StartsWith("turn",StringComparison.Ordinal)};
            var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,RechargedWireVersion.Current0458);
            using var peer=new Peer();using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(5));
            var started=false;var requested=false;var finished=false;var attacks=0;var echoChecked=false;long pressed=0;
            var actor=Enumerable.Repeat((byte)1,52).ToArray();EoWire.Number(42,2).CopyTo(actor,0);EoWire.Number(100,3).CopyTo(actor,18);
            void Receive(byte[] body,int key)=>peer.Receive(EoWire.Frame(RechargedSession.Transform(body,key,true)));
            Receive([12,49,.."Fixture"u8.ToArray(),255,..actor,255],6);
            Receive([12,45,..EoWire.Number(7,2),..EoWire.Number(1,2),1,2,1,255],6);
            Receive([5,7,3,4,1,254,254,1,254,254,1,255],6);
            peer.Written=bytes=>
            {
                var body=RechargedSession.Transform(bytes.AsSpan(2),9,false);
                var walk=RechargedIdentifiers.Outgoing(21,206);var attack=RechargedIdentifiers.Outgoing(35,102);
                if((body[0],body[1])==(walk.Action,walk.Family))
                {
                    Check(state.MovePending && state.Player!.X==0,"step is sent, never predicted authoritative position");
                    requested=true;pressed=state.NowMilliseconds;
                    if(scenario is "turn-attack" or "turn-release" or "turn-expired" or "turn-corrected" or "turn-cancel")
                    {
                        Check(state.RequestManualFace(1) && state.InputFacing==1,"turn is retained during the in-flight step");
                        if(scenario=="turn-release")state.ReleaseManualMovement();
                    }
                    if(scenario!="queued-behind-step")Check(state.RequestAttack(interaction:scenario=="interaction")== (scenario!="interaction"),"accept one explicit tap during a pending step; automatic interaction stays rejected");
                    if(scenario=="repeated")for(var i=0;i<5;i++)Check(state.RequestAttack(),"repeat presses coalesce into one buffered intent");
                    Check(state.Player!.AttackStartedMilliseconds is null && state.Npcs.Single().Hits.Count==0,"no early swing or damage before movement confirmation");
                    if(scenario is "cancel" or "turn-cancel")state.CancelMovementIntent();
                    if(scenario=="restriction")state.AttackRestriction=_=>"Equip arrows to use this bow.";
                    clock.AdvanceTo(scenario is "expired" or "turn-expired"?1700:1100);
                    Receive([2,31,..EoWire.Number(scenario is "corrected" or "turn-corrected"?0:1,1),1,1],20);
                }
                var face=RechargedIdentifiers.Outgoing(21,204);
                if(scenario=="queued-expired" && (body[0],body[1])==(face.Action,face.Family))
                {Check(attacks==0,"expiry is rechecked after entering the command queue");finished=true;stop.Cancel();}
                if((body[0],body[1])==(attack.Action,attack.Family))
                {
                    attacks++;
                    if(scenario is "turn-attack" or "turn-release")Check(state.Player!.Direction==1,"turn dispatch precedes attack without walking back");
                    Check(expected && attacks==1 && !state.MovePending && state.Player!.X==1,"one attack only after matching authoritative arrival");
                    Check(state.NowMilliseconds-pressed==100,"dispatch immediately at 100ms acknowledgement without the 620ms hold retry");
                    Check(state.Npcs.Single().HealthPercent is null,"sent swing cannot invent damage");
                    Receive([39,45,..EoWire.Number(42,2),..EoWire.Number(7,2),..EoWire.Number(75,1),..EoWire.Number(25,4),1,1],20);
                }
            };
            try
            {
                await state.RunAsync(peer,session,new RechargedWelcome(1,21,0,0,164){SessionId=42},world=>
                {
                    if(world.Entered && !started){started=true;Check(world.RequestMove(3),"fixture starts one legal step");if(scenario=="queued-behind-step")Check(world.RequestAttack(),"tap queued immediately behind the unsent step");}
                    if(requested && !world.MovePending && scenario=="queue-pressure" && attacks==0)
                    {
                        Check(world.RequestPaperdoll(42) && world.RequestPaperdoll(42),"fixture fills the bounded command queue");
                        Check(!world.FlushBufferedAttack(),"full queue retains the buffered press for the next free slot");
                    }
                    if(requested && !world.MovePending && scenario=="queued-expired")
                    {
                        requested=false;Check(world.FlushBufferedAttack(),"fixture queues a confirmed buffered press");
                        clock.AdvanceTo(1700);Check(world.RequestFace(1),"sentinel follows expired queued attack");
                    }
                    if(requested && !world.MovePending && !expected)
                    {
                        if(scenario=="sitting")world.Apply([2,210,..EoWire.Number(42,2),2,1,1]);
                        Check(!world.FlushBufferedAttack() && attacks==0,$"{scenario}: stale, canceled, restricted or automated intent cannot attack (sitting={world.Player?.Sitting})");
                        finished=true;stop.Cancel();
                    }
                    if(scenario=="echo" && world.AttackPacketsSent==1 && !echoChecked)
                    {
                        echoChecked=true;var swing=world.Player!.AttackStartedMilliseconds;
                        clock.AdvanceTo(1150);
                        world.Apply([21,102,..EoWire.Number(42,2),..EoWire.Number(3,1),1]);
                        Check(world.Player!.AttackStartedMilliseconds==swing,"server echo cannot restart the already displayed local swing");
                    }
                    if(world.Npcs.FirstOrDefault()?.HealthPercent==75)
                    {
                        Check(world.Npcs.Single().Hits.Single().StartedMilliseconds==(world.Player!.AttackStartedMilliseconds+(scenario=="echo"?50:0)),$"{scenario}: damage at {world.Npcs.Single().Hits.Single().StartedMilliseconds}, swing at {world.Player!.AttackStartedMilliseconds}");
                        if(scenario is "tap" or "queued-behind-step")
                        {
                            var timing=state.ActionLatency.Snapshot().Last(s=>s.Action==WorldTimedAction.Attack);
                            Check(timing.SentAt-timing.InputAt==100 && timing.ConfirmedAt==timing.SentAt,$"{scenario}: latency follows buffered press through actual write and damage receipt: {timing}");
                        }
                        if(scenario=="echo")
                        {
                            world.Apply([21,204,..EoWire.Number(42,2),..EoWire.Number(1,1)]);
                            world.Apply([21,102,..EoWire.Number(42,2),..EoWire.Number(3,1),1]);
                            Check(world.Player is {Direction:1,AttackStartedMilliseconds:null},"late own swing echo cannot undo a manual turn or revive canceled animation");
                        }
                        finished=true;stop.Cancel();
                    }
                },stop.Token,(_,_)=>true);
            }
            catch(OperationCanceledException)when(finished){}
            catch(OperationCanceledException){throw new Exception($"{scenario}: started={started}, requested={requested}, attacks={attacks}, pending={state.MovePending}, x={state.Player?.X}, packets={string.Join(",",state.PacketCounts)}");}
            Check(finished && attacks==(expected?1:0),$"bounded {scenario} lifecycle");
        }
        return checks+await CombatBeforeRefresh()+await QueuedTurnLifecycle();
    }
    private static async Task<int> QueuedTurnLifecycle()
    {
        var checks=0;
        foreach(var scenario in new[]{"cancel","release","replace","expired","movement","cancel-attack"})
        {
            var clock=new ManualTimeProvider();clock.AdvanceTo(1000);
            var state=new RechargedWorldState(42,timeProvider:clock);
            var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,RechargedWireVersion.Current0458);
            using var peer=new Peer();using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(3));
            var started=false;var done=false;var directions=new List<int>();
            var actor=Enumerable.Repeat((byte)1,52).ToArray();EoWire.Number(42,2).CopyTo(actor,0);EoWire.Number(100,3).CopyTo(actor,18);
            void Receive(byte[] body)=>peer.Receive(EoWire.Frame(RechargedSession.Transform(body,6,true)));
            Receive([12,49,.."Fixture"u8.ToArray(),255,..actor,255]);
            Receive([5,7,3,4,1,254,254,1,254,254,1,255]);
            void Check(bool ok,string why){if(!ok)throw new Exception($"Queued turn {scenario}: {why}");checks++;}
            peer.Written=bytes=>
            {
                if(!started)return;
                var body=RechargedSession.Transform(bytes.AsSpan(2),9,false);
                var face=RechargedIdentifiers.Outgoing(21,204);
                if((body[0],body[1])==(face.Action,face.Family))
                {
                    var d=EoWire.Number(body.AsSpan(3,1));directions.Add(d);
                    if(d==3 || scenario=="replace"){done=true;stop.Cancel();}
                }
                var move=RechargedIdentifiers.Outgoing(21,206);var attack=RechargedIdentifiers.Outgoing(35,102);
                if(scenario=="movement" && (body[0],body[1])==(move.Action,move.Family)
                    || scenario=="cancel-attack" && (body[0],body[1])==(attack.Action,attack.Family))
                {Check(directions.Count==0,"superseded facing must not reach the wire");done=true;stop.Cancel();}
            };
            try
            {
                await state.RunAsync(peer,session,new RechargedWelcome(1,21,0,0,164){SessionId=42},world=>
                {
                    if(!world.Entered || started)return;started=true;
                    Check(world.RequestManualFace(1) && world.InputFacing==1,"queued turn is immediately the input-facing value");
                    if(scenario=="replace")Check(world.RequestManualFace(2) && world.InputFacing==2,"latest turn replaces queued facing");
                    else if(scenario=="movement")Check(world.RequestManualMove(3),"new movement admitted");
                    else if(scenario=="cancel-attack"){world.CancelMovementIntent();Check(world.RequestAttack(),"new attack admitted");}
                    else
                    {
                        if(scenario=="cancel")world.CancelMovementIntent();
                        if(scenario=="release")world.ReleaseManualMovement();
                        if(scenario=="expired")clock.AdvanceTo(1700);
                        Check(world.RequestFace(3),"sentinel admitted behind the manual turn");
                    }
                },stop.Token,(_,_)=>true);
            }
            catch(OperationCanceledException)when(done){}
            Check(done,"bounded queue lifecycle completed");
            Check(directions.SequenceEqual(scenario switch {"replace"=>new[]{2},"release"=>new[]{1,3},"movement" or "cancel-attack"=>Array.Empty<int>(),_=>new[]{3}}),"only current, unexpired manual facing was sent");
        }
        return checks;
    }
    private static async Task<int> CombatBeforeRefresh()
    {
        var state=new RechargedWorldState(42);
        var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,RechargedWireVersion.Current0458);
        using var peer=new Peer();using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var started=false;var published=false;var refreshed=false;
        var actor=Enumerable.Repeat((byte)1,52).ToArray();EoWire.Number(42,2).CopyTo(actor,0);EoWire.Number(100,3).CopyTo(actor,18);
        void Receive(byte[] body,int key)=>peer.Receive(EoWire.Frame(RechargedSession.Transform(body,key,true)));
        Receive([12,49,.."Fixture"u8.ToArray(),255,..actor,255],6);
        Receive([5,7,3,4,1,254,254,1,254,254,1,255],6);
        peer.Written=_=>
        {
            if(!started || state.Player?.Hp!=75)return;
            if(!published)throw new Exception("Combat feedback waited for an unrelated appearance write.");
            refreshed=true;stop.Cancel();
        };
        try
        {
            await state.RunAsync(peer,session,new RechargedWelcome(1,21,0,0,164){SessionId=42},world=>
            {
                if(world.Entered && !started)
                {
                    started=true;
                    // Pending visibility work is independent of the incoming hit.
                    world.Apply([2,206,1,1,3,255,..EoWire.Number(99,2),255]);
                    Receive([30,45,..EoWire.Number(7,2),1,2,..EoWire.Number(42,2),..EoWire.Number(75,1),2,..EoWire.Number(25,4),1],20);
                }
                if(world.Player?.Hp==75)published=true;
            },stop.Token,(_,_)=>true);
        }
        catch(OperationCanceledException)when(refreshed){}
        if(!published || !refreshed)throw new Exception("Combat publication fixture did not finish.");
        return 2;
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
