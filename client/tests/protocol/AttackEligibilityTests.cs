using Endless.Apple.Protocol;
using Endless.Apple.World;
using System.Threading.Channels;

internal static class AttackEligibilityTests
{
    public static async Task<int> RunAsync(string? root)
    {
        var checks=0;void Check(bool ok,string why){if(!ok)throw new Exception("Attack eligibility: "+why);checks++;}
        if(root is not null)
        {
            var items=ItemCatalog.Load(root);
            var bow=Enumerable.Range(1,items.Count).First(id=>items.Find(id) is {Type:10,Subtype:1});
            var arrows=Enumerable.Range(1,items.Count).First(id=>items.Find(id) is {Type:11,Subtype:5});
            var gun=Enumerable.Range(1,items.Count).First(id=>items.Find(id) is {Type:10,Subtype:2});
            WorldActor Actor(int weapon,int shield)=>new(42,"Fixture",0,0,0,0,0,1,0,100,100,[0,0,0,weapon,shield]);
            Check(WorldAttackRules.Restriction(Actor(bow,0),items)=="Equip arrows to use this bow.","original bow requires equipped arrows");
            Check(WorldAttackRules.Restriction(Actor(bow,arrows),items) is null,"original arrows satisfy the bow prerequisite");
            Check(WorldAttackRules.Restriction(Actor(bow,bow),items) is not null,"another known offhand subtype cannot substitute for arrows");
            Check(WorldAttackRules.Restriction(Actor(gun,0),items) is null,"guns do not inherit the bow prerequisite");
            Check(WorldAttackRules.Restriction(Actor(0,0),items) is null,"unarmed combat remains available");
        }
        foreach(var scenario in new[]{"allowed","blocked","changed-after-queue","immediate-outcome"})
        {
            var blocked=scenario=="blocked";var requested=false;var done=false;var writes=0;
            var clock=new ManualTimeProvider();clock.AdvanceTo(1000);
            var state=new RechargedWorldState(42,timeProvider:clock){AttackRestriction=_=>blocked?"Equip arrows to use this bow.":null};
            var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,RechargedWireVersion.Current0458);
            using var peer=new Peer();using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(3));
            var actor=Enumerable.Repeat((byte)1,52).ToArray();EoWire.Number(42,2).CopyTo(actor,0);EoWire.Number(100,3).CopyTo(actor,18);
            var incoming=6;
            void Receive(byte[] body)=>peer.Receive(EoWire.Frame(RechargedSession.Transform(body,incoming,true)));
            Receive([12,49,.."Fixture"u8.ToArray(),255,..actor,255]);
            if(scenario=="immediate-outcome")Receive([12,45,..EoWire.Number(7,2),..EoWire.Number(1,2),1,2,1,255]);
            Receive([5,7,3,4,1,254,254,1,254,254,1,255]);
            incoming+=2+3+9%13; // Entry completion advances the peer encoder too.
            peer.Written=bytes=>
            {
                var body=RechargedSession.Transform(bytes.AsSpan(2),9,false);var ids=RechargedIdentifiers.Outgoing(35,102);
                if(body[0]!=ids.Action || body[1]!=ids.Family)return;
                Check(!state.CanRepeatAttack,"readiness is reserved before an asynchronous attack write can yield");
                writes++;Check(body.Length==4 && EoWire.Number(body.AsSpan(3,1))==0,"one ordinary direction-only attack, no predicted target/range/damage");
                Check(state.Player!.Hp==100 && state.Inventory is null,"attempted attack predicts no health or item change");
                if(scenario=="immediate-outcome")
                {
                    Check(state.Npcs.Single().HealthPercent is null && state.Npcs.Single().Hits.Count==0,"swing must not predict enemy damage");
                    // Reply immediately, without advancing the virtual clock or finishing
                    // either swing phase. Health and feedback must publish on receipt.
                    Receive([39,45,..EoWire.Number(42,2),..EoWire.Number(7,2),..EoWire.Number(75,1),..EoWire.Number(25,4),1,1]);
                }
                else {done=true;stop.Cancel();}
            };
            try
            {
                await state.RunAsync(peer,session,new RechargedWelcome(1,21,0,0,164){SessionId=42},world=>
                {
                    if(scenario=="immediate-outcome" && world.Npcs.FirstOrDefault()?.HealthPercent==75)
                    {
                        Check(world.Player!.AttackStartedMilliseconds is {} swing && world.Npcs.Single().Hits.Single().StartedMilliseconds==swing,"confirmed hit publishes during the first swing frame without an extra timer");
                        Check(world.Npcs.Single().Hits.Single().Damage==25,"server-confirmed damage is retained exactly");
                        clock.AdvanceTo(1499);Check(!world.CanRepeatAttack,"held input stays blocked one millisecond before the verified 500ms cadence");
                        clock.AdvanceTo(1500);Check(world.CanRepeatAttack,"a held attack becomes ready at 500ms without a second UI timer");
                        done=true;stop.Cancel();return;
                    }
                    if(world.Entered && !requested)
                    {
                        requested=true;Check(world.CanRepeatAttack==!blocked,"only eligible idle input is ready");
                        Check(world.RequestAttack()==!blocked,"equipment prerequisite gates explicit requests");
                        Check(!world.CanRepeatAttack,"queued or restricted attacks cannot flood the writer on subsequent display samples");
                        if(blocked){Check(world.AttackStatus is not null && writes==0,"missing arrows has feedback without a request");done=true;stop.Cancel();}
                        if(scenario=="changed-after-queue")blocked=true;
                    }
                    else if(scenario=="changed-after-queue" && world.AttackStatus is not null)
                    {Check(writes==0 && world.Player!.AttackStartedMilliseconds is null,"dispatch rechecks equipment without sending or animating a stale attack");done=true;stop.Cancel();}
                },stop.Token);
            }
            catch(OperationCanceledException)when(done){}
            catch(OperationCanceledException){throw new Exception($"Fixture {scenario}: writes={writes}, NPCs={string.Join(",",state.Npcs.Select(n=>$"{n.Id}:{n.HealthPercent}:{n.Hits.Count}"))}, issue={state.NpcCombatIssue}, packets={string.Join(",",state.PacketCounts)}");}
            Check(done && writes==(scenario is "allowed" or "immediate-outcome"?1:0),"bounded single attack lifecycle");
        }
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
