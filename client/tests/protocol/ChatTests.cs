using System.Text;
using System.Threading.Channels;
using Endless.Apple.Protocol;

internal static class ChatTests
{
    private static byte[] N(int n,int width)=>EoWire.Number(n,width);
    public static async Task<int> RunAsync()
    {
        var count=0;void Check(bool ok,string why){if(!ok)throw new Exception("Chat: "+why);count++;}
        var world=new RechargedWorldState(42);
        Check(!world.RequestChat(new(WorldChatChannel.Local,"hello")),"sent before entry");
        foreach(var bad in new[]{""," ","\rhello","a\nb","a\u00ffb","🙂",new string('x',129)})
            Check(WorldChat.Validate(new(WorldChatChannel.Local,bad)) is not null,"invalid text accepted");
        Check(WorldChat.Validate(new(WorldChatChannel.Local,new string('x',128))) is null,"boundary text rejected");
        Check(WorldChat.Validate(new(WorldChatChannel.System,"hello")) is not null,"system send accepted");
        foreach(var name in new[]{"","two words","Some\u00ffName",new string('a',33)})
            Check(WorldChat.Validate(new(WorldChatChannel.Whisper,"hello",name)) is not null,"invalid recipient accepted");
        Check(world.Apply([21,200,..N(42,2),.."Hello"u8.ToArray()]),"local packet ignored");
        Check(world.ChatEntries[^1].PlayerId==42 && world.ChatEntries[^1].Message=="Hello","local layout");
        Check(world.Apply([51,200,.."Visitor"u8.ToArray(),255,.."Hi"u8.ToArray()]),"whisper ignored");
        Check(world.ChatEntries[^1].Channel==WorldChatChannel.Whisper && world.ChatEntries[^1].Speaker=="Visitor","whisper fields");
        Check(world.Apply([1,200,.."Guildmate"u8.ToArray(),255,.."Guild hello"u8.ToArray()]),"guild ignored");
        Check(world.ChatEntries[^1].Channel==WorldChatChannel.Guild,"guild channel");
        Check(world.Apply([1,200,.."Guildmate"u8.ToArray(),255,.."Terminated"u8.ToArray(),255]) && world.ChatEntries[^1].Message=="Terminated","final FF field delimiter");
        var before=world.ChatEntries;
        foreach(var bad in new byte[][]{[21,200,1],[21,200,..N(2,2),255],[51,200,.."Visitor"u8.ToArray()],[1,200,255,65],[51,200,65,255,65,255,66],[22,200,0]})
        {Check(world.Apply(bad),"malformed message not contained");Check(ReferenceEquals(before,world.ChatEntries),"malformed message changed log");}
        Check(world.Apply([180,200,65,255,66]) && world.ChatEntries[^1].Channel==WorldChatChannel.Guide,"verified guide chat remains separate from public channels");
        for(var i=0;i<250;i++)world.Apply([22,200,..Encoding.ASCII.GetBytes($"Notice {i}")]);
        Check(world.ChatEntries.Count==WorldChat.HistoryLimit && world.ChatEntries[0].Message=="Notice 50","unbounded/out-of-order history");
        foreach(var channel in new[]{WorldChatChannel.Local,WorldChatChannel.Whisper,WorldChatChannel.Guild,WorldChatChannel.Global})count+=await Session(channel,false,false);
        count+=await Session(WorldChatChannel.Local,true,false);count+=await Session(WorldChatChannel.Whisper,false,true);
        count+=await Session(WorldChatChannel.Local,false,false,true);
        count+=await Session(WorldChatChannel.Local,true,false,false,true);
        foreach(var mode in Enum.GetValues<WhisperReception>())count+=await CurrentAlerts(mode);
        count+=await CurrentAlerts(WhisperReception.Friends,hasFriends:false);
        return count;
    }
    private static async Task<int> CurrentAlerts(WhisperReception mode,bool hasFriends=true)
    {
        var checks=0;void Check(bool ok,string why){if(!ok)throw new Exception("Current chat alerts: "+why);checks++;}
        var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,RechargedWireVersion.Current0459);
        var world=new RechargedWorldState(42){WhisperReception=mode,FilterChatText=(message,policy)=>policy.Level==3?message.ToUpperInvariant():message};using var peer=new SyntheticPeerStream();using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(4));
        void Receive(byte[] body,bool initial=false)=>peer.Receive(EoWire.Frame(RechargedSession.Transform(body,initial?6:20,true)));
        void Initialize(byte[] body)
        {
            var ids=RechargedIdentifiers0459.Outgoing(body[0],body[1]);
            body[0]=ids.Action;body[1]=ids.Family;Receive(body,initial:true);
        }
        var actor=Enumerable.Repeat((byte)1,52).ToArray();N(42,2).CopyTo(actor,0);N(4,1).CopyTo(actor,2);N(5,1).CopyTo(actor,3);N(100,3).CopyTo(actor,18);N(100,3).CopyTo(actor,21);
        Initialize([13,224,.. "Preview"u8.ToArray(),255,..actor,255]);
        Initialize([5,30,3,4,1,254,254,1,254,254,1,255]);
        var phase=0;var done=false;var refusals=0;
        var expectRefusal=mode==WhisperReception.Friends && hasFriends;
        var hearsVisitor=mode==WhisperReception.Everyone;
        var hearsFriend=hearsVisitor || expectRefusal;
        peer.Written=bytes=>
        {
            var packet=RechargedSession.Transform(bytes.AsSpan(2),9,false);
            if(packet[1]!=27)return;
            Check(expectRefusal && packet[0]==23 && packet.AsSpan(3).SequenceEqual("Visitor"u8),
                "friends-only refusal sends raw23/27 with the actual sender name");
            refusals++;
        };
        try
        {
            await world.RunAsync(peer,session,new RechargedWelcome(1,21,0,0,164){SessionId=42},w=>
            {
                if(!w.Entered)return;
                if(phase==0)
                {
                    phase=1;w.SocialDirectory.Receive([242,222,.. "Ignored"u8.ToArray()]);
                    if(hasFriends)w.SocialDirectory.Receive([241,222,.. "Friend"u8.ToArray()]);
                    Receive([55,28,..N(133,1),..N(1,1),..N(1,1)]);
                    Receive([55,28,0]); // Truncated policy must leave the previous floor in place.
                    Receive([40,28,.. "Visitor"u8.ToArray(),255,.. "Whisper"u8.ToArray()]);
                    Receive([40,28,.. "Friend"u8.ToArray(),255,.. "Friend reply"u8.ToArray()]);
                    Receive([53,28,.. "Guide"u8.ToArray(),255,.. "Guide reply"u8.ToArray()]);
                    Receive([1,28,.. "Guildmate"u8.ToArray(),255,.. "Guild reply"u8.ToArray()]);
                    Receive([40,28,.. "Ignored"u8.ToArray(),255,.. "Ignored whisper"u8.ToArray()]);
                    Receive([17,28,.. "End of fixture"u8.ToArray()]);
                    return;
                }
                if(w.ChatEntries.LastOrDefault()?.Message!="End of fixture" || expectRefusal && refusals==0)return;
                Check(w.ServerChatFilter==new WorldChatFilterPolicy(3,3,2,1),"raw chat policy sets the clamped floor; truncated policy preserves it");
                Check(w.ChatEntries.Any(e=>e.Channel==WorldChatChannel.System && e.Message.Contains("server.overwrite.filter: 3/3",StringComparison.Ordinal)) &&
                    w.ChatEntries.Any(e=>e is {Message:"Guild reply",DisplayMessage:"GUILD REPLY"}),
                    "the server can report its filter settings and apply its floor when local word filtering is off");
                var cues=w.TakeChatAlertSounds();
                Check(refusals==(expectRefusal?1:0),"one or zero refusals according to mode");
                Check(w.ChatEntries.Any(e=>e.Speaker=="Visitor")==hearsVisitor &&
                    w.ChatEntries.Any(e=>e.Speaker=="Friend")==hearsFriend &&
                    w.ChatEntries.All(e=>e.Speaker!="Ignored"),"reception setting and ignores control visible whispers");
                var whisperCount=(hearsVisitor?1:0)+(hearsFriend?1:0);
                var expected=Enumerable.Repeat(WorldSoundBank.PersonalAlert,whisperCount+1).Append(WorldSoundBank.GuildAlert);
                Check(cues.Select(c=>c.Bank).SequenceEqual(expected),"alerts follow accepted channels only");
                Check(cues.Select(c=>WorldSceneSound.RelativePath(c.Id,c.Bank)).SequenceEqual(
                    Enumerable.Repeat("sfx/client/sfx009.wav",whisperCount).Concat(["sfx/client/sfx029.wav","sfx/client/sfx029.wav"])),"shipped alert clips");
                Check(w.TakeChatAlertSounds().Length==0,"one-shot queue drains");
                done=true;stop.Cancel();
            },stop.Token);
        }
        catch(OperationCanceledException)when(done){}
        Check(done,"bounded fixture completion");return checks;
    }

    private static async Task<int> Session(WorldChatChannel channel,bool stale,bool failure,bool writeFailure=false,bool replacement=false)
    {
        var count=0;void Check(bool ok,string why){if(!ok)throw new Exception($"Chat {channel}: {why}");count++;}
        var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,RechargedWireVersion.Current0458);
        var world=new RechargedWorldState(42);using var peer=new Peer();using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(4));
        void Receive(byte[] body)
        {var ids=RechargedIdentifiers.Outgoing(body[0],body[1]);body[0]=ids.Action;body[1]=ids.Family;peer.Receive(EoWire.Frame(RechargedSession.Transform(body,world.Entered?20:6,true)));}
        var actor=Enumerable.Repeat((byte)1,52).ToArray();N(42,2).CopyTo(actor,0);N(4,1).CopyTo(actor,2);N(5,1).CopyTo(actor,3);N(100,3).CopyTo(actor,18);N(100,3).CopyTo(actor,21);
        Receive([13,224,.."Preview"u8.ToArray(),255,..actor,255]);Receive([5,30,3,4,1,254,254,1,254,254,1,255]);
        var sent=0;var requested=false;var done=false;
        List<WorldChatEntry> transcript=[];
        world.ChatLineCommitted+=transcript.Add;
        peer.Written=bytes=>
        {
            var body=RechargedSession.Transform(bytes.AsSpan(2),9,false);
            if(body[1]==25){Check(body[0]==31 && body.AsSpan(3).SequenceEqual("y"u8),"global open serializer");Receive([38,200]);return;}
            if(body[1]!=26)return;sent++;
            Check(body[0]==(channel==WorldChatChannel.Local?18:channel==WorldChatChannel.Whisper?43:channel==WorldChatChannel.Global?49:1),"wrong wire action");
            byte[] expected=replacement?"new scene"u8.ToArray():channel==WorldChatChannel.Whisper?[.."Visitor"u8.ToArray(),255,.."hello"u8.ToArray()]:"hello"u8.ToArray();
            Check(body.AsSpan(3).SequenceEqual(expected),"wrong chat serialization");
            if(writeFailure)throw new IOException("Synthetic write interruption");
            if(failure)Receive([2,200,..N(1,2),.."Visitor"u8.ToArray()]);
        };
        try
        {
            await world.RunAsync(peer,session,new RechargedWelcome(1,21,0,0,164){SessionId=42},w=>
            {
                if(done || !w.Entered || w.Player is null)return;
                if(channel==WorldChatChannel.Global && !w.GlobalChatListening)
                {if(!w.GlobalChatPending)Check(w.RequestGlobalChat(),"global open refused");return;}
                if(!requested)
                {
                    requested=true;Check(w.RequestChat(new(channel,"hello","Visitor")),"request refused");
                    Check(w.ChatPending && w.ChatEntries[^1].Delivery==WorldChatDelivery.Sending,"queue presented as delivery");
                    Check(w.Player.Speech is null,"unsent message displayed as world speech");
                    Check(transcript.Count==0,"queued message appeared in transcript before a completed write");
                    Check(!w.RequestChat(new(channel,"duplicate","Visitor")),"duplicate queued");
                    if(stale)
                    {
                        w.Apply([3,216,..N(0,1)]);
                        if(replacement)
                        {
                            w.Apply([22,216,..N(0,1)]);w.Apply([13,224,.."Preview"u8.ToArray(),255,..actor,255]);
                            Check(w.RequestChat(new(channel,"new scene")),"new scene message refused");
                        }
                    }
                    return;
                }
                if(w.ChatPending)return;
                if(failure && w.ChatStatus!="Visitor was not found.")return;
                Check(sent==(stale && !replacement?0:1),"stale send or duplicate write");
                Check(w.ChatEntries[0].Delivery==(stale?WorldChatDelivery.Failed:WorldChatDelivery.SentToServer),"wrong send result");
                if(!stale)Check((w.Player.Speech is not null)==(channel==WorldChatChannel.Local),"wrong outbound channel showed world speech");
                if(replacement)Check(w.ChatEntries[^1].Delivery==WorldChatDelivery.SentToServer && w.ChatEntries[^1].Message=="new scene","stale command canceled a newer message");
                if(failure)Check(w.ChatEntries[^1].Channel==WorldChatChannel.System && w.ChatEntries[^1].Message=="Visitor was not found.","whisper refusal missing");
                if(channel==WorldChatChannel.Local && !stale)
                {
                    var speech=w.Player.Speech;
                    w.Apply([21,200,..N(42,2),.."hello"u8.ToArray()]);Check(w.ChatEntries.Count==1 && w.ChatEntries[0].Delivery==WorldChatDelivery.Received,"own echo duplicated the sent line");
                    Check(ReferenceEquals(speech,w.Player.Speech),"own echo restarted speech lifetime");
                }
                if(channel==WorldChatChannel.Global)
                {
                    w.Apply([3,216,..N(0,1)]);Check(w.Player is null && w.GlobalChatListening,"written global subscription lost on map transition");
                    w.Apply([70,200,.."Preview"u8.ToArray(),255,.."hello"u8.ToArray()]);Check(w.ChatEntries.Count==1 && w.ChatEntries[0].Delivery==WorldChatDelivery.Received,"global echo during map load duplicated sent line");
                }
                if(!stale && !failure)Check(!w.RequestChat(new(channel,"burst","Visitor")),"unbounded send burst");
                done=true;stop.Cancel();
            },stop.Token,tick:w=>{if(stale && !replacement && requested && !w.ChatPending){Check(sent==0,"stale queued chat sent");done=true;stop.Cancel();}});
        }
        catch(OperationCanceledException)when(done){}
        catch(IOException)when(writeFailure)
        {Check(sent==1 && !world.ChatPending && world.ChatEntries[0].Delivery==WorldChatDelivery.Unconfirmed,"failed write claimed success/retried");done=true;}
        Check(done,"fixture did not finish");
        Check(transcript.Count(entry=>entry.Channel==channel)==(writeFailure || stale && !replacement?0:1),
            "transcript included a failed write, missed a completed send, or duplicated its echo");
        return count;
    }
    internal sealed class Peer:Stream
    {
        private readonly Channel<byte> input=Channel.CreateUnbounded<byte>();public Action<byte[]>? Written;
        public void Receive(byte[] data){foreach(var b in data)input.Writer.TryWrite(b);}
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer,CancellationToken token=default)
        {var value=await input.Reader.ReadAsync(token);buffer.Span[0]=value;return 1;}
        public override ValueTask WriteAsync(ReadOnlyMemory<byte> data,CancellationToken token=default)
        {token.ThrowIfCancellationRequested();Written?.Invoke(data.ToArray());return ValueTask.CompletedTask;}
        public override bool CanRead=>true;public override bool CanWrite=>true;public override bool CanSeek=>false;
        public override long Length=>throw new NotSupportedException();public override long Position{get=>throw new NotSupportedException();set=>throw new NotSupportedException();}
        public override int Read(byte[] b,int o,int c)=>throw new NotSupportedException();public override void Write(byte[] b,int o,int c)=>throw new NotSupportedException();
        public override void Flush(){}public override long Seek(long o,SeekOrigin s)=>throw new NotSupportedException();public override void SetLength(long n)=>throw new NotSupportedException();
    }
}
