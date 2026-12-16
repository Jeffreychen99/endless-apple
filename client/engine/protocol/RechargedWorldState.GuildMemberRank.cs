using System.Text;

namespace Endless.Apple.Protocol;

public sealed partial class RechargedSession
{
    internal byte[] AssignGuildRank(int ticket,string member,int rank)=>Packet(180,WorldGuildWelcome.Family,
        [..EoWire.Number(ticket,4),..EoWire.Number(rank,1),..Encoding.ASCII.GetBytes(member)]);
}

public sealed partial class RechargedWorldState
{
    private sealed record RankAssignment(WorldGuildInformation Profile,int Ticket,string Name,int Rank);
    private RankAssignment? memberRank;
    public int? OwnGuildRank {get;private set;}
    public string? OwnGuildRankTitle {get;private set;}
    private void SetGuildRank(int? rank,string? title=null)
    {
        OwnGuildRank=rank;OwnGuildRankTitle=title;
    }
    private bool ReceivePersonalGuildRank(ReadOnlySpan<byte> data)
    {
        if(worldWireVersion!=RechargedWireVersion.Current0459 || OwnGuildTag is null || data.IsEmpty)return false;
        try
        {
            var rank=EoWire.Number(data[..1]);
            var title=Encoding.Latin1.GetString(data[1..]);
            if(rank>9 || !ValidRankTitle(title) || rank==OwnGuildRank && title==OwnGuildRankTitle)return false;
            SetGuildRank(rank,title);
            if(Paperdoll?.PlayerId==playerId)Paperdoll=Paperdoll with {Rank=title};
            return true;
        }
        catch(InvalidDataException){return false;}
    }
    private bool HasRankAssignmentAuthority=>OwnGuildRank is >=0 and <=2 && !ReferenceEquals(GuildWelcome,transferredMaster);

    public bool CanAssignMemberRank=>CanEditGuildDescription && HasRankAssignmentAuthority &&
        GuildInformation is {Members.Count:>0} profile && string.Equals(profile.Tag,OwnGuildTag?.Trim(),StringComparison.OrdinalIgnoreCase);

    public bool RequestMemberRank(WorldGuildInformation profile,string name,int rank)
    {
        if(!CanAssignMemberRank || !ReferenceEquals(GuildInformation,profile) || !CanAssignRankTo(profile,name,rank))return false;
        var member=profile.Members!.First(m=>string.Equals(m.Name,name.Trim(),StringComparison.OrdinalIgnoreCase));
        guildEditTag=OwnGuildTag;guildEditMaster=GuildWelcome;guildEditAbandoned=false;DescriptionDraft=null;RanksDraft=null;
        memberRank=new(profile,GuildWelcome!.Ticket,member.Name,rank);
        return QueueGuildEdit(CommandKind.GuildAssignRank,$"Checking rank for {member.Name}…");
    }

    public bool CanAssignRankTo(WorldGuildInformation profile,string name,int rank)
    {
        if(!HasRankAssignmentAuthority || profile.Members is null || rank is <1 or >9 || rank<OwnGuildRank)return false;
        var matches=profile.Members!.Where(m=>string.Equals(m.Name,name.Trim(),StringComparison.OrdinalIgnoreCase)).Take(2).ToArray();
        if(matches.Length!=1)return false;
        var member=matches[0];
        if(member.Name.Length>14 || !WorldChat.ValidPlayerName(member.Name) || string.Equals(member.Name,Player?.Name,StringComparison.OrdinalIgnoreCase))return false;
        return member.RankPosition is >=1 and <=9 && member.RankPosition>OwnGuildRank && member.RankPosition!=rank;
    }

    private bool AcceptMemberRankRoster(ReadOnlySpan<byte> payload)
    {
        var change=memberRank!;
        if(guildEditAbandoned || !GuildEditContext || !ReferenceEquals(GuildInformation,change.Profile) || !ReferenceEquals(guildEditMaster,GuildWelcome))
        {EndGuildEdit("Guild interaction changed. Check the member list.");return true;}
        try
        {
            if(WorldGuildWelcome.Parse(payload).Ticket!=change.Ticket)return false;
            var rows=WorldGuildInformation.ParseMembers(payload);
            GuildInformation=change.Profile with {Members=rows};
            var members=rows.Where(m=>string.Equals(m.Name,change.Name,StringComparison.OrdinalIgnoreCase)).ToArray();
            var status="Member rank unconfirmed. Check the guild roster.";
            if(members is [{RankPosition:int position} member])
            {
                var title=member.Rank.Length>0?$" ({member.Rank})":"";
                status=position==change.Rank?$"{change.Name} now holds rank {position}{title}.":
                    $"Roster shows {change.Name} at rank {position}{title}. Rank {change.Rank} unconfirmed.";
            }
            EndGuildEdit(status);
        }
        catch(InvalidDataException){EndGuildEdit("Could not verify the member rank. Reload the roster.");}
        return true;
    }
}
