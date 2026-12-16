using Endless.Apple.Protocol;

internal static class DesktopSocialTests
{
    internal static async Task<int> RunAsync()
    {
        int checks=0;
        void Check(bool ok,string label){if(!ok)throw new Exception(label);checks++;}
        var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,RechargedWireVersion.Current0459);
        var clock=new ManualTimeProvider();var world=new RechargedWorldState(42,timeProvider:clock);
        session.Decode(RechargedSession.Transform([231,48,.."Alice;alice;Bob12"u8.ToArray()],6,true));
        Check(session.SocialDirectory.Friends is ["Alice","Bob12"] && session.SocialDirectory.Ignored is null,"friends snapshot before world entry");
        session.Decode(RechargedSession.Transform([232,48],6,true));
        Check(session.SocialDirectory.Ignored?.Count==0,"empty server ignore list");
        Check(WorldChat.Validate(new(WorldChatChannel.Whisper,"hello","Bob12")) is null &&
            WorldChat.Validate(new(WorldChatChannel.Whisper,"hello","Vult-r")) is null &&
            WorldChat.Validate(new(WorldChatChannel.Whisper,"hello","Bob123")) is not null,"official numbered whisper names");
        Check(WorldChat.DesktopSubmission("#ENGINE",WorldChatChannel.Global,null,null) is {Channel:WorldChatChannel.Local,Message:"#ENGINE"} &&
            WorldChat.DesktopSubmission("!Bob12 #engine",WorldChatChannel.Local,null,null) is {Channel:WorldChatChannel.Whisper,Message:"#engine"},"typed engine command stays local; explicitly addressed text stays private");
        Check(WorldChat.DesktopSubmission("#UsAgE",WorldChatChannel.Party,null,null).Channel==WorldChatChannel.Local &&
            WorldChat.DesktopSubmission("#item Dagger",WorldChatChannel.Global,null,null).Channel==WorldChatChannel.Local &&
            WorldChat.DesktopLocalCommand("#usage extra")==null,"local commands take only supported arguments");
        Check(WorldChat.DesktopSubmission("~#locker",WorldChatChannel.Local,null,null) is {Channel:WorldChatChannel.Global,Message:"#locker"} &&
            WorldChat.DesktopSubmission("!Bob12 #bank",WorldChatChannel.Local,null,null) is {Channel:WorldChatChannel.Whisper,Message:"#bank"},"explicit chat prefix wins");
        Check(WorldChat.DesktopSubmission("#PING",WorldChatChannel.Global,null,null).Channel==WorldChatChannel.Local &&
            WorldChat.DesktopSubmission("!Bob12 #ping",WorldChatChannel.Local,null,null).Channel==WorldChatChannel.Whisper,"ping routing");
        var direct=WorldChat.DesktopSubmission("!Bob12 hello there",WorldChatChannel.Local,null,null);
        Check(direct is {Channel:WorldChatChannel.Whisper,Recipient:"Bob12",Message:"hello there"},"explicit whisper from Local");
        var reply=WorldChat.DesktopSubmission("!meet me at the bank",WorldChatChannel.Whisper,null,"Alice");
        Check(reply is {Recipient:"Alice",Message:"meet me at the bank"},"all words belong to the active named conversation");
        Check(WorldChat.Validate(WorldChat.DesktopSubmission("!hello",WorldChatChannel.Local,null,null)) is not null,"no implicit recipient outside a conversation");
        Check(WorldChat.DesktopSubmission("&hello",WorldChatChannel.Whisper,null,"Alice").Channel==WorldChatChannel.Guild,"guild prefix remains explicit");
        Check(WorldChat.WhisperPartner(new(1,WorldChatChannel.Whisper,"Self","Hi",WorldChatDelivery.SentToServer,"Alice"))=="Alice" &&
            WorldChat.WhisperPartner(new(2,WorldChatChannel.Whisper,"Alice","Hi"))=="Alice","both directions belong to one named tab");
        using var peer=new SyntheticPeerStream();
        using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var actor=Enumerable.Repeat((byte)1,52).ToArray();EoWire.Number(42,2).CopyTo(actor,0);EoWire.Number(100,3).CopyTo(actor,18);EoWire.Number(100,3).CopyTo(actor,21);
        void Send(byte[] p)=>peer.Receive(EoWire.Frame(RechargedSession.Transform(p,world.Entered?20:6,true)));
        void Seed(byte a,byte f,byte[] payload){var id=RechargedIdentifiers0459.Outgoing(a,f);Send([id.Action,id.Family,..payload]);}
        Seed(13,224,[.."Preview"u8.ToArray(),255,..actor,255]);
        Seed(5,30,[3,4,1,254,254,1,254,254,1,255]);
        int stage=0,edits=0;
        peer.Written=frame=>
        {
            var packet=RechargedSession.Transform(frame.AsSpan(2),9,false);
            if(packet[0]==231 && packet[1]==3)
            {
                Check(packet.AsSpan(3).SequenceEqual(new byte[]{3}),"official #ping two encoded as a char");
                if(stage==5){clock.AdvanceTo(60047);Send([232,3]);}
                else if(stage==6)clock.AdvanceTo(72000);
                else throw new Exception("unexpected probe");
                return;
            }
            if(packet[0]==232 && packet[1]==3)
            {
                Check(stage is 10 or 11 && packet.AsSpan(3).SequenceEqual(EoWire.Number(stage==10?1:37,2)),"status probe carries two-byte previous latency");
                if(stage==10){clock.AdvanceTo(72037);Send([233,3]);}
                else clock.AdvanceTo(76500);
                return;
            }
            if(packet[1]!=48)return;
            if(packet[0]==35)
            {
                Check(stage==8 && packet.AsSpan(3).SequenceEqual(new byte[]{2}),"explicit clear account-wide serializer");
                Send([231,48]);return;
            }
            edits++;
            Check(packet[0]==(edits==2?22:14) && packet[3]==(edits==1?2:1),"Windows social selector and action");
            Check(packet.AsSpan(4).SequenceEqual(edits==1?"Visitor"u8:edits==2?"Alice"u8:"Later"u8),"plain character name, no terminator");
            if(edits==1)
            {
                Check(world.SocialDirectory.Ignored?.Count==0,"unconfirmed add did not change snapshot");
                Send([232,48,.."Visitor;"u8.ToArray()]);
            }
            else if(edits==2)
            {
                Send([40,28,.."vIsItOr"u8.ToArray(),255,.."blocked whisper"u8.ToArray()]);
                Send([46,28,.."Visitor"u8.ToArray(),255,.."blocked global"u8.ToArray()]);
                Send([40,28,.."Friend"u8.ToArray(),255,.."visible whisper"u8.ToArray()]);
                Send([231,48,.."Bob12;"u8.ToArray()]);
            }
            else clock.AdvanceTo(16000);
        };
        void Update(RechargedWorldState s)
        {
            if(stage==8 && s.SocialEditPending && s.SocialDirectory.Friends is {Count:0})
            {stage=9;Check(s.SocialDirectory.Ignored is ["Visitor"] && !s.RequestClearContacts(),"one refreshed list cannot confirm or replay clear");Send([232,48]);return;}
            if(!s.Entered || s.SocialEditPending)return;
            if(stage==0)
            {
                Check(s.PlayTimeMinutes==125,"server play-time baseline");
                stage++;Check(!s.RequestSocialEdit(SocialListKind.Friends,"ALICE",true),"duplicate friend rejected");
                Check(s.RequestSocialEdit(SocialListKind.Ignored,"Visitor",true) && !s.RequestSocialEdit(SocialListKind.Ignored,"Visitor",true),"single outstanding edit");
            }
            else if(stage==1)
            {
                stage++;Check(s.SocialDirectory.Ignored is ["Visitor"] && s.RequestSocialEdit(SocialListKind.Friends,"Alice",false),"ignore confirmed before friend removal");
            }
            else if(stage==2)
            {
                Check(edits==2 && s.SocialDirectory.Friends is ["Bob12"],"friend removal confirmed");
                Check(s.ChatEntries.Any(e=>e.Message=="visible whisper") && !s.ChatEntries.Any(e=>e.Message.StartsWith("blocked")),"ignored senders filtered before chat and ordinary messages preserved");
                stage=3;Check(s.RequestSocialEdit(SocialListKind.Friends,"Later",true),"new edit");
            }
            else if(stage==3)
            {
                Check(!s.RequestSocialEdit(SocialListKind.Friends,"Later",true),"cannot replay timed-out edit on stale snapshot");
                stage=4;Send([231,48,.."Bob12;Later"u8.ToArray()]);
            }
            else if(stage==4 && s.SocialDirectory.Friends is ["Bob12","Later"])
            {
                Check(s.SocialStatus=="Added Later." && edits==3,"late confirmation handled without replay");clock.AdvanceTo(59999);Check(s.PlayTimeMinutes==125,"partial minute excluded");clock.AdvanceTo(60000);Check(s.PlayTimeMinutes==126,"elapsed minute included");stage=5;Check(s.RequestDesktopPing()=="Pinging server…" && s.RequestDesktopPing()=="Ping already in progress.","single in-flight request");
            }
            else if(stage==5 && s.PingRevision==1)
            {
                Check(s.PingNotice=="Ping: 47 ms" && s.LastDesktopPingMilliseconds==47,"round trip measured from actual send");
                stage=6;Check(s.RequestDesktopPing()=="Pinging server…","second probe after first reply");
            }
            else if(stage==6 && s.PingRevision==2)
            {
                Check(s.RequestDesktopPing()=="The previous ping has no reply yet.","uncorrelated late reply cannot measure a newer probe");
                stage=7;Send([232,3]);
            }
            else if(stage==7 && s.PingRevision==3)
            {
                Check(s.PingNotice=="Ping: 11953 ms" && s.LastDesktopPingMilliseconds==11953,"late reply resolved original probe");stage=8;Check(s.RequestClearContacts() && !s.RequestSocialEdit(SocialListKind.Ignored,"Another",true),"explicit clear serializes contact edits");
            }
            else if(stage==9)
            {
                stage=10;Check(s.SocialStatus=="Both contact lists cleared." && s.SocialDirectory.Ignored is {Count:0},"clear completes on both fresh snapshots");
                Check(s.RequestDesktopStatusPing() && !s.RequestDesktopStatusPing(),"single quiet status probe in flight");
            }
            else if(stage==10 && s.DesktopStatusLatency==37)
            {
                Check(s.PingRevision==3 && !s.RequestDesktopStatusPing(),"status probe does not emit chat and respects the interval");
                stage=11;clock.AdvanceTo(74000);Check(s.RequestDesktopStatusPing(),"quiet status probe re-arms at two seconds");
            }
            else if(stage==11 && s.DesktopStatusLatency==2500)
            {
                Check(!s.RequestDesktopStatusPing(),"unidentified late reply reserves its original status probe");
                stage=12;Send([233,3,254]);
            }
            else if(stage==12 && s.DesktopStatusLatency==2500 && s.RequestDesktopStatusPing())
            {
                byte[] Drop(int id,int owner)=>[17,100,..EoWire.Number(12,2),1,1,1,1,1,1,1,1,..EoWire.Number(id,2),2,254,254,2,2,..EoWire.Number(owner,2)];
                var chatBefore=s.ChatEntries.Count;
                s.QuestItemName=id=>id==12?"Fixture ore":null;
                s.DropNotices=GroundDropNotices.Own;
                s.Apply(Drop(50,43));
                Check(s.ChatEntries.Count==chatBefore && s.GroundItems.Any(item=>item.Id==50),"other drop filtering affects chat only");
                s.Apply(Drop(51,42));
                Check(s.ChatEntries.Last() is {Channel:WorldChatChannel.System,Message:"Dropped 1 Fixture ore for Preview"},"own drop reports exact amount and owner");
                s.Apply(Drop(51,42));
                Check(s.ChatEntries.Count==chatBefore+1,"repeated ground update does not duplicate notice");
                s.DropNotices=GroundDropNotices.All;
                s.Apply(Drop(52,43));s.Apply([..Drop(53,42),1]);
                Check(s.ChatEntries[^2].Message=="Dropped 1 Fixture ore" && s.ChatEntries[^1].Message=="Dropped 1 Fixture ore by Preview","all drops and explicit player attribution");
                s.Apply([..Drop(54,42)[..^2],0,1]);
                Check(s.ChatEntries.Count==chatBefore+3 && s.GroundItemIssue is null && s.GroundItems.Any(item=>item.Id==54),"malformed owner suppresses chat without invalidating the drop");
                stage=13;stop.Cancel();
            }
        }
        try{await world.RunAsync(peer,session,new RechargedWelcome(1,21,0,0,164){SessionId=42,UsageMinutes=125},Update,stop.Token,tick:Update);}
        catch(OperationCanceledException)when(stage==13){}
        Check(stage==13 && world.PlayTimeMinutes is null,"social fixture completed and play time cleared");
        return checks;
    }
}
