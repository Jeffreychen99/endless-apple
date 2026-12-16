using Endless.Apple.Protocol;
internal static class GuideChatTests
{
    private static byte[] N(int n,int w)=>EoWire.Number(n,w);
    public static async Task<int> RunAsync()
    {
        var checks=0;void Check(bool ok,string why){if(!ok)throw new Exception("Guide chat: "+why);checks++;}
        byte[] header=[2,30,..N(1,1),1,1,..N(42,2),..N(1,4),..N(21,2),1,..N(0,2),..N(0,2),..N(164,3)];
        Check(RechargedWelcome.Parse(header,1).GuideChatAllowed is null,"partial welcome never grants guide chat permission");
        foreach(var flags in new[]{0,1,7,8,63,64,65,127,128,191,192,252})
        {
            var stats=Enumerable.Repeat((byte)1,94).ToArray();stats[4]=N(flags,1)[0];
            var welcome=RechargedWelcome.Parse([..header,255,.."Preview"u8.ToArray(),255,255,..stats,255],1);
            Check(welcome.GuideChatAllowed==(flags/64>0) && welcome.BoardModerationAllowed==((flags&7)>0) && welcome.AdministrativeRank==(flags&7),"independent verified permission bits");
        }
        foreach(var text in new[]{""," ",new string('A',129),"Line\nbreak","Non-wire \u00ff","🙂"})Check(WorldChat.Validate(new(WorldChatChannel.Guide,text)) is not null,"invalid guide chat rejected without truncation");
        foreach(var mode in new[]{"allowed","ordinary","unknown","board-only","muted-queued","stale-scene","write-failure"})checks+=await Session(mode);
        foreach(var channel in new[]{WorldChatChannel.Announcement,WorldChatChannel.AdminCommand})
        foreach(var mode in new[]{"allowed","ordinary","unknown","muted-queued","stale-scene","write-failure"})checks+=await Session(mode,channel);
        return checks;
    }
    private static async Task<int> Session(string mode,WorldChatChannel channel=WorldChatChannel.Guide)
    {
        var checks=0;void Check(bool ok,string why){if(!ok)throw new Exception($"Guide chat {mode}: {why}");checks++;}
        var text=channel==WorldChatChannel.AdminCommand?"$test Preview":"Ice cave briefing";
        var allowed=mode is not ("ordinary" or "unknown" or "board-only");
        var world=new RechargedWorldState(42);using var peer=new ChatTests.Peer();using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(4));
        var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,RechargedWireVersion.Current0458);
        void Receive(byte[] body){var ids=RechargedIdentifiers.Outgoing(body[0],body[1]);body[0]=ids.Action;body[1]=ids.Family;peer.Receive(EoWire.Frame(RechargedSession.Transform(body,world.Entered?20:6,true)));}
        var actor=Enumerable.Repeat((byte)1,52).ToArray();N(42,2).CopyTo(actor,0);N(100,3).CopyTo(actor,18);N(100,3).CopyTo(actor,21);
        Receive([13,224,.."Preview"u8.ToArray(),255,..actor,255]);Receive([5,30,3,4,1,254,254,1,254,254,1,255]);
        var requested=false;var writes=0;var done=false;
        peer.Written=bytes=>
        {
            var body=RechargedSession.Transform(bytes.AsSpan(2),9,false);if(body[1]!=26)return;
            writes++;Check(body[0]==(channel==WorldChatChannel.Guide?59:channel==WorldChatChannel.Announcement?46:18) && body.AsSpan(3).SequenceEqual(System.Text.Encoding.Latin1.GetBytes(text)),"verified current raw59/26 with plain text remainder");
            if(mode=="write-failure")throw new IOException("Synthetic interrupted guide chat write");
        };
        void Finish()
        {
            if(done || !requested || world.ChatPending)return;
            Check(writes==(allowed && mode is not ("muted-queued" or "stale-scene")?1:0),"one permitted write without replay");
            Check(world.Player?.Speech is null && world.Inventory is null && world.Experience is null,"guide chat creates no world balloon or gameplay reward");
            if(allowed)Check(world.ChatEntries[0].Delivery==(mode is "muted-queued" or "stale-scene"?WorldChatDelivery.Failed:WorldChatDelivery.SentToServer),"transport completion differs from confirmed delivery");
            done=true;stop.Cancel();
        }
        try
        {
            await world.RunAsync(peer,session,new RechargedWelcome(1,21,0,0,164){SessionId=42,AdministrativeRank=allowed?2:0,GuideChatAllowed=mode=="unknown"?null:allowed,BoardModerationAllowed=mode=="board-only"},w=>
            {
                if(!requested && w.Entered && w.Player is not null)
                {
                    requested=true;Check(w.GuideChatAllowed==allowed && w.CanSendGuideChat==allowed,"only this welcome grants composition");
                    if(!allowed)
                    {
                        w.Apply([180,200,.."Moderator"u8.ToArray(),255,.."An incoming notice"u8.ToArray()]);
                        Check(!w.GuideChatAllowed && !w.RequestChat(new(channel,text)),"received Guide message cannot grant a send permission");Finish();return;
                    }
                    Check(w.RequestChat(new(channel,text)) && w.ChatPending,"permitted message queues once");
                    Check(!w.RequestChat(new(channel,channel==WorldChatChannel.AdminCommand?"$duplicate":"Duplicate")),"no second queued send");
                    if(mode=="muted-queued")w.Apply([31,200,..N(10,2),.."Moderator"u8.ToArray()]);
                    if(mode=="stale-scene")w.Apply([3,216,1]);
                    return;
                }
                Finish();
            },stop.Token,tick:_=>Finish());
        }
        catch(OperationCanceledException)when(done){}
        catch(IOException)when(mode=="write-failure")
        {Check(writes==1 && !world.ChatPending && world.ChatEntries[0].Delivery==WorldChatDelivery.Unconfirmed,"failed write remains unconfirmed without retry");done=true;}
        Check(done && !world.GuideChatAllowed && !world.CanSendGuideChat,"disconnect clears permission and composition");
        return checks;
    }
}
