using System.Text;

namespace Endless.Apple.Protocol;

public sealed record WorldGuildWelcome(int Ticket,string Text)
{
    public int RequiredMembers {get;init;}
    public int RegistrationFee {get;init;}
    public int ActorRank {get;init;}
    internal const byte Family=244;
    internal static WorldGuildWelcome Parse(ReadOnlySpan<byte> payload)
    {
        var reader=new EoSpanReader(payload);
        var ticket=reader.ReadNumber(3);
        int fee=reader.ReadNumber(3);int needed=reader.ReadNumber(1);int actorRank=reader.ReadNumber(1);
        var body=reader.ReadBytes(reader.Remaining);
        var separator=body.IndexOf((byte)255);
        var field=separator<0?body:body[..separator];
        if(field.Length>1024)throw new InvalidDataException("Oversized Guild Master text.");
        foreach(var b in field)
            if(b<32 && b is not (9 or 10 or 13) || b==127)throw new InvalidDataException("Invalid Guild Master text.");
        return new(ticket,Encoding.Latin1.GetString(field).Trim()){ActorRank=actorRank,RegistrationFee=fee,RequiredMembers=needed};
    }
}

public sealed record WorldGuildMember(string Name,string Rank,int Activity)
{
    public int? RankPosition {get;init;}
}
public sealed record WorldGuildRank(int Position,string Title);

public sealed record WorldGuildInformation(string Tag,string Name,string Description)
{
    // Windows 53f12b consumes the shared first field. Raw 42 then reads the
    // guild tag, display name, founder, founding date and description.
    internal static WorldGuildInformation Parse(ReadOnlySpan<byte> payload)
    {
        WorldGuildWelcome.Parse(payload);
        var body=payload[8..];
        _=NextField(ref body,true); // Shared Guild Master text
        string tag=ReadText(NextField(ref body,true));
        string name=ReadText(NextField(ref body,true));
        string founder=ReadText(NextField(ref body,true));
        string since=ReadText(NextField(ref body,true));
        string description=ReadText(NextField(ref body,false));
        if(!ValidTag(tag) || name.Length==0)throw new InvalidDataException("Invalid guild identity.");
        // Windows reads one packed metadata field, followed by nine rank
        // titles. Empty titles still occupy their ordinal in the hierarchy.
        var details=NextField(ref body,false);
        var level=OptionalNumber(details,0,1);var progress=OptionalNumber(details,1,4);
        var bank=OptionalNumber(details,7,4);
        var ranks=new List<WorldGuildRank>();
        for(int position=1;position<=9 && !body.IsEmpty;position++)
        {
            var title=ReadText(NextField(ref body,false));
            if(title.Length>0)ranks.Add(new(position,string.Create(title.Length,title,static (dest,source)=>
            {
                for(int i=0;i<dest.Length;i++)dest[i]=source[i] is >= 'A' and <= 'Z'?(char)(source[i]+32):source[i];
            })));
        }
        return new(tag,name,description){Founder=founder,Since=since,Level=level,LevelProgress=progress,BankRating=bank,Banner=WorldGuildBanner.Read(details),Ranks=ranks.AsReadOnly()};
    }

    public string Founder {get;init;}="";
    public string Since {get;init;}="";
    public int? Level {get;init;}
    public int? LevelProgress {get;init;}
    public int? BankRating {get;init;}
    public WorldGuildBanner? Banner {get;init;}

    private static int? OptionalNumber(ReadOnlySpan<byte> data,int start,int width)=>
        data.Length>=start+width?EoWire.Number(data.Slice(start,width)):null;

    public IReadOnlyList<WorldGuildMember>? Members {get;init;}

    internal static IReadOnlyList<WorldGuildMember> ParseMembers(ReadOnlySpan<byte> payload)
    {
        WorldGuildWelcome.Parse(payload);
        var body=payload[8..];
        _=NextField(ref body,true);
        var count=EoWire.Number(NextField(ref body,false));
        var members=new List<WorldGuildMember>(Math.Min(count,500));
        for(int i=0;i<Math.Min(count,500);i++)
        {
            int position=EoWire.Number(NextField(ref body,true));
            var name=ReadText(NextField(ref body,true));
            var activity=NextField(ref body,true);
            var rank=ReadText(NextField(ref body,i+1<Math.Min(count,500)));
            if(activity.IsEmpty)continue; // Windows omits this row.
            if(name.Length==0)throw new InvalidDataException("Missing guild member name.");
            members.Add(new(name,rank,EoWire.Number(activity[..1])){RankPosition=position});
        }
        // Windows inserts by the numeric field, then by the first name byte.
        // Equal keys retain packet order, even if the rest of the names differ.
        return Array.AsReadOnly(members.OrderBy(row=>row.RankPosition).ThenBy(row=>unchecked((sbyte)row.Name[0])).ToArray());
    }

    public IReadOnlyList<WorldGuildRank> Ranks {get;init;}=[];
    internal static ReadOnlySpan<byte> NextField(ref ReadOnlySpan<byte> body,bool requiredSeparator)
    {
        int end=body.IndexOf((byte)255);
        if(end<0 && requiredSeparator)throw new InvalidDataException("Incomplete guild profile.");
        var field=end<0?body:body[..end];
        body=end<0?default:body[(end+1)..];return field;
    }
    internal static string ReadText(ReadOnlySpan<byte> value)
    {
        if(value.Length>2048)throw new InvalidDataException("Oversized guild profile field.");
        foreach(var ch in value)if(ch<32 && ch is not (9 or 10 or 13) || ch==127)
            throw new InvalidDataException("Invalid guild profile text.");
        return Encoding.Latin1.GetString(value).Trim();
    }
    internal static bool ValidTag(string tag)=>tag.Length is >=1 and <=3 && tag.All(char.IsAsciiLetter);
}

public sealed partial class RechargedSession
{
    internal byte[] LookupGuild(int ticket,string tag,bool members)=>Packet(members?(byte)51:(byte)53,WorldGuildWelcome.Family,
        [..EoWire.Number(ticket,4),..Encoding.ASCII.GetBytes(tag)]);
    internal byte[] OpenGuildMaster(int npcId)=>Packet(36,WorldGuildWelcome.Family,EoWire.Number(npcId,2));
}

public sealed partial class RechargedWorldState
{
    private readonly PendingWorldAction<WorldCommand> guildOpen=new();
    private WorldCommand? guildVisit;
    private string? guildTag;
    // Member replies carry no query tag. Drain a late reply before allowing
    // another member request on the same connection.
    private bool discardMemberReply;
    private bool untaggedGuildStatusAmbiguous;
    private bool AcceptGuildStatus(ReadOnlySpan<byte> payload)
    {
        if(payload.Length<2)return false;
        int code;
        try{code=EoWire.Number(payload[..2]);}catch(InvalidDataException){return false;}
        if(ApplyFounderStatus(code,payload[2..]))return true;
        if(ApplyGuildEditStatus(code,payload[2..]))return true;
        if(RefuseGuildDeparture(code))return true;
        if(ApplyRecruiterPacket(code,payload[2..]))return true;
        if((code!=1 || guildOpen.Command is null && !untaggedGuildStatusAmbiguous) && AcceptRecruitmentStatus(code,payload[2..]))return true;
        if(untaggedGuildStatusAmbiguous || applicationSent && code==1)return false;
        if(payload.Length!=2 || code is not (1 or 17))return false;
        // Raw 2/68 errors have neither a tag nor a ticket. If another request
        // could also own the response, its normal timeout remains authoritative.
        if(discardMemberReply)
        {
            if(guildOpen.Command is not null)return false;
            discardMemberReply=false;GuildIssue=null;return true;
        }
        if(guildOpen.Command is not {} command || !guildOpen.Sent || !GuildContext(command) ||
            code==17 && command.Kind==CommandKind.GuildOpen)return false;
        GuildIssue=code==1?"Guild Master is busy. Try again shortly.":$"No guild found for {guildTag}.";
        guildOpen.Clear();guildTag=null;return true;
    }
    public WorldGuildInformation? GuildInformation {get;private set;}
    public bool GuildLookupPending=>guildTag is not null;
    public Func<int,bool>? CanVisitGuildMaster {get;set;}
    public WorldGuildWelcome? GuildWelcome {get;private set;}
    public string? GuildIssue {get;private set;}
    private bool GuildContext(WorldCommand c)=>c.Generation==SceneRevision && Entered && !TransitionPending &&
        npcs.TryGetValue(c.Value,out var npc) && npc.DefinitionId==c.Amount && npc.DiedMilliseconds is null &&
        CanVisitGuildMaster?.Invoke(npc.DefinitionId)==true && Player is {Hp:>0,Downed:false};

    public bool RequestGuildMaster(int id)
    {
        if(registration is not null || GuildEditBusy && !guildEditAbandoned || departure is not null && !departureSent || application is not null && !applicationSent || worldWireVersion!=RechargedWireVersion.Current0459 || guildOpen.Command.HasValue || HumanVerificationRequired ||
            !TransferBaseReady || InventoryTransferBusy || !npcs.TryGetValue(id,out var npc))return false;
        var command=new WorldCommand(CommandKind.GuildOpen,id,Generation:SceneRevision,Amount:npc.DefinitionId);
        if(!GuildContext(command) || !moves.Writer.TryWrite(command))return false;
        CancelMovementIntent();GuildBankBalance=null;guildVisit=null;GuildInformation=null;GuildWelcome=null;GuildIssue=null;guildOpen.Begin(command,NowMilliseconds);return true;
    }

    public bool RequestGuildInformation(string input)=>RequestGuildLookup(input,CommandKind.GuildLookup);
    public bool RequestGuildMembers()=>GuildInformation is {} profile && RequestGuildLookup(profile.Tag,CommandKind.GuildMembers);

    private bool RequestGuildLookup(string input,CommandKind kind)
    {
        var tag=input.Trim().ToUpperInvariant();
        if(kind==CommandKind.GuildMembers && (discardMemberReply || memberRank is not null)){GuildIssue="Waiting for the previous member reply. Reopen after reconnecting if it does not arrive.";return false;}
        if(registration is not null || GuildEditBusy && !guildEditAbandoned || departure is not null && !departureSent || application is not null && !applicationSent || guildOpen.Command.HasValue || guildVisit is not {} visit || GuildWelcome is null ||
            !GuildContext(visit) || HumanVerificationRequired || !WorldGuildInformation.ValidTag(tag))return false;
        var command=visit with {Kind=kind};
        if(!moves.Writer.TryWrite(command))return false;
        guildTag=tag;GuildIssue=null;if(kind==CommandKind.GuildLookup)GuildInformation=null;guildOpen.Begin(command,NowMilliseconds);return true;
    }
    private bool AcceptGuildInformation(ReadOnlySpan<byte> payload)
    {
        if(guildBanner is not null && guildOpen.Command is null)return ReceiveGuildBannerProfile(payload);
        if(guildOpen.Command is not {Kind:CommandKind.GuildLookup} c || !guildOpen.Sent ||
            !GuildContext(c) || guildTag is null)return false;
        try
        {
            var profile=WorldGuildInformation.Parse(payload);
            if(!string.Equals(profile.Tag,guildTag,StringComparison.OrdinalIgnoreCase))return false;
            GuildInformation=profile;
        }
        catch(InvalidDataException){GuildIssue="Guild information unavailable.";}
        guildOpen.Clear();guildTag=null;return true;
    }
    private bool AcceptGuildMembers(ReadOnlySpan<byte> payload)
    {
        if(memberRank is not null && guildEditAction.Sent)return AcceptMemberRankRoster(payload);
        if(discardMemberReply){discardMemberReply=false;GuildIssue=null;return true;}
        if(guildOpen.Command is not {Kind:CommandKind.GuildMembers} c || !guildOpen.Sent)return false;
        if(!GuildContext(c) || GuildInformation is not {} profile ||
            !string.Equals(profile.Tag,guildTag,StringComparison.OrdinalIgnoreCase))
        {guildOpen.Clear();guildTag=null;return true;}
        try{GuildInformation=profile with {Members=WorldGuildInformation.ParseMembers(payload)};}
        catch(InvalidDataException){GuildIssue="Could not read the guild member list.";}
        guildOpen.Clear();guildTag=null;return true;
    }
    private bool ApplyGuildMemberChange(ReadOnlySpan<byte> body,bool remove)
    {
        // These deltas have no guild tag. Only update a settled roster of the player's own guild.
        if(worldWireVersion!=RechargedWireVersion.Current0459 || guildVisit is not {} visit || !GuildContext(visit) ||
            guildOpen.Command is not null || memberRank is not null || discardMemberReply ||
            GuildInformation is not {Members:{} members} profile ||
            !string.Equals(profile.Tag,OwnGuildTag?.Trim(),StringComparison.OrdinalIgnoreCase))return false;
        try
        {
            var name=WorldChat.Text(remove?body:WorldGuildInformation.NextField(ref body,true),32);
            if(!WorldChat.ValidPlayerName(name))return false;
            var index=-1;
            for(int i=0;i<members.Count;i++)
                if(string.Equals(name,members[i].Name,StringComparison.OrdinalIgnoreCase))
                {
                    if(index>=0)return false;
                    index=i;
                }
            if(index<0)return false;
            var rows=members.ToList();
            if(remove)rows.RemoveAt(index);
            else
            {
                var field=WorldGuildInformation.NextField(ref body,false);
                if(!body.IsEmpty || field.Length is <1 or >17)return false;
                var rank=EoWire.Number(field[..1]);
                if(rank is <1 or >9)return false;
                var title=WorldGuildInformation.ReadText(field[1..]);
                if(!ValidRankTitle(title))return false;
                rows[index]=rows[index] with {Rank=title,RankPosition=rank};
            }
            GuildInformation=profile with {Members=rows.AsReadOnly()};return true;
        }
        catch(InvalidDataException){return false;}
    }
    private void CancelGuildRead()
    {
        if(guildOpen.Sent)
        {
            if(guildOpen.Command is {Kind:CommandKind.GuildMembers})discardMemberReply=true;
            else untaggedGuildStatusAmbiguous=true;
        }
        guildOpen.Clear();guildTag=null;
    }
    private bool ExpireGuild()
    {
        if(guildOpen.Command is not {} c || GuildContext(c) && !guildOpen.IsDue(NowMilliseconds))return false;
        CancelGuildRead();GuildIssue="Guild Master unavailable. Try again.";return true;
    }

    private bool AcceptGuildWelcome(ReadOnlySpan<byte> payload)
    {
        if(guildOpen.Command is not {Kind:CommandKind.GuildOpen} c || !guildOpen.Sent || !GuildContext(c))return false;
        guildOpen.Clear();
        try{GuildWelcome=WorldGuildWelcome.Parse(payload);guildVisit=c;
            if(OwnGuildTag is not null && GuildWelcome.ActorRank!=OwnGuildRank)SetGuildRank(GuildWelcome.ActorRank);}
        catch(InvalidDataException){GuildIssue="Could not read the Guild Master reply.";}
        return true;
    }
    private bool ReceiveGuildWindowReset(ReadOnlySpan<byte> payload)
    {
        // Official 544632–5446d3: zero returns to the welcome page; nonzero closes.
        if(payload.Length!=1 || payload[0] is 0 or 255 || GuildWelcome is not {} welcome ||
            guildVisit is not {} visit || !GuildContext(visit))return false;
        bool keepVisit=EoWire.Number(payload)==0;
        InterruptGuild();
        if(keepVisit)
        {
            guildVisit=visit;
            GuildWelcome=welcome with {}; // Invalidate reviews bound to the previous window.
        }
        return true;
    }
    public void CloseGuildMaster()=>InterruptGuild();
    private void InterruptGuild(){GuildBankBalance=null;InterruptRegistration();InterruptGuildEdit();InterruptGuildDeparture();if(application is not null && !applicationSent){application=null;GuildApplicationStatus="Guild request canceled.";}CancelGuildRead();guildVisit=null;GuildIssue=null;GuildWelcome=null;GuildInformation=null;}
}
