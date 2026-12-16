namespace Endless.Apple.Protocol;

public sealed partial class RechargedWorldState
{
    private sealed record Removal(WorldGuildInformation Profile,string Name);
    private Removal? guildRemoval;
    public bool CanRemoveGuildMember=>CanEditGuildDescription && OwnGuildRank is 0 or 1 && GuildWelcome is {} master &&
        !ReferenceEquals(master,transferredMaster) && GuildInformation is {Members.Count:>0} profile &&
        string.Equals(profile.Tag,OwnGuildTag?.Trim(),StringComparison.OrdinalIgnoreCase);

    public static bool EligibleForRemoval(WorldGuildInformation profile,string name,string? player)
    {
        if(!ValidRecruiterName(name) || string.Equals(name,player,StringComparison.OrdinalIgnoreCase) ||
            string.Equals(name,profile.Founder,StringComparison.OrdinalIgnoreCase) || profile.Members is null)return false;
        var members=profile.Members.Where(m=>string.Equals(m.Name,name,StringComparison.OrdinalIgnoreCase)).Take(2).ToArray();
        return members is [{RankPosition:>=2 and <=9}];
    }
    public bool RequestGuildRemoval(WorldGuildInformation profile,string name)
    {
        name=name.Trim();
        if(!CanRemoveGuildMember || !ReferenceEquals(GuildInformation,profile) || !EligibleForRemoval(profile,name,Player?.Name))return false;
        guildRemoval=new(profile,name);guildEditTag=OwnGuildTag;guildEditMaster=GuildWelcome;guildEditAbandoned=false;
        DescriptionDraft=null;RanksDraft=null;
        return QueueGuildEdit(CommandKind.GuildRemoveMember,$"Waiting for removal of {name}.");
    }

    private bool ReceiveRemovalStatus(int code,ReadOnlySpan<byte> body)
    {
        if(guildRemoval is not {} request)return false;
        if(code is 1 or 14)
        {
            if(guildEditAbandoned && guildOpen.Command is not null)return false;
            EndGuildEdit(code==1?"The Guild Master is busy.":"Your rank does not allow member removal.");return true;
        }
        if(code is not (20 or 21 or 22))return false;
        try
        {
            string name=WorldChat.Text(body,32);
            if(!string.Equals(name,request.Name,StringComparison.OrdinalIgnoreCase))return false;
            var refresh=code==22 && guildOpen.Command is null && GuildEditContext && ReferenceEquals(guildEditMaster,GuildWelcome) &&
                string.Equals(GuildInformation?.Tag,request.Profile.Tag,StringComparison.OrdinalIgnoreCase);
            EndGuildEdit(code switch {20=>$"{name} is a guild leader and cannot be removed.",21=>$"{name} is not a guild member.",_=>$"{name} was removed from the guild."});
            if(refresh)RequestGuildMembers();
            return true;
        }
        catch(InvalidDataException){return false;}
    }
}
