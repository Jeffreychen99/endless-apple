using Endless.Apple.Protocol;

internal static class ChatModerationTests
{
    private static byte[] N(int value,int width)=>EoWire.Number(value,width);
    public static async Task<int> RunAsync()
    {
        var checks=0;void Check(bool value,string why){if(!value)throw new Exception(why);checks++;}
        var world=new RechargedWorldState(42);
        byte[] mute=[31,200,..N(10,2),.."Moderator"u8.ToArray()];
        Check(WorldChatModeration.Parse(mute) is {Muted:true,Minutes:10,Moderator:"Moderator"},"mute exact current fields");
        Check(world.Apply(mute) && world.ChatMuted && world.ChatEntries[^1].Message=="You are muted for 10 minutes by Moderator.","confirmed mute status and log");
        var log=world.ChatEntries;
        foreach(var malformed in new byte[][]{mute[..4],[31,200,0,1,65],[31,200,255,1,65],[31,200,2,254,10],[31,200,2,254,..new byte[33]],[24,200],[24,200,1,1]})
        {world.Apply(malformed);Check(world.ChatMuted && ReferenceEquals(log,world.ChatEntries),"bad moderation cannot clear mute or replace log");}
        world.Apply([9,200,.."The market is open."u8.ToArray()]);Check(world.ChatEntries[^1] is {Channel:WorldChatChannel.System,Speaker:"Announcement",Message:"The market is open."},"plain announcement identity");
        world.Apply([24,200,1]);Check(!world.ChatMuted && world.ChatStatus=="You are no longer muted.","explicit release");
        world.Apply([31,200,..N(0,2),.."Moderator"u8.ToArray()]);Check(world.ChatMuted,"zero duration notification is not a fabricated release");
        foreach(var channel in new[]{WorldChatChannel.Local,WorldChatChannel.Whisper,WorldChatChannel.Guild,WorldChatChannel.Global})checks+=await Session(channel);
        checks+=await SelfMute();
        return checks;
    }

    private static async Task<int> SelfMute()
    {
        var checks=0;
        void Check(bool condition,string message){if(!condition)throw new Exception(message);checks++;}
        Check(WorldChat.DesktopSubmission("#MUTE",WorldChatChannel.Whisper,null,"Visitor") is {Channel:WorldChatChannel.Local,Recipient:null}
            && WorldChat.DesktopLocalCommand("#mute extra") is null,"self-mute is an exact local command from any tab");
        var world=new RechargedWorldState(42);
        using var peer=new ChatTests.Peer();using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(4));
        var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,RechargedWireVersion.Current0459);
        void Receive(byte[] packet)
        {
            var ids=RechargedIdentifiers0459.Outgoing(packet[0],packet[1]);
            packet[0]=ids.Action;packet[1]=ids.Family;
            peer.Receive(EoWire.Frame(RechargedSession.Transform(packet,world.Entered?20:6,true)));
        }
        var actor=Enumerable.Repeat((byte)1,52).ToArray();N(42,2).CopyTo(actor,0);N(100,3).CopyTo(actor,18);
        Receive([13,224,.."Preview"u8.ToArray(),255,..actor,255]);Receive([5,30,3,4,1,254,254,1,254,254,1,255]);
        var started=false;var done=false;var sends=0;
        peer.Written=frame=>
        {
            var packet=RechargedSession.Transform(frame.AsSpan(2),9,false);
            if(packet[1]==28)sends++;
        };
        void Update(RechargedWorldState state)
        {
            if(!state.Entered || state.Player is null)return;
            if(!started)
            {
                started=true;
                Check(state.RequestChat(new(WorldChatChannel.Local,"Queued")) && state.ToggleDesktopChatMute() && state.ChatSelfMuted,
                    "self-mute cancels a queued message");
                Check(!state.RequestChat(new(WorldChatChannel.Local,"Blocked")) && !state.ChatMuted && sends==0,
                    "self-mute blocks messages locally without changing server moderation");
                state.Apply([31,200,..N(10,2),.."Moderator"u8.ToArray()]);
                Check(state.ToggleDesktopChatMute() && !state.ChatSelfMuted && state.ChatMuted &&
                    !state.RequestChat(new(WorldChatChannel.Local,"Still blocked")),"local unmute cannot override the server");
                state.Apply([24,200,1]);
                Check(state.RequestChat(new(WorldChatChannel.Local,"Allowed")),"explicit send after both mutes are lifted");
                return;
            }
            if(state.ChatPending)return;
            Check(sends==1 && state.ChatEntries[0].Delivery==WorldChatDelivery.Failed &&
                state.ChatEntries[^1].Delivery==WorldChatDelivery.SentToServer,"only the new unmuted message was sent");
            done=true;stop.Cancel();
        }
        try{await world.RunAsync(peer,session,new RechargedWelcome(1,21,0,0,164){SessionId=42},Update,stop.Token);}
        catch(OperationCanceledException)when(done){}
        Check(done,"self-mute fixture completed");
        return checks;
    }

    private static async Task<int> Session(WorldChatChannel channel)
    {
        var checks=0;void Check(bool value,string why){if(!value)throw new Exception($"Moderation {channel}: {why}");checks++;}
        var world=new RechargedWorldState(42);using var peer=new ChatTests.Peer();using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(4));
        var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,RechargedWireVersion.Current0458);
        void Receive(byte[] packet){var ids=RechargedIdentifiers.Outgoing(packet[0],packet[1]);packet[0]=ids.Action;packet[1]=ids.Family;peer.Receive(EoWire.Frame(RechargedSession.Transform(packet,world.Entered?20:6,true)));}
        var actor=Enumerable.Repeat((byte)1,52).ToArray();N(42,2).CopyTo(actor,0);N(100,3).CopyTo(actor,18);N(100,3).CopyTo(actor,21);
        Receive([13,224,.."Preview"u8.ToArray(),255,..actor,255]);Receive([5,30,3,4,1,254,254,1,254,254,1,255]);
        var stage=0;var sent=0;var done=false;
        peer.Written=data=>
        {
            var body=RechargedSession.Transform(data.AsSpan(2),9,false);
            if(body[1]==25){Receive([38,200]);return;}
            if(body[1]==26){sent++;Check(!world.ChatMuted && stage==2,"mute did not cancel queued send");}
        };
        void Tick()
        {
            if(stage!=1)return;
            Check(sent==0 && world.ChatEntries.First().Delivery==WorldChatDelivery.Failed,"unsent message canceled without delivery claim");
            world.Apply([24,200,1]);stage=2;
            Check(world.CanSendChat && world.RequestChat(new(channel,"After release","Visitor")),"explicit new send after release");
        }
        try
        {
            await world.RunAsync(peer,session,new RechargedWelcome(1,21,0,0,164){SessionId=42},w=>
            {
                if(!w.Entered || w.Player is null)return;
                if(channel==WorldChatChannel.Global && !w.GlobalChatListening){if(!w.GlobalChatPending)w.RequestGlobalChat();return;}
                if(stage==0)
                {
                    Check(w.RequestChat(new(channel,"Before mute","Visitor")),"initial queue");stage=1;
                    w.Apply([31,200,..N(10,2),.."Moderator"u8.ToArray()]);
                    Check(w.ChatMuted && !w.ChatPending && !w.CanSendChat && !w.RequestChat(new(channel,"Blocked","Visitor")),"all composer channels honor confirmed mute");return;
                }
                if(stage==1){Tick();return;}
                if(stage==2 && !w.ChatPending)
                {Check(sent==1 && w.ChatEntries.Last().Delivery==WorldChatDelivery.SentToServer,"one new user send and no replay");done=true;stop.Cancel();}
            },stop.Token);
        }
        catch(OperationCanceledException)when(done){}
        Check(done,"moderation fixture completed");return checks;
    }
}
