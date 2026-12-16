using Endless.Apple.Protocol;
using System.Threading.Channels;
internal static class PartyChatTests
{
    private static byte[] N(int v,int w)=>EoWire.Number(v,w);
    private static byte[] Member(int key,int id,string name)=>[..N(key,2),..N(id,2),1,1,1,1,1,1,1,..System.Text.Encoding.ASCII.GetBytes(name)];
    private static byte[] Group()=>[16,225,..Member(0,42,"Preview"),255,..Member(2,43,"Partyfriend"),255];
    public static async Task<int> RunAsync()
    {
        var checks=await VerifyDetails();void Check(bool ok,string why){if(!ok)throw new Exception(why);checks++;}
        var group=WorldParty.Parse(Group());Check(group.Members.Count==2 && group.Members[0]==new WorldPartyMember(0,42,"Preview"),"opaque member key zero and separate session ID");
        Check(WorldParty.Parse([241,225]).Members.Count==0,"empty snapshot");
        var legacy=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,RechargedWireVersion.Legacy0457);
        try{legacy.RemovePartyMember(0);throw new Exception("Unverified legacy member-removal route enabled");}catch(InvalidOperationException){checks++;}
        var roles=new RechargedWorldState(42);roles.Apply(Group());roles.Apply([180,225,..N(2,2)]);
        Check(roles.Party!.Members.Count==2 && roles.Party.Members.Single(m=>m.Key==2).IsLeader,"current raw59 changes leader without removing anyone");
        roles.Apply([180,225,..N(0,2)]);
        Check(roles.Party.Members.Single(m=>m.Key==0).IsLeader && roles.Party.Members.Count(m=>m.IsLeader)==1,"handoff to opaque key zero replaces previous leader");
        var known=roles.Party;roles.Apply([180,225,..N(99,2)]);
        Check(ReferenceEquals(known,roles.Party) && roles.PartyIssue is not null,"unknown leader retains roster and disables actions until full refresh");
        var leader1=Member(0,42,"Preview");leader1[4]=2;var leader2=Member(2,43,"Other");leader2[4]=2;
        try{WorldParty.Parse([16,225,..leader1,255,..leader2,255]);throw new Exception("Ambiguous leaders accepted");}catch(InvalidDataException){checks++;}
        foreach(var bad in new byte[][]{[16,225,..Member(0,42,"Preview"),255,..Member(0,43,"Other"),255],[16,225,..Member(0,42,"Preview"),255,..Member(2,42,"Other"),255],[16,225,1,1],[16,225,..Member(0,42,"Bad\nName"),255]})
        {try{WorldParty.Parse(bad);throw new Exception("Invalid party roster accepted");}catch(InvalidDataException){checks++;}}
        foreach(var mode in new[]{"normal","no-group","partial","clear","own-left","peer-left","replacement","malformed","identical","transition","muted","failed-write","unknown-speaker","wrong-session","addition"})checks+=await Run(mode);
        return checks;
    }
    private static async Task<int> Run(string mode)
    {
        var checks=0;void Check(bool ok,string why){if(!ok)throw new Exception($"Party {mode}: {why}");checks++;}
        var world=new RechargedWorldState(42);var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,RechargedWireVersion.Current0458);
        using var peer=new Peer();using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(4));
        void Send(byte[] packet){var ids=RechargedIdentifiers.Outgoing(packet[0],packet[1]);packet[0]=ids.Action;packet[1]=ids.Family;peer.Receive(EoWire.Frame(RechargedSession.Transform(packet,world.Entered?20:6,true)));}
        byte[] Appearance(int id,string name){var a=Enumerable.Repeat((byte)1,52).ToArray();N(id,2).CopyTo(a,0);N(100,3).CopyTo(a,18);N(100,3).CopyTo(a,21);return [13,224,..System.Text.Encoding.ASCII.GetBytes(name),255,..a,255];}
        // Membership may arrive before world readiness or during a map transition.
        Send(Group());Send(Appearance(42,"Preview"));Send(Appearance(43,"Partyfriend"));Send([5,30,3,4,1,254,254,1,254,254,1,255]);
        var stage=0;var writes=0;var done=false;
        peer.Written=bytes=>
        {
            var body=RechargedSession.Transform(bytes.AsSpan(2),9,false);if(body[0]!=31 || body[1]!=26)return;
            writes++;Check(body.AsSpan(3).SequenceEqual("Hello party"u8),"verified31/26 body only");
            if(mode=="failed-write")throw new IOException("Synthetic interrupted write");
            Send([36,200,..N(42,2),..N(0,2),255,.."Hello party"u8.ToArray()]);
            Send([36,200,..N(mode=="wrong-session"?44:43,2),..N(mode=="unknown-speaker"?9:2,2),255,.."Ready!"u8.ToArray()]);
        };
        void Finish()
        {
            if(done || stage!=1 || world.ChatPending)return;
            var cancelled=mode is "clear" or "own-left" or "peer-left" or "replacement" or "malformed" or "transition" or "muted";
            if(cancelled)
            {Check(writes==0 && world.ChatEntries.Single(e=>e.Channel==WorldChatChannel.Party).Delivery==WorldChatDelivery.Failed,"membership/scene/mute change cancels unsent chat");done=true;stop.Cancel();return;}
            if(!world.ChatEntries.Any(e=>e.Message=="Ready!") && world.ChatStatus!="An unsupported chat message was skipped.")return;
            Check(writes==1 && world.ChatEntries.Count(e=>e.Message=="Hello party")==1,"one send and echo deduplication");
            Check(world.ChatEntries.Single(e=>e.Message=="Hello party").Delivery==WorldChatDelivery.Received,"own echo confirms entry");
            if(mode is "unknown-speaker" or "wrong-session")Check(!world.ChatEntries.Any(e=>e.Message=="Ready!") && world.Actors.Single(a=>a.Id==43).Speech is null,"unconfirmed speaker cannot appear in chat or speech");
            else Check(world.ChatEntries.Any(e=>e.Speaker=="Partyfriend" && e.Message=="Ready!") && world.Actors.Single(a=>a.Id==43).Speech is {Message:"Ready!",IsParty:true},"member keys resolve names and matching nearby speech");
            done=true;stop.Cancel();
        }
        try
        {
            await world.RunAsync(peer,session,new RechargedWelcome(1,21,0,0,164){SessionId=42},w=>
            {
                if(!w.Entered)return;
                if(stage==0)
                {
                    if(mode=="no-group")w.Apply([37,225]);if(mode=="partial")w.Apply([16,225,..Member(0,42,"Preview"),255]);
                    if(mode is "no-group" or "partial"){Check(!w.CanSendPartyChat && !w.RequestChat(new(WorldChatChannel.Party,"Hello party")),"confirmed multi-member party required");done=true;stop.Cancel();return;}
                    if(mode=="addition"){w.Apply([16,225,..Member(0,42,"Preview"),255]);Check(!w.CanSendPartyChat,"one member cannot authorize group composition");w.Apply([17,225,..Member(2,43,"Partyfriend")]);}
                    Check(w.CanSendPartyChat,"initial authoritative roster enables party chat");stage=1;
                    Check(w.RequestChat(new(WorldChatChannel.Party,"Hello party")),"explicit party message queued");Check(w.PartyChatStatus=="Sending…","pending send does not claim missing membership");
                    if(mode=="clear")w.Apply([37,225]);if(mode=="own-left")w.Apply([27,225,1,..N(0,2),1]);
                    if(mode=="peer-left")w.Apply([27,225,1,..N(2,2),1]);
                    if(mode=="replacement")w.Apply([16,225,..Member(0,42,"Preview"),255,..Member(3,44,"Newmember"),255]);
                    if(mode=="identical")w.Apply(Group());if(mode=="malformed"){var old=w.Party;w.Apply([16,225,1]);Check(ReferenceEquals(old,w.Party) && !w.CanSendPartyChat,"bad roster retained but cannot authorize sending");}
                    if(mode=="transition")w.Apply([3,216,..N(0,1)]);if(mode=="muted")w.Apply([31,200,..N(5,2),.."Moderator"u8.ToArray()]);
                    Finish();return;
                }
                Finish();
            },stop.Token,tick:_=>Finish());
        }
        catch(OperationCanceledException)when(done){}
        catch(IOException)when(mode=="failed-write"){Check(writes==1 && world.ChatEntries.Single(e=>e.Message=="Hello party").Delivery==WorldChatDelivery.Unconfirmed,"failed write never replayed");done=true;}
        Check(done,"fixture finished");return checks;
    }
    private static async Task<int> VerifyDetails()
    {
        int checks=0;bool completed=false;
        void Check(bool ok,string message){if(!ok)throw new Exception(message);checks++;}
        var parsed=WorldParty.ReadMember([..N(9,2),..N(43,2),..N(3,1),..N(392,2),..N(29,2),..N(37,1),..N(80,1),.."Ranger"u8.ToArray()]);
        Check(parsed is {Key:9,PlayerId:43,IsLeader:true,MapId:392,Level:29,HealthPercent:37,ManaPercent:80},"roster detail field ordering");
        using var peer=new SyntheticPeerStream();
        using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var world=new RechargedWorldState(42);
        var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,RechargedWireVersion.Current0459);
        void Seed(byte action,byte family,byte[] body)
        {
            var wire=RechargedIdentifiers0459.Outgoing(action,family);
            peer.Receive(EoWire.Frame(RechargedSession.Transform([wire.Action,wire.Family,..body],6,true)));
        }
        var actor=Enumerable.Repeat((byte)1,52).ToArray();
        N(42,2).CopyTo(actor,0);N(100,3).CopyTo(actor,18);N(100,3).CopyTo(actor,21);
        Seed(13,224,[.."Preview"u8.ToArray(),255,..actor,255]);
        Seed(241,226,[..N(20,2),..N(70,2)]);
        Seed(5,30,[3,4,1,254,254,1,254,254,1,255]);
        try
        {
            await world.RunAsync(peer,session,new RechargedWelcome(1,21,0,0,164){SessionId=42},w=>
            {
                if(!w.Entered || completed)return;
                completed=true;w.Apply(Group());var original=w.Party!;
                var wire=RechargedIdentifiers0459.Outgoing(22,225);
                Check(wire.Action==17 && wire.Family==51,"current party detail identifiers");
                Check(w.CanLeaveParty(original),"confirmed party can be left");
                w.Apply([22,225,..N(1,1),..N(2,2),..N(37,1),..N(80,1)]);
                Check(w.Party!.Members[1] is {HealthPercent:37,ManaPercent:80},"party resource percentages");
                Check(w.CanLeaveParty(original),"resource update keeps review identity");
                w.Apply([22,225,..N(0,1),..N(2,2),..N(392,2)]);
                w.Apply([22,225,..N(2,1),..N(2,2),..N(29,2)]);
                Check(w.Party.Members[1] is {MapId:392,Level:29,HealthPercent:37},"independent map and level updates");
                var known=w.Party;
                w.Apply([22,225,..N(1,1),..N(99,2),..N(2,1),..N(3,1)]);
                w.Apply([22,225,..N(1,1),..N(2,2),1]);
                Check(ReferenceEquals(known,w.Party) && w.PartyIssue is null,"bad details cannot poison membership");
                Check(w.CanSendPartyChat,"informational updates preserve party chat eligibility");
                w.Apply(Group());
                Check(!w.CanLeaveParty(original),"new roster receipt invalidates old review");
                stop.Cancel();
            },stop.Token);
        }
        catch(OperationCanceledException)when(completed){}
        Check(completed,"party details fixture completed");
        return checks;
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
