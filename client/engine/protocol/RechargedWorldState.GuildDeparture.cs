using System.Text;

namespace Endless.Apple.Protocol;

public sealed partial class RechargedSession
{
    internal byte[] LeaveGuild(int ticket,string tag)=>Packet(27,WorldGuildWelcome.Family,
        [..EoWire.Number(ticket,4),..Encoding.ASCII.GetBytes(tag)]);
}

public sealed partial class RechargedWorldState
{
    private sealed record GuildDeparture(WorldCommand Visit,WorldGuildWelcome Master,string Tag);
    private GuildDeparture? departure;
    private bool departureSent;
    private long departureDeadline;
    public string? OwnGuildTag {get;private set;}
    public string? DepartureStatus {get;private set;}
    private bool DepartureReady=>worldWireVersion==RechargedWireVersion.Current0459 && OwnGuildTag is not null &&
        !GuildEditBusy && departure is null && application is null && GuildWelcome is not null && guildVisit is {} visit && GuildContext(visit) &&
        guildOpen.Command is null && !GuildRecruitmentDecisionActive && !HumanVerificationRequired;

    public bool CanLeaveGuild=>DepartureReady && OwnGuildRank is >0 and <=9;
    public bool MustTransferBeforeLeaving=>DepartureReady && OwnGuildRank==0 && !ReferenceEquals(GuildWelcome,transferredMaster);
    public bool RequestGuildDeparture(WorldGuildWelcome master,string tag)
    {
        if(!CanLeaveGuild || !ReferenceEquals(master,GuildWelcome) || tag!=OwnGuildTag)return false;
        var command=guildVisit!.Value with {Kind=CommandKind.GuildLeave};
        departure=new(command,master,tag);
        DepartureStatus="Requesting guild departure…";
        if(moves.Writer.TryWrite(command))return true;
        departure=null;DepartureStatus="The session is unavailable.";return false;
    }
    private byte[]? PrepareGuildDeparture(WorldCommand command,RechargedSession session)
    {
        if(departure is not {} request || departureSent || command!=request.Visit)return null;
        if(!GuildContext(command) || !ReferenceEquals(GuildWelcome,request.Master) || OwnGuildTag!=request.Tag || OwnGuildRank is not (>0 and <=9) || HumanVerificationRequired)
        {departure=null;DepartureStatus="The guild interaction changed. Departure canceled.";return null;}
        departureSent=true;departureDeadline=NowMilliseconds+WorldRequestTimeouts.InteractionMilliseconds;
        DepartureStatus=$"Waiting for confirmation from {request.Tag.Trim()}.";
        return session.LeaveGuild(request.Master.Ticket,request.Tag);
    }
    private bool RefuseGuildDeparture(int code)
    {
        if(!departureSent || departure is null || guildOpen.Command is not null || untaggedGuildStatusAmbiguous || code is not (1 or 14))return false;
        departure=null;departureSent=false;departureDeadline=0;
        DepartureStatus=code==1?"Guild Master is busy. Try again shortly.":"Your guild rank does not allow this action.";
        return true;
    }
    private bool ConfirmGuildDeparture()
    {
        if(worldWireVersion!=RechargedWireVersion.Current0459)return false;
        if(Player is {} actor)UpdateActorGuild(actor,"","");
        if(Paperdoll?.PlayerId==playerId)Paperdoll=Paperdoll with {Guild="",Rank="",GuildBanner=null};
        var tag=OwnGuildTag;GuildBankBalance=null;SetGuildRank(null);OwnGuildTag=null;admissionConfirmed=false;
        departure=null;departureSent=false;departureDeadline=0;
        if(tag is not null)DepartureStatus=$"You left {tag.Trim()}.";
        if(OnlinePlayers is not null)RequestOnlinePlayers();
        return true;
    }
    private bool ExpireGuildDeparture()
    {
        if(!departureSent || departureDeadline==0 || NowMilliseconds<departureDeadline)return false;
        departureDeadline=0;DepartureStatus="Guild departure is unconfirmed. Reconnect to check membership.";return true;
    }
    private void InterruptGuildDeparture()
    {
        if(departure is null || departureSent)return;
        departure=null;DepartureStatus="Guild departure canceled.";
    }
}
