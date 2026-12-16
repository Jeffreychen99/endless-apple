using Endless.Apple.Protocol;
using System.Threading.Channels;
internal static class PartyControlTests
{
    private static byte[] N(int v,int w)=>EoWire.Number(v,w);
    private static byte[] Member(int key,int id,string name)=>[..N(key,2),..N(id,2),1,1,1,1,1,1,1,..System.Text.Encoding.ASCII.GetBytes(name)];
    private static byte[] Group()=>[16,225,..Member(0,42,"Preview"),255,..Member(2,43,"Partyfriend"),255];
    public static async Task<int> RunAsync()
    {
        var checks=0;foreach(var mode in new[]{"invite","join","leave","leave-removal","leave-sent-transition","refused","malformed","stale-choice","stale-member","stale-name","queued-transition","sent-transition","failed-write","timeout-leave","timeout-request"})checks+=await Run(mode);
        foreach(var mode in new[]{"confirmed","zero-key","not-leader","stale-review","lost-leader","queued-transition","sent-transition","refused","malformed","failed-write","timeout"})checks+=await Remove(mode);
        return checks;
    }
    private static async Task<int> Remove(string mode)
    {
        using var scenario=ScenarioTiming.Measure("PartyControlTests/remove-"+mode,mode=="timeout"?"virtual":"real");
        var checks=0;void Check(bool ok,string why){if(!ok)throw new Exception($"Party removal {mode}: {why}");checks++;}
        var clock=mode=="timeout"?new ManualTimeProvider():null;var world=new RechargedWorldState(42,timeProvider:clock);
        var ownKey=mode=="zero-key"?5:0;var targetKey=mode=="zero-key"?0:2;
        byte[] Roster(bool ownLeader=true)
        {
            var own=Member(ownKey,42,"Preview");var other=Member(targetKey,43,"Partyfriend");
            own[4]=N(ownLeader?3:2,1)[0];other[4]=N(ownLeader?2:3,1)[0];
            return [16,225,..own,255,..other,255];
        }
        var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,RechargedWireVersion.Current0458);
        using var peer=new Peer();using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(8));
        var dispatched=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        void Send(byte[] packet){var ids=RechargedIdentifiers.Outgoing(packet[0],packet[1]);packet[0]=ids.Action;packet[1]=ids.Family;peer.Receive(EoWire.Frame(RechargedSession.Transform(packet,world.Entered?20:6,true)));}
        var actor=Enumerable.Repeat((byte)1,52).ToArray();N(42,2).CopyTo(actor,0);N(100,3).CopyTo(actor,18);N(100,3).CopyTo(actor,21);
        Send([13,224,.."Preview"u8.ToArray(),255,..actor,255]);Send([241,226,..N(20,2),..N(70,2)]);Send([5,30,3,4,1,254,254,1,254,254,1,255]);
        var started=false;var done=false;var writes=0;
        peer.Written=bytes=>
        {
            var body=RechargedSession.Transform(bytes.AsSpan(2),9,false);if(body[0]!=24 || body[1]!=50)return;
            writes++;Check(body.AsSpan(3).SequenceEqual(N(targetKey,2)),"wire request uses opaque roster key, including zero, rather than player ID");
            Check(world.Party!.Members.Count==2 && world.PartyControlPending && !world.CanSendPartyChat,"sent request retains roster and pauses party sends");dispatched.TrySetResult();
            if(mode=="failed-write")throw new IOException("Synthetic interrupted removal");
            if(mode=="timeout")return;
            if(mode=="sent-transition")Send([3,216,1]);
            if(mode=="refused")Send([2,225,2]);
            else if(mode=="malformed")Send([2,225,255]);
            else Send([27,225,1,..N(targetKey,2),1]);
        };
        void Finish()
        {
            if(!started || done || world.PartyControlPending)return;
            var unsent=mode is "not-leader" or "stale-review" or "lost-leader" or "queued-transition";
            Check(writes==(unsent?0:1),"stale actions never dispatch and sent actions never replay");
            if(mode is "malformed" or "timeout")
            {
                Check(world.PartyControlUnconfirmed && world.Party!.Members.Count==2 && !world.CanSendPartyChat && !world.InventoryUnsupported,"uncertain removal preserves roster and isolates the party lock from inventory");
                world.Apply(Roster());Check(!world.PartyControlUnconfirmed,"fresh roster reconciles uncertainty");
            }
            else if(unsent || mode=="refused")Check(world.Party!.Members.Count==2 && !world.PartyControlUnconfirmed,"rejected or cancelled removal retains both identities");
            else Check(world.Party!.Members.Single().PlayerId==42 && world.PartyControlStatus=="Party member removed.","matching authoritative removal settles operation");
            done=true;stop.Cancel();
        }
        try
        {
            var running=world.RunAsync(peer,session,new RechargedWelcome(1,21,0,0,164){SessionId=42},w=>
            {
                if(!w.Entered || done)return;
                if(!started)
                {
                    started=true;w.Apply(Roster(mode!="not-leader"));var group=w.Party!;var member=group.Members.Single(m=>m.PlayerId==43);
                    Check(!w.CanRemovePartyMember(group,group.Members.Single(m=>m.PlayerId==42)),"self-removal uses separate leave action");
                    if(mode=="not-leader"){Check(!w.RequestRemovePartyMember(group,member),"nonleader cannot remove another member");Finish();return;}
                    if(mode=="stale-review"){w.Apply(Roster());Check(!w.RequestRemovePartyMember(group,member),"replaced roster invalidates reviewed removal");Finish();return;}
                    Check(w.RequestRemovePartyMember(group,member) && !w.RequestRemovePartyMember(group,member),"leader queues explicit removal only once");
                    if(mode=="lost-leader")
                    {
                        w.Apply([180,225,..N(targetKey,2)]);
                        Check(w.Party!.Members.Count==2 && w.Party.Members.Single(m=>m.Key==targetKey).IsLeader,"leader handoff never deletes a member");
                    }
                    if(mode=="queued-transition")w.Apply([3,216,1]);
                }
                Finish();
            },stop.Token,tick:_=>Finish());
            if(clock is not null){await dispatched.Task.WaitAsync(stop.Token);clock.AdvanceTo(9900);await clock.WaitForTimerDueAsync(10000,stop.Token);clock.AdvanceTo(9999);Check(world.PartyControlPending,"unconfirmed removal retains full deadline");clock.AdvanceTo(10000);}
            await running;
        }
        catch(OperationCanceledException)when(done){}
        catch(IOException)when(mode=="failed-write"){Check(writes==1 && world.PartyControlUnconfirmed && world.Party is null,"failed write is unconfirmed and never replayed");done=true;}
        Check(done,"bounded synthetic removal scenario finished");return checks;
    }
    private static async Task<int> Run(string mode)
    {
        using var scenario=ScenarioTiming.Measure("PartyControlTests/"+mode,(mode.StartsWith("timeout-"))?"virtual":"real");
        var checks=0;void Check(bool ok,string why){if(!ok)throw new Exception($"Party control {mode}: {why}");checks++;}
        var clock=mode.StartsWith("timeout-")?new ManualTimeProvider():null;
        var world=new RechargedWorldState(42,timeProvider:clock);var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,RechargedWireVersion.Current0458);
        using var peer=new Peer();using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(35));
        void Send(byte[] packet){var ids=RechargedIdentifiers.Outgoing(packet[0],packet[1]);packet[0]=ids.Action;packet[1]=ids.Family;peer.Receive(EoWire.Frame(RechargedSession.Transform(packet,world.Entered?20:6,true)));}
        byte[] Appearance(int id,string name){var a=Enumerable.Repeat((byte)1,52).ToArray();N(id,2).CopyTo(a,0);N(100,3).CopyTo(a,18);N(100,3).CopyTo(a,21);return [13,224,..System.Text.Encoding.ASCII.GetBytes(name),255,..a,255];}
        Send(Appearance(42,"Preview"));Send(Appearance(43,"Partyfriend"));Send([241,226,..N(20,2),..N(70,2)]);Send([5,30,3,4,1,254,254,1,254,254,1,255]);
        var leave=mode.Contains("leave");var stage=0;var writes=0;var done=false;var dispatched=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        peer.Written=bytes=>
        {
            var body=RechargedSession.Transform(bytes.AsSpan(2),9,false);if(body[1]!=50 || body[0]!=(leave?7:1))return;
            writes++;dispatched.TrySetResult();byte[] expected=leave?N(1,1):[..N(mode=="join"?0:1,1),..N(43,2)];Check(body.AsSpan(3).SequenceEqual(expected),"verified current control payload");
            Check(world.PartyControlPending && (leave?world.Party!.Members.Count==2:world.Party is null),"no optimistic membership");
            if(mode=="failed-write")throw new IOException("Synthetic interrupted write");
            if(mode.StartsWith("timeout-"))return;
            if(mode is "sent-transition" or "leave-sent-transition")Send([3,216,..N(0,1)]);
            if(mode=="refused"){Send([2,225,..N(1,1),.."Partyfriend"u8.ToArray()]);return;}
            if(mode=="malformed"){Send([2,225,255]);return;}
            if(leave)Send(mode=="leave-removal"?[27,225,1,..N(0,2),1]:[37,225]);else Send(Group());
        };
        void Finish()
        {
            if(done || stage!=1 || world.PartyControlPending)return;
            var stale=mode.StartsWith("stale-") || mode=="queued-transition";
            Check(writes==(stale?0:1),"no duplicate or stale dispatch");
            if(mode is "malformed" or "timeout-leave")
            {Check(world.PartyControlUnconfirmed && !world.InventoryUnsupported && !world.CanSendPartyChat,"uncertain membership action isolated from bag");world.Apply(Group());Check(!world.PartyControlUnconfirmed,"full roster reconciles uncertainty");}
            else if(stale || mode is "refused" or "timeout-request")Check(!world.PartyControlUnconfirmed && (mode=="stale-member" || world.Party is null),"unsent/refused/expired request changes no membership");
            else Check(!world.PartyControlUnconfirmed && (leave?world.Party!.Members.Count==0 && world.PartyControlStatus=="Left party.":world.Party!.Members.Count==2 && world.PartyControlStatus==(mode=="join"?"Joined party.":"Player joined your party.")),"authoritative membership completes operation");
            done=true;stop.Cancel();
        }
        try
        {
            var running=world.RunAsync(peer,session,new RechargedWelcome(1,21,0,0,164){SessionId=42},w=>
            {
                if(!w.Entered || done)return;
                if(stage==0)
                {
                    stage=1;Check(!w.RequestParty(1,42) && !w.RequestParty(2,43) && !w.RequestParty(1,99),"self, invalid mode and absent target rejected");
                    if(leave){w.Apply(Group());Check(!w.CanRequestParty(0,43),"cannot join from existing party");Check(w.RequestLeaveParty(w.Party!),"explicit leave queued");Check(!w.RequestLeaveParty(w.Party!) && !w.CanSendPartyChat,"leave cannot double dispatch and blocks group sends");return;}
                    var choice=w.ChoosePartyRequest(mode=="join"?0:1,43)!;
                    if(mode=="stale-choice"){w.Apply(Appearance(43,"Changed"));Check(!w.RequestParty(choice),"reviewed name cannot target recycled identity");Finish();return;}
                    Check(w.RequestParty(choice),"explicit reviewed request queued");Check(!w.RequestParty(choice),"one in-flight request");
                    if(mode=="stale-member")w.Apply(Group());if(mode=="stale-name")w.Apply(Appearance(43,"Changed"));if(mode=="queued-transition")w.Apply([3,216,..N(0,1)]);Finish();return;
                }
                Finish();
            },stop.Token,tick:_=>Finish());
            if(clock is not null)
            {
                await dispatched.Task.WaitAsync(stop.Token);
                var deadline=leave?10000:30000;
                clock.AdvanceTo(deadline-100);await clock.WaitForTimerDueAsync(deadline,stop.Token);
                clock.AdvanceTo(deadline-1);Check(world.PartyControlPending && writes==1,"request remains pending just before expiry");
                clock.AdvanceTo(deadline);
            }
            await running;
        }
        catch(OperationCanceledException)when(done){}
        catch(IOException)when(mode=="failed-write"){Check(writes==1 && !world.PartyControlPending && world.Party is null,"interrupted request is never replayed");done=true;}
        Check(done,"fixture finished");return checks;
    }
    private sealed class Peer:Stream
    {
        private readonly Channel<byte> input=Channel.CreateUnbounded<byte>();public Action<byte[]>? Written;
        public void Receive(byte[] data){foreach(var b in data)input.Writer.TryWrite(b);}
        public override async ValueTask<int> ReadAsync(Memory<byte> b,CancellationToken token=default){var value=await input.Reader.ReadAsync(token);b.Span[0]=value;return 1;}
        public override ValueTask WriteAsync(ReadOnlyMemory<byte> b,CancellationToken token=default){token.ThrowIfCancellationRequested();Written?.Invoke(b.ToArray());return ValueTask.CompletedTask;}
        public override bool CanRead=>true;public override bool CanWrite=>true;public override bool CanSeek=>false;public override long Length=>throw new NotSupportedException();public override long Position{get=>throw new NotSupportedException();set=>throw new NotSupportedException();}
        public override void Flush(){}public override int Read(byte[] b,int o,int c)=>throw new NotSupportedException();public override void Write(byte[] b,int o,int c)=>throw new NotSupportedException();public override long Seek(long o,SeekOrigin s)=>throw new NotSupportedException();public override void SetLength(long n)=>throw new NotSupportedException();
    }
}
