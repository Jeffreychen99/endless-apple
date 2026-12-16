namespace Endless.Apple.Protocol;

/// <summary>The verified prefix of the current welcome response, not a complete world snapshot.</summary>
public sealed record RechargedWelcome(int CharacterId, int MapId, int MapRevisionLow,
    int MapRevisionHigh, int MapFileSize)
{
    [System.Text.Json.Serialization.JsonIgnore]
    public int SessionId { get; init; }

    [System.Text.Json.Serialization.JsonIgnore]
    public bool? BoardModerationAllowed {get;init;}
    [System.Text.Json.Serialization.JsonIgnore]
    public int? AdministrativeRank {get;init;}
    public bool? GuideChatAllowed {get;init;}
    public WorldPointBalances? Points {get;init;}
    public WorldAttributes? Attributes {get;init;}
    public WorldExperience? Experience {get;init;}
    public int? ClassId {get;init;}
    public int? UsageMinutes {get;init;}
    public string? GuildTag {get;init;}
    public int? Stamina {get;init;}
    public int? MaxStamina {get;init;}

    public static RechargedWelcome Parse(ReadOnlySpan<byte> body, int selectedId, RechargedWireVersion? version=null)
    {
        // Official handler 0x592626..0x592b73; offsets below exclude opcode bytes.
        if (body.Length < 21 || body[0] != 2 || body[1] != 30)
            throw new InvalidDataException("Truncated or unexpected welcome response.");
        var payload = body[2..];
        if (EoWire.Number(payload[..1]) != 1)
            throw new InvalidDataException("Character selection was not accepted.");
        _ = EoWire.Number(payload.Slice(2, 1)); // Resource encoding flag.
        var sessionId = EoWire.Number(payload.Slice(3, 2)); // Session field; never expose in diagnostics.
        var characterId = EoWire.Number(payload.Slice(5, 4));
        var mapId = EoWire.Number(payload.Slice(9, 2));
        _ = EoWire.Number(payload.Slice(11, 1));
        var revisionLow = EoWire.Number(payload.Slice(12, 2));
        var revisionHigh = EoWire.Number(payload.Slice(14, 2));
        var fileSize = EoWire.Number(payload.Slice(16, 3));
        if (characterId <= 0 || characterId != selectedId || mapId <= 0)
            throw new InvalidDataException("Welcome response does not match the selected character or map.");
        // 0.4.58 0x59671c -> 0x5a1200: FF-delimited header, name,
        // guild, numeric stats. 0x5a15d2 reads EXP5 at 8 (one-based),
        // 0x5a1818/0x5a1875 read SP2/maxSP2 at 29/31.
        var stats=payload;
        for(var i=0;i<3;i++)
        {
            var end=stats.IndexOf((byte)255);
            if(end<0){stats=[];break;}
            stats=stats[(end+1)..];
        }
        WorldPointBalances? points=null;WorldAttributes? attributes=null;WorldExperience? experience=null;int? stamina=null,maxStamina=null;bool? boardModeration=null,guideChatPermission=null;int? administrativeRank=null;
        string? guildTag=null;int? usageMinutes=null,classId=null;
        if(stats.IndexOf((byte)255)==94)
        {
            //5a1432..5a14ed: fifth numeric char, low3 bits ->4f37dc.
            var access=EoWire.Number(stats.Slice(4,1));boardModeration=(access&7)>0;administrativeRank=access&7;
            // Current5a146f..5a14d3 ->4f37a4; ^-guide chat checks4f37b8>0.
            guideChatPermission=access/64>0;
            var tag=System.Text.Encoding.Latin1.GetString(stats.Slice(1,3));
            if(WorldGuildInformation.ValidTag(tag.TrimEnd(' ')))guildTag=tag;
            attributes=WorldAttributes.FromWelcome(stats[..94]);
            points=new(EoWire.Number(stats.Slice(33,2)),EoWire.Number(stats.Slice(35,2)));
            experience=WorldExperience.ParseInitial([2,232,..stats.Slice(7,5)]);
            if(version==RechargedWireVersion.Current0459)
            {
                classId=EoWire.Number(stats.Slice(32,1));
                try{usageMinutes=EoWire.Number(stats.Slice(12,4));}
                catch(InvalidDataException){/* An unavailable play-time counter does not prevent entry. */}
            }
            stamina=EoWire.Number(stats.Slice(28,2));maxStamina=EoWire.Number(stats.Slice(30,2));
        }
        return new(characterId, mapId, revisionLow, revisionHigh, fileSize)
            { SessionId = sessionId,ClassId=classId,UsageMinutes=usageMinutes,AdministrativeRank=administrativeRank,BoardModerationAllowed=boardModeration,GuildTag=guildTag,GuideChatAllowed=guideChatPermission,Points=points,Attributes=attributes,Experience=experience,Stamina=stamina,MaxStamina=maxStamina };
    }
}
