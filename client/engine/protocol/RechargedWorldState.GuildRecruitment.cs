using System.Text;

namespace Endless.Apple.Protocol;

public sealed partial class RechargedSession
{
    internal byte[] GuildMemberRequest(int ticket,string member)=>Packet(30,WorldGuildWelcome.Family,
        [..EoWire.Number(ticket,4),..Encoding.ASCII.GetBytes(member)]);
}

public sealed partial class RechargedWorldState
{
    private sealed record GuildApplication(WorldCommand Visit,WorldGuildInformation Profile,int Ticket,string Recruiter);
    private GuildApplication? application;
    private bool applicationSent,admissionConfirmed;
    private long applicationDeadline;
    public string? GuildApplicationStatus {get;private set;}
    public bool CanApplyToGuild=>registration is null && OwnGuildTag is null && !GuildRecruitmentDecisionActive && !admissionConfirmed && application is null && GuildInformation?.Members is not null && GuildWelcome is not null &&
        guildVisit is {} visit && GuildContext(visit) && guildOpen.Command is null && !discardMemberReply &&
        !untaggedGuildStatusAmbiguous && !HumanVerificationRequired;

    public static bool ValidRecruiterName(string name)=>name.Length is >=4 and <=14 && WorldChat.ValidPlayerName(name);

    public bool RequestGuildRecruitment(WorldGuildInformation profile,string recruiter)
    {
        recruiter=recruiter.Trim();
        if(!CanApplyToGuild || !ReferenceEquals(profile,GuildInformation) || !ValidRecruiterName(recruiter) || string.Equals(recruiter,Player?.Name,StringComparison.OrdinalIgnoreCase))return false;
        var command=guildVisit!.Value with {Kind=CommandKind.GuildApply};
        application=new(command,profile,GuildWelcome!.Ticket,recruiter);
        GuildApplicationStatus=$"Requesting recruitment to {profile.Name}…";
        if(moves.Writer.TryWrite(command))return true;
        application=null;GuildApplicationStatus="The session is unavailable.";return false;
    }

    private async Task DispatchGuildApplication(WorldCommand command,Stream stream,RechargedSession session,CancellationToken token)
    {
        if(application is not {} request || request.Visit!=command || applicationSent)return;
        if(!GuildContext(command) || GuildWelcome?.Ticket!=request.Ticket || !ReferenceEquals(GuildInformation,request.Profile) || HumanVerificationRequired)
        {application=null;GuildApplicationStatus="Guild interaction changed. Request canceled.";return;}
        applicationSent=true;
        await stream.WriteAsync(session.GuildMemberRequest(request.Ticket,request.Recruiter),token);
        applicationDeadline=NowMilliseconds+WorldRequestTimeouts.InteractionMilliseconds;
        GuildApplicationStatus=$"Request sent to {request.Recruiter}. Awaiting guild acceptance.";
    }

    private bool AcceptRecruitmentStatus(int code,ReadOnlySpan<byte> body)
    {
        if(!applicationSent || application is null)return false;
        var status=code switch
        {
            1=>"The Guild Master is busy.",3=>"You are already in a guild.",
            9=>"Recruiter not found.",10=>"The recruiter must be in the same room.",
            11=>"That player is not a member of the chosen guild.",12=>"That player cannot recruit members.",
            15=>"The guild has insufficient funds to recruit a member.",_=>RecruitmentRefusal(code,body)
        };
        if(status is null)return false;
        application=null;applicationSent=false;applicationDeadline=0;GuildApplicationStatus=status;return true;
    }

    private bool ExpireGuildApplication(long now)
    {
        if(!applicationSent || applicationDeadline==0 || now<applicationDeadline)return false;
        applicationDeadline=0;
        GuildApplicationStatus="Guild application is unconfirmed. Wait for the recruiter or reconnect to check membership.";
        return true;
    }

    private static string? RecruitmentRefusal(int code,ReadOnlySpan<byte> body)
    {
        if(code==23 && body.IsEmpty)return "The guild could not accept the application. Check with the recruiter.";
        if(code!=24 || body.Length!=2)return null;
        try
        {
            var capacity=EoWire.Number(body);
            return capacity>0?$"The guild has reached its capacity of {capacity} members.":null;
        }
        catch(InvalidDataException){return null;}
    }

    private bool ReceiveActorGuild(ReadOnlySpan<byte> payload)
    {
        if(worldWireVersion!=RechargedWireVersion.Current0459 || !Entered || TransitionPending)return false;
        try
        {
            var idField=WorldGuildInformation.NextField(ref payload,true);
            if(idField.Length!=2)return false;
            int id=EoWire.Number(idField);
            if(!actors.TryGetValue(id,out var actor))return false;
            var tagField=WorldGuildInformation.NextField(ref payload,true);
            if(tagField.Length>3)return false;
            var tag=Encoding.Latin1.GetString(tagField).TrimEnd(' ');
            var name=WorldGuildInformation.ReadText(WorldGuildInformation.NextField(ref payload,false));
            if(!payload.IsEmpty || name.Length>24 || (tag.Length==0?name.Length!=0:!WorldGuildInformation.ValidTag(tag) || name.Length==0))return false;
            return UpdateActorGuild(actor,tag,name);
        }
        catch(InvalidDataException){return false;}
    }
    private bool UpdateActorGuild(WorldActor actor,string tag,string name)
    {
        var updatedRoster=OnlinePlayers?.WithGuildTag(actor.Name,tag);
        bool rosterChanged=!ReferenceEquals(updatedRoster,OnlinePlayers);
        OnlinePlayers=updatedRoster;
        bool changed=actor.GuildTag!=tag || actor.GuildName!=name;
        if(changed)actors[actor.Id]=actor with {GuildTag=tag,GuildName=name};
        if(Paperdoll is {} sheet && sheet.PlayerId==actor.Id && string.Equals(sheet.Name,actor.Name,StringComparison.OrdinalIgnoreCase) &&
            (changed || sheet.Guild!=name || (name.Length==0 && sheet.Rank.Length!=0)))
        {
            Paperdoll=sheet with {Guild=name,Rank="",GuildBanner=null};changed=true;
        }
        return changed || rosterChanged;
    }

    private bool AcceptGuildAdmission(ReadOnlySpan<byte> payload,bool formation)
    {
        if(worldWireVersion!=RechargedWireVersion.Current0459 || payload.Length<3)return false;
        try
        {
            var data=payload;
            var prefix=WorldGuildInformation.NextField(ref data,true);
            if(prefix.Length!=2)return false;
            var founderId=EoWire.Number(prefix);
            var tagField=WorldGuildInformation.NextField(ref data,true);
            if(tagField.Length is <1 or >3)return false;
            string wireTag=Encoding.Latin1.GetString(tagField);
            var tag=wireTag.TrimEnd(' ');
            var name=WorldGuildInformation.ReadText(WorldGuildInformation.NextField(ref data,true));
            bool founder=formation && founderId==playerId;
            if(formation && founderId==0)return false;
            var title=!formation || founder?WorldGuildInformation.ReadText(WorldGuildInformation.NextField(ref data,founder)):"";
            int? balance=founder?EoWire.Number(WorldGuildInformation.NextField(ref data,false)):null;
            if(!WorldGuildInformation.ValidTag(tag) || name.Length==0)return false;
            if(!formation && application is {} request && (!applicationSent || !string.Equals(tag,request.Profile.Tag,StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(name,request.Profile.Name,StringComparison.OrdinalIgnoreCase)))return false;
            if(balance is int eons && Inventory is {} inventory && !InventoryUnsupported)
                Inventory=inventory.WithEons(eons);
            if(!string.Equals(OwnGuildTag,wireTag,StringComparison.OrdinalIgnoreCase)){GuildBankBalance=null;SetGuildRank(null);}
            if(Player is {} actor)UpdateActorGuild(actor,tag,name);
            if(Paperdoll?.PlayerId==playerId)Paperdoll=Paperdoll with {Guild=name,Rank=title,GuildBanner=null};
            registration=null;OwnGuildTag=wireTag;DepartureStatus=null;admissionConfirmed=true;
            GuildApplicationStatus=founder?$"Founded {name} [{tag}].":$"Accepted into {name} [{tag}].";application=null;applicationSent=false;applicationDeadline=0;
            ResolveInvitationOnAdmission();
            if(OnlinePlayers is not null)RequestOnlinePlayers();
            return true;
        }
        catch(InvalidDataException){return false;}
    }
}
