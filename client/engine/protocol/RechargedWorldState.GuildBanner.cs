namespace Endless.Apple.Protocol;

public readonly record struct WorldGuildBanner(int Letter,int Shape,int Color)
{
    public const int MaxLetter=39,MaxShape=23,MaxColor=5;
    public bool Valid=>Letter is >=0 and <=MaxLetter && Shape is >=0 and <=MaxShape && Color is >=0 and <=MaxColor;

    internal static WorldGuildBanner? Read(ReadOnlySpan<byte> details)
    {
        if(details.Length<14)return null;
        try
        {
            var banner=new WorldGuildBanner(EoWire.Number(details.Slice(11,1)),EoWire.Number(details.Slice(12,1)),EoWire.Number(details.Slice(13,1)));
            return banner.Valid?banner:null;
        }
        catch(InvalidDataException){return null;}
    }
}

public sealed partial class RechargedSession
{
    internal byte[] ChangeGuildBanner(int ticket,WorldGuildBanner banner)=>Packet(9,WorldGuildWelcome.Family,
        [..EoWire.Number(ticket,4),..EoWire.Number(banner.Letter,1),..EoWire.Number(banner.Shape,1),..EoWire.Number(banner.Color,1)]);
}

public sealed partial class RechargedWorldState
{
    private sealed record GuildBannerEdit(WorldGuildInformation Profile,WorldGuildBanner Banner);
    private GuildBannerEdit? guildBanner;

    public bool CanEditGuildBanner=>CanEditGuildDescription && OwnGuildRank is 0 or 1 &&
        GuildWelcome is {} master && !ReferenceEquals(master,transferredMaster) &&
        GuildInformation is {Banner:not null} profile && OwnGuildTagMatches(profile.Tag);

    private bool OwnGuildTagMatches(string tag)=>string.Equals(OwnGuildTag?.Trim(),tag,StringComparison.OrdinalIgnoreCase);

    public bool RequestGuildBanner(WorldGuildInformation profile,WorldGuildBanner banner)
    {
        if(!CanEditGuildBanner || !ReferenceEquals(profile,GuildInformation) || !banner.Valid || profile.Banner==banner)return false;
        guildBanner=new(profile,banner);guildEditTag=OwnGuildTag;guildEditMaster=GuildWelcome;guildEditAbandoned=false;
        DescriptionDraft=null;RanksDraft=null;
        return QueueGuildEdit(CommandKind.GuildBanner,"Updating guild banner…");
    }

    private byte[]? PrepareGuildBanner(RechargedSession session,GuildBannerEdit edit)
    {
        if(OwnGuildRank is not (0 or 1) || ReferenceEquals(GuildWelcome,transferredMaster) || !ReferenceEquals(edit.Profile,GuildInformation))
        {EndGuildEdit("The guild profile or your rank changed. Review the banner again.");return null;}
        return session.ChangeGuildBanner(GuildWelcome!.Ticket,edit.Banner);
    }

    private bool ReceiveGuildBannerProfile(ReadOnlySpan<byte> payload)
    {
        if(guildBanner is not {} edit || !guildEditAction.Sent)return false;
        WorldGuildInformation profile;
        try{profile=WorldGuildInformation.Parse(payload);}
        catch(InvalidDataException){return false;}
        if(!string.Equals(profile.Tag,edit.Profile.Tag,StringComparison.OrdinalIgnoreCase))return false;
        if(guildEditAbandoned || !GuildEditContext || !ReferenceEquals(guildEditMaster,GuildWelcome) || !OwnGuildTagMatches(profile.Tag))
        {EndGuildEdit("Reopen the guild profile to check the banner.");return true;}
        GuildInformation=profile with {Members=edit.Profile.Members};
        EndGuildEdit(profile.Banner==edit.Banner?"Guild banner updated.":"The server did not confirm the selected guild banner.");
        return true;
    }
}
