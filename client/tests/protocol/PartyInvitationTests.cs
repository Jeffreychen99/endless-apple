using Endless.Apple.Protocol;
using System.Threading.Channels;
internal static class PartyInvitationTests
{
    private static byte[] N(int v,int w)=>EoWire.Number(v,w);
    private static byte[] Member(int key,int id,string name)=>[..N(key,2),..N(id,2),1,1,1,1,1,1,1,..System.Text.Encoding.ASCII.GetBytes(name)];
    private static byte[] Invite(int kind=1,int id=43,string name="Partyfriend")=>[1,225,..N(kind,1),..N(id,2),..System.Text.Encoding.ASCII.GetBytes(name)];
    private static byte[] Group(string other="Partyfriend")=>[16,225,..Member(0,42,"Preview"),255,..Member(2,43,other),255];
    public static async Task<int> RunAsync()
    {
        var count=0;var parsed=WorldPartyInvitation.Parse(Invite(),7,2,10);
        if(parsed!=new WorldPartyInvitation(1,43,"Partyfriend",7,2,30010))throw new Exception("Party invitation fields");count++;
        foreach(var bad in new byte[][]{[1,225],Invite(2),Invite(1,0),Invite(1,43,"Bad\nName"),Invite(1,43,"")})
        {try{WorldPartyInvitation.Parse(bad,1,0,0);throw new Exception("Invalid invitation accepted");}catch(InvalidDataException){count++;}}
        foreach(var mode in new[]{"join","allow","cancel","stale","replacement","queued-transition","sent-transition","addition","wrong-name","malformed-refusal","timeout","failed-write","already-member","self"}.Concat(Enumerable.Range(0,7).Select(i=>"refused-"+i)))count+=await Run(mode);
        var quiet=new RechargedWorldState(42){ReceiveInteractionInvitations=false};
        byte[] trade=[1,236,139,..N(43,2),.."Tradefriend"u8.ToArray()];
        if(quiet.Apply(Invite()) || quiet.Apply(trade) || quiet.PartyInvitation is not null || quiet.Trade.Invitation is not null)
            throw new Exception("Disabled interaction preference accepted an incoming invitation.");
        quiet.Apply(Group());
        if(quiet.Party?.Members.Count!=2)throw new Exception("Disabled interaction preference blocked an authoritative party update.");
        quiet.ReceiveInteractionInvitations=true;
        if(!quiet.Apply(Invite()) || quiet.PartyInvitation?.PlayerId!=43 || !quiet.Apply(trade) || quiet.Trade.Invitation?.PlayerId!=43)
            throw new Exception("Restoring interaction preference did not allow new invitations.");
        return count+3;
    }
    private static async Task<int> Run(string mode)
    {
        using var scenario=ScenarioTiming.Measure("PartyInvitationTests/"+mode,(mode is "timeout" or "malformed-refusal")?"virtual":"real");
        var checks=0;void Check(bool ok,string why){if(!ok)throw new Exception($"Party invitation {mode}: {why}");checks++;}
        var clock=mode is "timeout" or "malformed-refusal"?new ManualTimeProvider():null;
        var world=new RechargedWorldState(42,timeProvider:clock);var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,RechargedWireVersion.Current0458);
        using var peer=new Peer();using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(14));
        void Send(byte[] packet){var ids=RechargedIdentifiers.Outgoing(packet[0],packet[1]);packet[0]=ids.Action;packet[1]=ids.Family;peer.Receive(EoWire.Frame(RechargedSession.Transform(packet,world.Entered?20:6,true)));}
        var actor=Enumerable.Repeat((byte)1,52).ToArray();N(42,2).CopyTo(actor,0);N(100,3).CopyTo(actor,18);N(100,3).CopyTo(actor,21);
        Send([13,224,.."Preview"u8.ToArray(),255,..actor,255]);Send([241,226,..N(20,2),..N(70,2)]);Send([5,30,3,4,1,254,254,1,254,254,1,255]);
        var stage=0;var writes=0;var done=false;var dispatched=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        peer.Written=bytes=>
        {
            var body=RechargedSession.Transform(bytes.AsSpan(2),9,false);if(body[0]!=3 || body[1]!=50)return;
            writes++;dispatched.TrySetResult();byte[] expected=[..N(mode=="allow"?0:1,1),..N(43,2)];Check(body.AsSpan(3).SequenceEqual(expected),"current acceptance mode and session ID");
            Check(world.PartyAcceptancePending && !world.CanSendPartyChat && world.Party?.Members.Count is not >=2,"no optimistic membership or party chat");
            if(mode=="failed-write")throw new IOException("Synthetic interrupted write");
            if(mode=="timeout")return;
            if(mode=="sent-transition")Send([3,216,..N(0,1)]);
            if(mode.StartsWith("refused-")){Send([2,225,..N(int.Parse(mode[8..]),1),.."Partyfriend"u8.ToArray()]);return;}
            if(mode=="malformed-refusal"){Send([2,225,255]);return;}
            if(mode=="replacement"){world.Apply(Invite(1,44,"Other"));Check(world.PartyInvitation is null,"replacement while pending cannot replace consent");}
            if(mode=="wrong-name"){world.Apply(Group("Different"));Check(world.PartyAcceptancePending,"different identity cannot confirm invitation");}
            if(mode=="addition"){Send([16,225,..Member(0,42,"Preview"),255]);Send([17,225,..Member(2,43,"Partyfriend")]);}
            else Send(Group());
        };
        void Finish()
        {
            if(done || stage!=1 || world.PartyAcceptancePending)return;
            var unsent=mode is "queued-transition";
            Check(writes==(unsent?0:1),"one explicit dispatch, no replay");
            if(mode is "timeout" or "malformed-refusal")
            {
                Check(world.PartyAcceptanceUnconfirmed && !world.InventoryUnsupported && !world.CanSendPartyChat,"ambiguous result contains party acceptance only");
                world.Apply(Invite());Check(world.PartyInvitation is null,"unconfirmed acceptance cannot be retried");world.Apply(Group());Check(!world.PartyAcceptanceUnconfirmed,"fresh full membership reconciles uncertain result");
            }
            else if(mode.StartsWith("refused-") || unsent)Check(!world.PartyAcceptanceUnconfirmed && world.Party?.Members.Count is not >=2,"refusal or unsent cancel changes no membership");
            else Check(!world.PartyAcceptanceUnconfirmed && world.Party!.Members.Count==2 && world.PartyAcceptanceStatus==(mode=="allow"?"Player joined your party.":"Joined party."),"authoritative roster confirms exact identities");
            done=true;stop.Cancel();
        }
        try
        {
            var running=world.RunAsync(peer,session,new RechargedWelcome(1,21,0,0,164){SessionId=42},w=>
            {
                if(!w.Entered || done)return;
                if(stage==0)
                {
                    stage=1;w.Apply(Invite(mode=="allow"?0:1,mode=="self"?42:43,mode=="self"?"Preview":"Partyfriend"));
                    if(mode=="self"){Check(w.PartyInvitation is null,"self invitation ignored");done=true;stop.Cancel();return;}
                    var choice=w.PartyInvitation!;Check(choice is not null && writes==0,"invitation alone never joins");
                    if(mode=="already-member"){w.Apply(Group());Check(!w.AcceptPartyInvitation(choice!),"existing party member cannot be accepted again");done=true;stop.Cancel();return;}
                    if(mode=="cancel"){w.DismissPartyInvitation(choice!);Check(w.PartyInvitation is null && !w.AcceptPartyInvitation(choice!) && writes==0,"cancel is local and sends nothing");done=true;stop.Cancel();return;}
                    if(mode=="stale"){w.Apply(Invite(1,44,"Other"));Check(!w.AcceptPartyInvitation(choice!) && writes==0,"replaced invitation cannot be accepted");done=true;stop.Cancel();return;}
                    Check(w.CanAcceptPartyInvitation(choice!) && w.AcceptPartyInvitation(choice!),"explicit acceptance queued");Check(!w.AcceptPartyInvitation(choice!),"double acceptance rejected");
                    Check(w.PartyChatStatus=="Joining party…","party composer explains pending acceptance");
                    if(mode=="queued-transition")w.Apply([3,216,..N(0,1)]);Finish();return;
                }
                Finish();
            },stop.Token,tick:_=>Finish());
            if(clock is not null)
            {
                await dispatched.Task.WaitAsync(stop.Token);
                var deadline=10000;
                clock.AdvanceTo(deadline-100);await clock.WaitForTimerDueAsync(deadline,stop.Token);
                clock.AdvanceTo(deadline-1);Check(world.PartyAcceptancePending && writes==1,"request remains pending just before expiry");
                clock.AdvanceTo(deadline);
            }
            await running;
        }
        catch(OperationCanceledException)when(done){}
        catch(IOException)when(mode=="failed-write"){Check(writes==1 && !world.PartyAcceptancePending && world.PartyAcceptanceUnconfirmed && !world.InventoryUnsupported,"interrupted write is not replayed or successful");done=true;}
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
