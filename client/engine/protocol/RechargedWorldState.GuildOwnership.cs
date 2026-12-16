using System.Text;

namespace Endless.Apple.Protocol;

public sealed partial class RechargedSession
{
    internal byte[] TransferGuildOwnership(int ticket,string recipient)=>Packet(15,WorldGuildWelcome.Family,
        [..EoWire.Number(ticket,4),..Encoding.ASCII.GetBytes(recipient)]);
}

public sealed partial class RechargedWorldState
{
    private string? ownershipRecipient;
    private WorldGuildWelcome? transferredMaster;
    public bool CanTransferGuildOwnership=>CanEditGuildDescription && OwnGuildRank==0 && GuildWelcome is {} master &&
        !ReferenceEquals(master,transferredMaster);

    public bool RequestGuildOwnershipTransfer(WorldGuildWelcome master,string tag,string name)
    {
        name=name.Trim();
        if(!CanTransferGuildOwnership || !ReferenceEquals(master,GuildWelcome) || tag!=OwnGuildTag ||
            !ValidRecruiterName(name) || string.Equals(Player?.Name,name,StringComparison.OrdinalIgnoreCase))return false;
        ownershipRecipient=name;guildEditTag=tag;guildEditMaster=master;guildEditAbandoned=false;
        DescriptionDraft=null;RanksDraft=null;
        return QueueGuildEdit(CommandKind.GuildTransferOwner,$"Waiting for the transfer to {name}.");
    }

    private bool ReceiveOwnershipStatus(int code)
    {
        if(ownershipRecipient is not {} name || code is not (1 or 14 or 25 or 26))return false;
        if(guildEditAbandoned && guildOpen.Command is not null && code is 1 or 14)return false;
        if(code==26)
        {
            var tag=guildEditTag!;
            var refresh=guildOpen.Command is null && GuildEditContext && ReferenceEquals(guildEditMaster,GuildWelcome) &&
                string.Equals(GuildInformation?.Tag,tag.Trim(),StringComparison.OrdinalIgnoreCase);
            transferredMaster=guildEditMaster;
            EndGuildEdit($"Guild ownership transferred to {name}.");
            if(refresh)RequestGuildInformation(tag);
            return true;
        }
        EndGuildEdit(code switch {25=>$"{name} must already be a guild leader.",14=>"Only the founder can transfer guild ownership.",_=>"The Guild Master is busy."});
        return true;
    }
}
