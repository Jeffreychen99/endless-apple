using System.Text;

namespace Endless.Apple.Protocol;

public sealed record GuildDescriptionDraft(string Tag,string Text);

public sealed record GuildRanksDraft(string Tag,IReadOnlyList<string> Titles);

public sealed partial class RechargedSession
{
    internal byte[] GuildSettings(int ticket,string text,bool save,bool ranks)=>Packet(save?(byte)22:(byte)20,
        WorldGuildWelcome.Family,[..EoWire.Number(ticket,4),..EoWire.Number(ranks?2:1,2),..Encoding.Latin1.GetBytes(text)]);
}

public sealed partial class RechargedWorldState
{
    private readonly PendingWorldAction<WorldCommand> guildEditAction=new();
    private string? guildEditTag,proposedText;
    private bool guildEditAbandoned,editingRanks;
    public GuildRanksDraft? RanksDraft {get;private set;}
    private string EditLabel=>guildBanner is not null?"guild banner":guildRemoval is not null?"member removal":guildDeposit is not null?"guild deposit":ownershipRecipient is not null?"ownership transfer":memberRank is not null?"member rank":editingRanks?"rank titles":"guild description";
    public static bool ValidRankTitle(string value)=>value.Length<=16 && ValidGuildDescription(value);
    private WorldGuildWelcome? guildEditMaster;
    public GuildDescriptionDraft? DescriptionDraft {get;private set;}
    public string? DescriptionStatus {get;private set;}
    private bool GuildEditBusy=>guildEditAction.Command is not null;
    private bool GuildEditContext=>guildVisit is {} visit && GuildContext(visit) && GuildWelcome is not null &&
        OwnGuildTag is not null && !HumanVerificationRequired && application is null && departure is null && !GuildRecruitmentDecisionActive;
    public bool CanEditGuildDescription=>worldWireVersion==RechargedWireVersion.Current0459 && GuildEditContext &&
        !GuildEditBusy && guildOpen.Command is null && !discardMemberReply && !untaggedGuildStatusAmbiguous;
    public static bool ValidGuildDescription(string value)=>value.Length<=240 && value.All(c=>c is >= ' ' and <= '~' or >= '\u00a0' and < '\u00ff');

    public bool RequestGuildDescription()=>RequestGuildSettings(false);
    public bool RequestGuildRanks()=>RequestGuildSettings(true);
    private bool RequestGuildSettings(bool ranks)
    {
        if(!CanEditGuildDescription)return false;
        editingRanks=ranks;RanksDraft=null;DescriptionDraft=null;proposedText=null;guildEditTag=OwnGuildTag;guildEditMaster=GuildWelcome;guildEditAbandoned=false;
        return QueueGuildEdit(CommandKind.GuildTextRead,$"Loading {EditLabel}…");
    }

    public void CancelGuildDescription(GuildDescriptionDraft draft)
    {
        if(ReferenceEquals(DescriptionDraft,draft))EndGuildEdit(null);
    }
    public void CancelGuildRanks(GuildRanksDraft draft)
    {
        if(ReferenceEquals(RanksDraft,draft))EndGuildEdit(null);
    }
    public bool SaveGuildRanks(GuildRanksDraft draft,IReadOnlyList<string> titles)
    {
        if(!ReferenceEquals(RanksDraft,draft) || !CanEditGuildDescription || guildEditTag!=OwnGuildTag ||
            !ReferenceEquals(guildEditMaster,GuildWelcome) || titles.Count!=9 || titles.Any(t=>!ValidRankTitle(t)) ||
            draft.Titles.SequenceEqual(titles,StringComparer.Ordinal))return false;
        RanksDraft=null;
        proposedText=RankFields(titles);
        return QueueGuildEdit(CommandKind.GuildTextSave,"Saving rank titles…");
    }
    // Windows submits the nine editable slots and a final empty slot, all FF-terminated.
    private static string RankFields(IEnumerable<string> titles)=>string.Join('\u00ff',titles)+"\u00ff\u00ff";

    public bool SaveGuildDescription(GuildDescriptionDraft draft,string text)
    {
        if(!ReferenceEquals(DescriptionDraft,draft) || !CanEditGuildDescription || guildEditTag!=OwnGuildTag || !ReferenceEquals(guildEditMaster,GuildWelcome) ||
            !ValidGuildDescription(text) || text==draft.Text)return false;
        DescriptionDraft=null;proposedText=text;return QueueGuildEdit(CommandKind.GuildTextSave,"Saving guild description…");
    }
    private bool QueueGuildEdit(CommandKind kind,string status)
    {
        var command=guildVisit!.Value with {Kind=kind};
        guildEditAction.Begin(command,NowMilliseconds);DescriptionStatus=status;
        if(moves.Writer.TryWrite(command))return true;
        EndGuildEdit("Guild session unavailable.");return false;
    }
    private byte[]? PrepareGuildEdit(WorldCommand command,RechargedSession session)
    {
        if(guildEditAction.Command!=command || guildEditAction.Sent)return null;
        if(!GuildEditContext || !ReferenceEquals(guildEditMaster,GuildWelcome) || guildEditTag!=OwnGuildTag || !GuildContext(command))
        {EndGuildEdit("Guild interaction changed.");return null;}
        guildEditAction.MarkSent(NowMilliseconds);
        if(guildBanner is {} banner)return PrepareGuildBanner(session,banner);
        if(guildDeposit is {} deposit)
        {
            if(InventoryUnsupported || GuildWallet!=deposit.Wallet)
            {EndGuildEdit("Your wallet changed. Review the deposit again.");return null;}
            GuildBankBalance=null;
            return session.DepositGuildEons(GuildWelcome!.Ticket,deposit.Amount);
        }
        if(guildRemoval is {} removal)
        {
            if(OwnGuildRank is not (0 or 1) || !ReferenceEquals(GuildInformation,removal.Profile) || !EligibleForRemoval(removal.Profile,removal.Name,Player?.Name))
            {EndGuildEdit("The roster changed. Review the member again.");return null;}
            return session.GuildMemberRequest(GuildWelcome!.Ticket,removal.Name);
        }
        if(ownershipRecipient is {} recipient)
        {
            if(OwnGuildRank!=0){EndGuildEdit("Only the founder can transfer guild ownership.");return null;}
            return session.TransferGuildOwnership(GuildWelcome!.Ticket,recipient);
        }
        if(memberRank is {} assignment)
        {
            if(!ReferenceEquals(GuildInformation,assignment.Profile) || !CanAssignRankTo(assignment.Profile,assignment.Name,assignment.Rank))
            {EndGuildEdit("Your rank or the member list changed. Review the assignment again.");return null;}
            return session.AssignGuildRank(GuildWelcome!.Ticket,assignment.Name,assignment.Rank);
        }
        return session.GuildSettings(GuildWelcome!.Ticket,command.Kind==CommandKind.GuildTextRead?guildEditTag!:proposedText!,
            command.Kind==CommandKind.GuildTextSave,editingRanks);
    }
    private bool AcceptDescription(ReadOnlySpan<byte> payload)
    {
        if(editingRanks || guildEditAction.Command is not {Kind:CommandKind.GuildTextRead} || !guildEditAction.Sent)return false;
        if(guildEditAbandoned || !GuildEditContext || guildEditTag!=OwnGuildTag)
        {EndGuildEdit("Guild interaction changed.");return true;}
        if(payload.Length>240){EndGuildEdit("The server returned an oversized guild description.");return true;}
        string text=Encoding.Latin1.GetString(payload);
        if(!ValidGuildDescription(text)){EndGuildEdit("The server returned an unsupported guild description.");return true;}
        var tag=guildEditTag!;
        if(proposedText is {} expected)
        {
            EndGuildEdit(text==expected?"Guild description saved.":"The server returned a different guild description.");
            if(GuildInformation is {} profile && string.Equals(profile.Tag,tag.Trim(),StringComparison.OrdinalIgnoreCase))
                GuildInformation=profile with {Description=text};
        }
        else
        {
            guildEditAction.Clear();DescriptionDraft=new(tag,text);DescriptionStatus=null;
        }
        return true;
    }
    private bool AcceptGuildRankTitles(ReadOnlySpan<byte> payload)
    {
        if(!editingRanks || guildEditAction.Command is not {Kind:CommandKind.GuildTextRead} || !guildEditAction.Sent)return false;
        if(guildEditAbandoned || !GuildEditContext || guildEditTag!=OwnGuildTag)
        {EndGuildEdit("Guild interaction changed.");return true;}
        var titles=new string[9];
        try
        {
            for(int i=0;i<titles.Length;i++)
            {
                var field=WorldGuildInformation.NextField(ref payload,i<8);
                if(field.Length>16)throw new InvalidDataException();
                titles[i]=Encoding.Latin1.GetString(field);
                if(!ValidRankTitle(titles[i]))throw new InvalidDataException();
            }
            if(!payload.IsEmpty && !payload.SequenceEqual(new byte[]{255}))throw new InvalidDataException();
        }
        catch(InvalidDataException){EndGuildEdit("The server returned unsupported rank titles.");return true;}
        var tag=guildEditTag!;
        if(proposedText is {} expected)
        {
            EndGuildEdit(expected==RankFields(titles)?"Guild rank titles saved.":"The server returned different rank titles.");
            if(GuildInformation is {} profile && string.Equals(profile.Tag,tag.Trim(),StringComparison.OrdinalIgnoreCase))
                GuildInformation=profile with {Ranks=titles.Select((title,i)=>new WorldGuildRank(i+1,title)).Where(r=>r.Title.Length>0).ToArray()};
        }
        else
        {
            guildEditAction.Clear();RanksDraft=new(tag,Array.AsReadOnly(titles));DescriptionStatus=null;
        }
        return true;
    }
    private bool ApplyGuildEditStatus(int code,ReadOnlySpan<byte> body)
    {
        if(guildEditAction.Command is not {} command || !guildEditAction.Sent)return false;
        // The banner write and the read-back can both produce untagged replies.
        // Keep the read outstanding until a matching profile settles it.
        if(command.Kind==CommandKind.GuildBanner)return false;
        if(command.Kind==CommandKind.GuildDeposit)
        {
            if(code is not (1 or 14) || guildEditAbandoned && guildOpen.Command is not null)return false;
            EndGuildEdit(code==1?"The Guild Master is busy.":"The Guild Master refused this deposit.");return true;
        }
        if(command.Kind==CommandKind.GuildRemoveMember)return ReceiveRemovalStatus(code,body);
        if(command.Kind==CommandKind.GuildTransferOwner)return ReceiveOwnershipStatus(code);
        if(memberRank is not null)return false; // Only the subsequent roster verifies a member assignment.
        if(code is 1 or 14)
        {
            if(guildEditAbandoned && guildOpen.Command is not null)return false;
            EndGuildEdit(code==1?"The Guild Master is busy.":$"Your guild rank does not allow editing the {(editingRanks?"rank titles":"description")}.");return true;
        }
        if(command.Kind!=CommandKind.GuildTextSave || code is not (18 or 19))return false;
        if(guildEditAbandoned || !GuildEditContext || guildEditTag!=OwnGuildTag)
        {EndGuildEdit($"Guild update reported. Reopen the {EditLabel} to verify its contents.");return true;}
        guildEditAction.Clear();QueueGuildEdit(CommandKind.GuildTextRead,$"Checking the saved {EditLabel}…");return true;
    }
    private void EndGuildEdit(string? status)
    {
        guildEditAction.Clear();guildBanner=null;guildRemoval=null;guildDeposit=null;ownershipRecipient=null;memberRank=null;DescriptionDraft=null;RanksDraft=null;guildEditTag=proposedText=null;guildEditMaster=null;
        guildEditAbandoned=false;DescriptionStatus=status;
    }
    private void InterruptGuildEdit()
    {
        DescriptionDraft=null;RanksDraft=null;
        if(guildEditAction.Sent)
        {
            guildEditAbandoned=true;
            DescriptionStatus=$"The {EditLabel} request is unconfirmed. Reopen after the reply or reconnect.";
        }
        else EndGuildEdit(null);
    }
    private bool ExpireGuildEdit()
    {
        if(guildEditAbandoned || !guildEditAction.IsDue(NowMilliseconds))return false;
        InterruptGuildEdit();return true;
    }
}
