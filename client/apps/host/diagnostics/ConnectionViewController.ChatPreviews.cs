#if DEBUG
using Foundation;
using Endless.Apple.Protocol;

namespace Endless.Apple.iOS;
public sealed partial class ConnectionViewController
{
    private static void ConfigureChatPreview(GameHudView hud,Action<string>? localSpeech=null)
    {
        var entries=new List<WorldChatEntry>
        {
            new(1,WorldChatChannel.Local,"Visitor","Hello! Welcome to Aeven."),
            new(2,WorldChatChannel.Local,"Preview","Good to see you.",WorldChatDelivery.SentToServer),
            new(3,WorldChatChannel.Whisper,"Visitor","Meet me at the bank?"),
            new(4,WorldChatChannel.Guild,"Guildmate","Anyone going to Snowlandia?"),
            new(5,WorldChatChannel.System,"Server","Offline chat preview.")
        };
        var party=NSProcessInfo.ProcessInfo.Arguments.Contains("--party-chat-preview");
        if(party)entries.Add(new(6,WorldChatChannel.Party,"Partyfriend","Ready for the northern road?"));
        var version=1;long nextId=party?6:5;var global=false;string? globalStatus=null;
        if(NSProcessInfo.ProcessInfo.Arguments.Contains("--server-chat-preview"))
        {
            var state=new RechargedWorldState(42);
            state.Apply([180,200,.."Guide"u8.ToArray(),255,.."The market will close shortly."u8.ToArray()]);
            state.Apply([12,200,.."Moderator"u8.ToArray(),255,.."Please keep the entrance clear."u8.ToArray(),255]);
            state.Apply([56,200,.."World maintenance has finished."u8.ToArray()]);
            entries.Clear();entries.AddRange(state.ChatEntries);nextId=state.ChatEntries.Last().Id;
        }

        var muted=NSProcessInfo.ProcessInfo.Arguments.Contains("--chat-moderation-preview");
        var guideChat=NSProcessInfo.ProcessInfo.Arguments.Contains("--guide-chat-preview");
        string? moderation=null;
        if(muted)
        {
            moderation=WorldChatModeration.Parse([31,200,..EoWire.Number(10,2),.."Moderator"u8.ToArray()]).Message;
            entries.Add(new(++nextId,WorldChatChannel.System,"Announcement","The market is open."));
            entries.Add(new(++nextId,WorldChatChannel.System,"Server",moderation));
        }
        void Refresh(string? status=null)
        {hud.UpdateChat(entries.ToArray(),version,!muted,status??moderation,global,globalStatus,party && !muted,muted?moderation:party?null:"Join a party to chat here.");hud.UpdateGuideChatAccess(guideChat,guideChat && !muted);if(NSProcessInfo.ProcessInfo.Arguments.Contains("--admin-chat-preview"))hud.UpdateAnnouncementAccess(true,!muted,true);}
        if(muted)NSTimer.CreateScheduledTimer(TimeSpan.FromSeconds(35),_=>
        {muted=false;moderation=WorldChatModeration.Parse([24,200,1]).Message;entries.Add(new(++nextId,WorldChatChannel.System,"Server",moderation));version++;Refresh();});
        hud.GlobalChatRequested=open=>
        {
            global=open;globalStatus=open?"Loading recent messages…":null;Refresh();
            if(open)NSTimer.CreateScheduledTimer(TimeSpan.FromSeconds(.5),_=>
            {
                if(!global)return;
                if(NSProcessInfo.ProcessInfo.Arguments.Contains("--global-chat-failure-preview"))
                {globalStatus="Recent messages unavailable. Reopen Global to retry.";Refresh();return;}
                entries.RemoveAll(e=>e.Channel==WorldChatChannel.Global && e.Delivery==WorldChatDelivery.Received);
                if(NSProcessInfo.ProcessInfo.Arguments.Contains("--global-chat-empty-preview"))
                {globalStatus="No recent global messages.";version++;Refresh();return;}
                entries.Add(new(++nextId,WorldChatChannel.Global,"Traveler","Anyone exploring the ice caves?"));
                entries.Add(new(++nextId,WorldChatChannel.Global,"Visitor","Meet by the airship."));version++;
                globalStatus=null;Refresh();
            });return true;
        };
        hud.ChatSendRequested=value=>
        {
            if(NSProcessInfo.ProcessInfo.Arguments.Contains("--lookup-preview") && hud.HandleLookupCommand(value))return true;
            if(WorldChat.Validate(value) is {} issue){Refresh(issue);return false;}
            var id=++nextId;entries.Add(new(id,value.Channel,"Preview",value.Message,WorldChatDelivery.Sending,value.Recipient));version++;Refresh("Sending…");
            NSTimer.CreateScheduledTimer(TimeSpan.FromSeconds(.4),_=>
            {
                var index=entries.FindIndex(e=>e.Id==id);var missing=value.Channel==WorldChatChannel.Whisper && value.Recipient=="Missing";
                entries[index]=entries[index] with {Delivery=WorldChatDelivery.SentToServer};
                if(value.Channel==WorldChatChannel.Local)localSpeech?.Invoke(value.Message);
                if(missing)entries.Add(new(++nextId,WorldChatChannel.System,"Server","Missing was not found."));version++;
                Refresh(missing?"Missing was not found.":"Sent to server.");
            });return true;
        };
#if MACCATALYST
        if(NSProcessInfo.ProcessInfo.Arguments.Contains("--whisper-tab-preview"))
        {
            entries.Add(new(++nextId,WorldChatChannel.Whisper,"Preview","Meet you there.",WorldChatDelivery.SentToServer,"Visitor"));
            entries.Add(new(++nextId,WorldChatChannel.Whisper,"Scout","See you at the docks."));version++;
        }
#endif
        Refresh();hud.ShowChat();
#if MACCATALYST
        if(NSProcessInfo.ProcessInfo.Arguments.Contains("--whisper-tab-preview"))hud.PreviewWhisperTab("Visitor");
#endif
    }
}
#endif
