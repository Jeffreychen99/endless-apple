using Endless.Apple.Protocol;
using System.Threading.Channels;
internal static class OnlinePlayersTests
{
    private static byte[] N(int v,int w)=>EoWire.Number(v,w);
    private static byte[] Roster()=>[38,223,..N(2,2),255,.."Preview"u8.ToArray(),255,.."Traveler"u8.ToArray(),255,..N(0,1),..N(1,1),255,.."Visitor"u8.ToArray(),255,255,..N(5,1),..N(4,1),.."SUN"u8.ToArray(),255];
    public static async Task<int> RunAsync()
    {
        var checks=0;void Check(bool ok,string why){if(!ok)throw new Exception(why);checks++;}
        var sample=new WorldOnlinePlayers([new("Zelda","",0,0,"SUN"),new("Owner","",0,0,"sun"),new("Ada","",0,0,"SEA"),new("Visitor","",0,0,"")]);
        Check(sample.Visible(OnlineRosterFilter.Guild,"owner",null).Select(p=>p.Name).SequenceEqual(new[]{"Owner","Zelda"}),"guild filter matches the current character's server tag ignoring case");
        Check(!sample.Visible(OnlineRosterFilter.Guild,"Visitor",null).Any() && !sample.Visible(OnlineRosterFilter.Guild,"Missing",null).Any(),"absent guild must not match unaffiliated players");
        Check(sample.Visible(OnlineRosterFilter.Friends,"Owner",["zelda","ADA"]).Select(p=>p.Name).SequenceEqual(new[]{"Ada","Zelda"}),"friend filter selects online friends in name order");
        Check(sample.Visible(OnlineRosterFilter.All,"Owner",null).First().Name=="Ada","default online roster sorted by name");
        var joined=sample.WithGuildTag("visitor","SUN");
        Check(joined.Visible(OnlineRosterFilter.Guild,"Absent",null,"SUN ").Select(p=>p.Name).SequenceEqual(new[]{"Owner","Visitor","Zelda"}),
            "known tag filters roster without depending on own row");
        Check(ReferenceEquals(joined,joined.WithGuildTag("Missing","SUN")) && ReferenceEquals(joined,joined.WithGuildTag("Visitor","sun")),
            "unlisted character and repeated update leave snapshot intact");
        Check(!joined.WithGuildTag("Visitor","").Visible(OnlineRosterFilter.Guild,"Owner",null).Any(p=>p.Name=="Visitor"),"departure removes member from guild filter");
        var bytes=Roster();var roster=WorldOnlinePlayers.Parse(bytes);
        Check(roster.Entries.Count==2 && roster.Entries[0]==new WorldOnlinePlayer("Preview","Traveler",0,1,"") && roster.Entries[1]==new WorldOnlinePlayer("Visitor","",5,4,"SUN"),"current roster fields");
        Check(WorldOnlinePlayers.Parse(bytes[..^1])==roster || WorldOnlinePlayers.Parse(bytes[..^1]).Entries.SequenceEqual(roster.Entries),"final split field may be unterminated");
        Check(WorldOnlinePlayers.Parse([38,223,..N(0,2),255]).Entries.Count==0,"confirmed empty");
        for(var i=0;i<bytes.Length-1;i++)
        {try{WorldOnlinePlayers.Parse(bytes.AsSpan(0,i));if(i<bytes.Length-4)throw new Exception("Truncated roster accepted");}catch(InvalidDataException){checks++;}}
        foreach(var invalid in new byte[][]{[38,223,..N(1,2),255,255,255,1,1,255],[38,223,..N(4097,2),255],[..bytes,255],[38,223,..N(1,2),255,.."Bad\nName"u8.ToArray(),255,255,1,1,255]})
        {try{WorldOnlinePlayers.Parse(invalid);throw new Exception("Malformed roster accepted");}catch(InvalidDataException){checks++;}}
        var world=new RechargedWorldState(42);Check(!world.RequestOnlinePlayers() && world.OnlinePlayers is null,"unknown differs from empty and pre-entry unavailable");
        foreach(var mode in new[]{"normal","empty","malformed","timeout","stale","replacement","late"})checks+=await Run(mode);
        return checks;
    }
    private static async Task<int> Run(string mode)
    {
        var checks=0;void Check(bool ok,string why){if(!ok)throw new Exception($"Online players {mode}: {why}");checks++;}
        var clock=mode is "timeout" or "late"?new ManualTimeProvider():null;var world=new RechargedWorldState(42,timeProvider:clock);var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,RechargedWireVersion.Current0458);
        using var peer=new Peer();using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(14));
        void Send(byte[] packet){var ids=RechargedIdentifiers.Outgoing(packet[0],packet[1]);packet[0]=ids.Action;packet[1]=ids.Family;peer.Receive(EoWire.Frame(RechargedSession.Transform(packet,world.Entered?20:6,true)));}
        var actor=Enumerable.Repeat((byte)1,52).ToArray();N(42,2).CopyTo(actor,0);N(100,3).CopyTo(actor,18);N(100,3).CopyTo(actor,21);
        byte[] Appearance()=>[13,224,.."Preview"u8.ToArray(),255,..actor,255];
        Send(Appearance());Send([241,226,..N(20,2),..N(70,2)]);Send([5,30,3,4,1,254,254,1,254,254,1,255]);
        var requested=false;var done=false;var writes=0;WorldOnlinePlayers? baseline=null;
        peer.Written=bytes=>
        {
            var body=RechargedSession.Transform(bytes.AsSpan(2),9,false);if(body[0]!=33 || body[1]!=48)return;
            writes++;Check(body.Length==4 && body[3]==255,"current33/48 request is raw FF only");
            if(mode is "timeout" or "late"){clock!.AdvanceTo(11000);return;}
            if(mode=="empty")Send([38,223,..N(0,2),255]);else{var reply=Roster();Send(mode=="malformed"?reply[..^6]:reply);}
        };
        void Finish()
        {
            if(done || !requested || world.OnlinePlayersPending)return;
            Check(writes==(mode=="stale"?0:1),"one dispatch and generation isolation");
            if(mode is "malformed" or "timeout" or "stale" or "late")Check(ReferenceEquals(world.OnlinePlayers,baseline) && world.OnlinePlayersStatus is not null,"last valid roster retained");
            else Check(world.OnlinePlayers?.Entries.Count==(mode=="empty"?0:2) && world.OnlinePlayersStatus is null,"complete server list confirmed");
            if(mode=="late"){world.Apply(Roster());Check(world.OnlinePlayers?.Entries.Count==2,"late read-only snapshot updates without replay");}
            Check((mode=="stale"?world.Actors.Count==0 && world.Player is null:world.Actors.Count==1 && world.Player!.Name=="Preview") && !world.InventoryUnsupported,"online names never become nearby actors or mutate items");
            done=true;stop.Cancel();
        }
        try
        {
            await world.RunAsync(peer,session,new RechargedWelcome(1,21,0,0,164){SessionId=42},w=>
            {
                if(!w.Entered)return;
                if(!requested)
                {
                    w.Apply(Roster());baseline=w.OnlinePlayers;requested=true;Check(w.RequestOnlinePlayers() && !w.RequestOnlinePlayers(),"one outstanding request");
                    if(mode is "stale" or "replacement")
                    {w.Apply([3,216,..N(0,1)]);if(mode=="replacement"){w.Apply([22,216,..N(0,1)]);w.Apply(Appearance());Check(w.RequestOnlinePlayers(),"new scene request supersedes queued old scene");}}
                    Finish();return;
                }
                Finish();
            },stop.Token,tick:_=>Finish());
        }
        catch(OperationCanceledException)when(done){}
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
