using Endless.Apple.Protocol;
namespace Endless.Apple.iOS;

/// <summary>Party, emote and chat input for one HUD/session; authoritative state owns their lifetimes.</summary>
internal static class WorldSocialBindings
{
    internal static void UpdateChat(RechargedWorldState state,GameHudView hud)=>
        hud.UpdateChat(state.ChatEntries,state.ChatRevision,state.CanSendChat,state.ChatStatus,state.CanSendGlobalChat,state.GlobalChatStatus,state.CanSendPartyChat,state.PartyChatStatus);

    internal static void Bind(RechargedWorldState state,GameHudView hud,Action stopIntent,Action updateActions)
    {
        hud.EmoteRequested+=kind=>
        {
            stopIntent();
            if(!state.RequestEmote(kind))hud.UpdateWorldMessage("Wait until the current action finishes.");
        };
        hud.PartyInvitationAccepted+=choice=>
        {
            if(!state.AcceptPartyInvitation(choice))hud.UpdateWorldMessage("Party invitation changed. Ask for a new invitation.");
            updateActions();
        };
        hud.PartyInvitationDismissed+=state.DismissPartyInvitation;
        hud.CanRequestPlayerParty=state.CanRequestParty;
        hud.ChoosePlayerPartyRequest=state.ChoosePartyRequest;
        hud.CanLeavePlayerParty=state.CanLeaveParty;
        hud.PlayerPartyRequested+=choice=>
        {
            if(!state.RequestParty(choice))hud.UpdateWorldMessage("Party changed. Choose the action again.");
            updateActions();
        };
        hud.PartyLeaveRequested+=value=>
        {
            if(!state.RequestLeaveParty(value))hud.UpdateWorldMessage("Party changed. Choose the action again.");
            updateActions();
        };
        hud.CanRemovePlayerPartyMember=state.CanRemovePartyMember;
        hud.PartyMemberRemoveRequested+=(group,member)=>
        {
            if(!state.RequestRemovePartyMember(group,member))hud.UpdateWorldMessage("Party changed. Choose the action again.");
            updateActions();
        };
        hud.OnlinePlayersRequested+=()=>
        {
            state.RequestOnlinePlayers();
            hud.UpdateOnlinePlayers(state.OnlinePlayers,state.OnlinePlayersPending,state.OnlinePlayersStatus);
        };
        hud.BindMarket(state);
#if !MACCATALYST
        hud.BindPhoneCore(state);
#endif
#if MACCATALYST
        state.EnableGuildRecruiterPrompts=true;hud.BindDesktopSocial(state);
        hud.ChannelsRequested=state.OpenChannels;
        state.TrafficMeter=new();hud.BindDesktopTraffic(state.TrafficMeter);
#endif
        hud.WorldRefreshRequested=state.RequestWorldRefresh;
        hud.WorldRefreshCooldownRemaining=()=>state.WorldRefreshCooldownRemainingMilliseconds;
        hud.ItemLookupRequested=state.RequestItemLookup;
        hud.RangeRequested=()=>Endless.Apple.World.WorldLookupText.Range(state,hud.LookupItems,hud.LookupNpcs,hud.LookupSkills);
        hud.ChatEditingStarted+=stopIntent;
        hud.ChatSendRequested=value=>
        {
            if(hud.HandleLookupCommand(value))return true;
            var accepted=state.RequestChat(value);
            UpdateChat(state,hud);
            return accepted;
        };
        hud.GlobalChatRequested=open=>
        {
            var accepted=state.RequestGlobalChat(open);
            UpdateChat(state,hud);
            return accepted;
        };
    }
}
