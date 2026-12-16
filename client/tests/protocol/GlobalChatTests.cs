using Endless.Apple.Protocol;
using System.Text;

internal static class GlobalChatTests
{
    private static byte[] N(int n,int width)=>EoWire.Number(n,width);
    private static byte[] History(params string[] fields)=>[38,200,..Encoding.Latin1.GetBytes(string.Join('\u00ff',fields))];
    public static async Task<int> RunAsync()
    {
        var count=0;void Check(bool ok,string why){if(!ok)throw new Exception("Global chat: "+why);count++;}
        Check(WorldChat.ParseBackfill([38,200]).Count==0,"empty history");
        var rows=WorldChat.ParseBackfill([..History("Visitor","Hello","Visitor","Hello"),255]);
        Check(rows.Count==2 && rows[0]==rows[1],"order/duplicates/final delimiter");
        foreach(var packet in new[]{new byte[]{38,200,255},History("Visitor"),History("Visitor",""),History("Visitor","a"),History("Visitor","Hello","orphan"),
            History(new string('n',33),"Hello"),History("Visitor","Bad\ntext"),History("Visitor",new string('x',2049)),
            History(Enumerable.Range(0,51).SelectMany(_=>new[]{"Visitor","Hello"}).ToArray())})
        {
            var refused=false;try{WorldChat.ParseBackfill(packet);}catch(InvalidDataException){refused=true;}
            Check(refused,"unsupported history accepted");
        }
        Check(WorldChat.ParseBackfill(History(Enumerable.Range(0,50).SelectMany(_=>new[]{"Visitor","Hello"}).ToArray())).Count==50,"50-row boundary");
        Check(!new RechargedWorldState(42).RequestGlobalChat(),"open before entry");
        count+=await Session("merge");count+=await Session("malformed");count+=await Session("timeout");
        count+=await Session("stale");count+=await Session("replacement");count+=await Session("rapid");count+=await Session("write-failure");count+=await Session("close-before-send");
        count+=await Session("send-during-load");
        return count;
    }
    private static async Task<int> Session(string variant)
    {
        var count=0;void Check(bool ok,string why){if(!ok)throw new Exception($"Global {variant}: {why}");count++;}
        var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,RechargedWireVersion.Current0458);
        var clock=variant=="timeout"?new ManualTimeProvider():null;
        var world=new RechargedWorldState(42,timeProvider:clock);using var peer=new ChatTests.Peer();using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(13));
        void Receive(byte[] body)
        {var ids=RechargedIdentifiers.Outgoing(body[0],body[1]);body[0]=ids.Action;body[1]=ids.Family;peer.Receive(EoWire.Frame(RechargedSession.Transform(body,world.Entered?20:6,true)));}
        var actor=Enumerable.Repeat((byte)1,52).ToArray();N(42,2).CopyTo(actor,0);N(4,1).CopyTo(actor,2);N(5,1).CopyTo(actor,3);N(100,3).CopyTo(actor,18);N(100,3).CopyTo(actor,21);
        Receive([13,224,.."Preview"u8.ToArray(),255,..actor,255]);Receive([5,30,3,4,1,254,254,1,254,254,1,255]);
        var writes=0;var stage=0;var done=false;IReadOnlyList<WorldChatEntry>? before=null;
        peer.Written=bytes=>
        {
            var body=RechargedSession.Transform(bytes.AsSpan(2),9,false);
            Check(variant!="close-before-send" || body[1]!=26,"unsent broadcast escaped after leaving channel");
            if(body[1]==26 && variant=="send-during-load")
            {Check(body[0]==49,"send-during-load action");Receive(History("Visitor","Older","Preview","hello","Visitor","Later"));return;}
            if(body[1]!=25)return;writes++;
            if(body[0]==32){Check(body.AsSpan(3).SequenceEqual("n"u8),"close payload");if(clock is not null)clock.AdvanceTo(clock.GetTimestamp()+100);return;}
            Check(body[0]==31 && body.AsSpan(3).SequenceEqual("y"u8),"open payload");
            if(variant=="write-failure")throw new IOException("Synthetic interrupted subscription");
            if(variant=="send-during-load")return;
            if(variant=="timeout"){clock!.AdvanceTo(11000);return;}
            if(variant=="malformed"){Receive(History("Visitor","Hello","orphan"));return;}
            Receive([70,200,.."Visitor"u8.ToArray(),255,.."Live hello"u8.ToArray()]);
            Receive(History("Visitor","Older","Visitor","Hello","Visitor","Hello","Visitor","Live hello"));
        };
        try
        {
            await world.RunAsync(peer,session,new RechargedWelcome(1,21,0,0,164){SessionId=42},w=>
            {
                if(done || !w.Entered || w.Player is null || stage==3)return;
                if(stage==0)
                {
                    stage=1;w.Apply([1,200,.."Guildmate"u8.ToArray(),255,.."Guild stays"u8.ToArray()]);
                    w.Apply([70,200,.."Visitor"u8.ToArray(),255,.."Older"u8.ToArray()]);before=w.ChatEntries;
                    Check(!w.RequestChat(new(WorldChatChannel.Global,"hello")),"broadcast before opening");
                    Check(w.RequestGlobalChat(),"open refused");Check(w.GlobalChatPending && !w.CanSendGlobalChat,"queued open claimed listening");
                    Check(!w.RequestGlobalChat(),"duplicate pending open");
                    if(variant is "stale" or "replacement")
                    {
                        w.Apply([3,216,..N(0,1)]);
                        if(variant=="replacement")
                        {w.Apply([22,216,..N(0,1)]);w.Apply([13,224,.."Preview"u8.ToArray(),255,..actor,255]);Check(w.RequestGlobalChat(),"replacement refused");}
                    }
                    if(variant=="rapid"){Check(w.RequestGlobalChat(false),"close queued");Check(w.RequestGlobalChat(),"rapid reopen refused");}
                    return;
                }
                if(variant=="send-during-load" && stage==1 && w.GlobalChatListening)
                {stage=4;Check(w.RequestChat(new(WorldChatChannel.Global,"hello")),"send while history loads refused");return;}
                if(w.GlobalChatPending || variant=="stale")return;
                Check(w.GlobalChatListening && w.CanSendGlobalChat,"completed write not usable");
                if(variant is "malformed" or "timeout")
                {
                    Check(ReferenceEquals(before,w.ChatEntries),"invalid history changed retained log");
                    Check(w.GlobalChatStatus?.Contains(variant=="timeout"?"did not respond":"unavailable")==true,"missing history failure feedback");
                }
                else if(variant=="send-during-load")
                {
                    var messages=w.ChatEntries.Where(e=>e.Channel==WorldChatChannel.Global).Select(e=>e.Message).ToArray();
                    Check(messages.SequenceEqual(new[]{"Older","hello","Later"}),"own history confirmation reordered older messages");
                    var entry=w.ChatEntries.Single(e=>e.Message=="hello");Check(entry.Delivery==WorldChatDelivery.Received,"history failed to confirm own send");
                    w.Apply([70,200,.."Preview"u8.ToArray(),255,.."hello"u8.ToArray()]);
                    Check(w.ChatEntries.Count(e=>e.Message=="hello")==1,"late own echo duplicated history confirmation");
                }
                else
                {
                    var messages=w.ChatEntries.Where(e=>e.Channel==WorldChatChannel.Global).Select(e=>e.Message).ToArray();
                    Check(messages.SequenceEqual(new[]{"Older","Hello","Hello","Live hello"}),"ordered history/live overlap or repeated messages lost");
                    Check(w.ChatEntries.Any(e=>e.Channel==WorldChatChannel.Guild && e.Message=="Guild stays"),"other channel overwritten");
                }
                if(stage==1 && variant=="merge")
                {
                    stage=2;Check(w.RequestGlobalChat(),"refresh refused");return;
                }
                Check(writes==(variant=="merge"?2:1),"duplicate/stale subscription write");
                if(variant=="close-before-send")Check(w.RequestChat(new(WorldChatChannel.Global,"Canceled draft")),"queued send refused");
                Check(w.RequestGlobalChat(false),"close refused");stage=3;
            },stop.Token,tick:w=>
            {
                if(variant=="stale" && stage==1 && !w.GlobalChatPending)
                {Check(writes==0 && !w.GlobalChatListening,"old-scene open escaped");done=true;stop.Cancel();}
                if(stage==3 && !w.CanSendGlobalChat && !w.GlobalChatListening)
                {
                    Check(writes==(variant=="merge"?3:2),"close was not written once");
                    var entries=w.ChatEntries;w.Apply(History("Late","Ignore this"));Check(ReferenceEquals(entries,w.ChatEntries),"late closed history replaced log");
                    Check(!w.RequestChat(new(WorldChatChannel.Global,"hello")),"send after close");done=true;stop.Cancel();
                    if(variant=="close-before-send")Check(w.ChatEntries.Any(e=>e.Message=="Canceled draft" && e.Delivery==WorldChatDelivery.Failed),"canceled broadcast reported sent");
                }
            });
        }
        catch(OperationCanceledException)when(done){}
        catch(IOException)when(variant=="write-failure")
        {Check(writes==1 && !world.GlobalChatListening && !world.GlobalChatPending,"failed write claimed subscription/retried");done=true;}
        Check(done,"fixture did not finish");Check(!world.GlobalChatListening && !world.GlobalChatPending,"disconnected channel stayed active");return count;
    }
}
