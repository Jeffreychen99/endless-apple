namespace Endless.Apple.Protocol;

public enum CharacterInquiry { Spawn, Kills, Reputation, ClassProgress, Score, MapLocation, PlayerPresence }
public sealed partial class RechargedSession
{
    internal byte[] FindPlayer(string name)=>Packet(3,223,System.Text.Encoding.ASCII.GetBytes(name));
    internal byte[] CharacterInquiryPacket(CharacterInquiry query)=>query switch
    {
        CharacterInquiry.MapLocation=>Packet(40,217,[255]), // 50021c, raw 31/43
        CharacterInquiry.Score=>Packet(7,58,EoWire.Number(0,1)),
        CharacterInquiry.ClassProgress=>Packet(36,202,EoWire.Number(1,1)),
        CharacterInquiry.Spawn=>Packet(7,221,EoWire.Number(0,1)),
        CharacterInquiry.Reputation=>Packet(7,51,EoWire.Number(0,1)),
        CharacterInquiry.Kills=>Packet(7,113,EoWire.Number(2,1)),
        _=>throw new ArgumentOutOfRangeException(nameof(query))
    };
}
public sealed partial class RechargedWorldState
{
    public string? CharacterInquiryResult {get;private set;}
    public CharacterInquiry? LastInquiry {get;private set;}
    public int CharacterInquiryRevision {get;private set;}
    private (int Scene, long Until)? pendingMapLocation;
    private readonly PendingWorldAction<WorldCommand> playerPresence=new();
    private string? presenceName;

    public static bool ValidPresenceName(string name)=>name.Length is >=4 and <=16 && WorldChat.ValidPlayerName(name);

    public bool RequestPlayerPresence(string input)
    {
        var name=input.Trim();
        if(!ValidPresenceName(name) ||
            worldWireVersion!=RechargedWireVersion.Current0459 || !Entered || TransitionPending || CutsceneInputLocked ||
            HumanVerificationRequired || playerPresence.Command is not null)return false;
        var command=new WorldCommand(CommandKind.CharacterInquiry,(int)CharacterInquiry.PlayerPresence,Generation:SceneRevision);
        presenceName=name;
        playerPresence.Begin(command,NowMilliseconds);
        if(moves.Writer.TryWrite(command))return true;
        ClearPlayerPresence();return false;
    }

    private void ClearPlayerPresence(){playerPresence.Clear();presenceName=null;}

    private bool ExpirePlayerPresence()
    {
        if(playerPresence.Command is not {} command)return false;
        if(command.Generation!=SceneRevision || !Entered || TransitionPending){ClearPlayerPresence();return false;}
        if(!playerPresence.IsDue(NowMilliseconds))return false;
        SetCharacterInquiry(CharacterInquiry.PlayerPresence,$"No presence reply for {presenceName}.");
        ClearPlayerPresence();return true;
    }

    private bool ReceivePlayerPresence(byte action,ReadOnlySpan<byte> bytes)
    {
        if(!playerPresence.Sent || playerPresence.Command is not {} command || command.Generation!=SceneRevision ||
            !Entered || TransitionPending || playerPresence.IsDue(NowMilliseconds))return false;
        var name=WorldChat.Text(bytes,16);
        if(!string.Equals(name,presenceName,StringComparison.OrdinalIgnoreCase))return false;
        var suffix=action switch
        {
            241=>" was nowhere to be found.",
            242=>" is online and on the same map.",
            _=>" is online somewhere in this world."
        };
        SetCharacterInquiry(CharacterInquiry.PlayerPresence,char.ToUpperInvariant(name[0])+name[1..]+suffix);
        ClearPlayerPresence();return true;
    }

    private byte[]? DispatchCharacterInquiry(WorldCommand command, RechargedSession session)
    {
        if (!Entered || TransitionPending || HumanVerificationRequired || command.Generation != SceneRevision)
            return null;
        var query = (CharacterInquiry)command.Value;
        if(query==CharacterInquiry.PlayerPresence)
        {
            if(playerPresence.Command!=command || playerPresence.Sent || presenceName is not {} name || CutsceneInputLocked)return null;
            playerPresence.MarkSent(NowMilliseconds);
            return session.FindPlayer(name);
        }
        if (query == CharacterInquiry.MapLocation)
        {
            long now = NowMilliseconds;
            if (pendingMapLocation is {} pending && pending.Scene == SceneRevision && now < pending.Until)
                return null;
            pendingMapLocation = (SceneRevision, now + WorldRequestTimeouts.InteractionMilliseconds);
        }
        return session.CharacterInquiryPacket(query);
    }

    private string? ReadMapLocation(ReadOnlySpan<byte> bytes)
    {
        if (pendingMapLocation is not {} pending || pending.Scene != SceneRevision ||
            pending.Until <= NowMilliseconds || bytes.Length < 9 || bytes[8] != 255) return null;

        var header = new EoSpanReader(bytes[..8]);
        _ = header.ReadNumber(2);
        int channel = header.ReadNumber(2), x = header.ReadNumber(2), y = header.ReadNumber(2);
        var result = new System.Text.StringBuilder($"Channel {channel}\nCoordinates: {x}, {y}");
        var remaining = bytes[9..];
        int players = 0;
        while (!remaining.IsEmpty && players < 10000)
        {
            int end = remaining.IndexOf((byte)255);
            if (end == 0) break;
            var name = WorldChat.Text(end < 0 ? remaining : remaining[..end],32);
            if (name.Length > 0) result.Append('\n').Append(++players).Append(". ").Append(name);
            remaining = end < 0 ? [] : remaining[(end + 1)..];
        }
        pendingMapLocation = null;
        return result.ToString();
    }

    public bool RequestCharacterInquiry(CharacterInquiry query)=>worldWireVersion==RechargedWireVersion.Current0459 &&
        query!=CharacterInquiry.PlayerPresence && Enum.IsDefined(query) && Entered && !TransitionPending && !HumanVerificationRequired &&
        moves.Writer.TryWrite(new(CommandKind.CharacterInquiry,(int)query,Generation:SceneRevision));
    private static string ReputationSummary(ReadOnlySpan<byte> data)
    {
        int muted=EoWire.Number(data[..3]),warnings=EoWire.Number(data.Slice(6,3)),crimes=EoWire.Number(data.Slice(9,3));
        int today=EoWire.Number(data.Slice(12,3)),week=EoWire.Number(data.Slice(15,3)),terms=EoWire.Number(data.Slice(18,3));
        int points=EoWire.Number(data.Slice(21,3)),caught=EoWire.Number(data.Slice(24,3));
        string classification=points switch{>5=>"flagged",>2=>"suspicious",>0=>"reported",_=>"none"};
        return $"Muted total: {muted}\nViolation total: {warnings+crimes} ({warnings} warnings, {crimes} crimes)\n"+
            $"Bot reputation: {points}/9 ({classification})\nCaught: {caught}{(caught>2?" (marked)":"")}\n"+
            $"Reported this week: {week}\nReported today: {today}\nGuide terms: {terms}";
    }

    private bool ReceiveCharacterInquiry(byte action,byte family,ReadOnlySpan<byte> bytes)
    {
        try
        {
            if(family==223 && action is 241 or 242 or 243 && worldWireVersion==RechargedWireVersion.Current0459)
                return ReceivePlayerPresence(action,bytes);
            if(family==202 && action is 36 or 22)return ReceiveClassProgress(action,bytes);
            if((action,family)==(40,217) && worldWireVersion==RechargedWireVersion.Current0459)
            {
                if (ReadMapLocation(bytes) is not {} report) return false;
                CharacterInquiryResult=report;LastInquiry=CharacterInquiry.MapLocation;
            }
            else if((action,family)==(8,216))
            {
                CharacterInquiryResult="Current spawnpoint: "+WorldChat.Text(bytes,256);LastInquiry=CharacterInquiry.Spawn;
            }
            else if((action,family)==(8,51) && bytes.Length>=27)
            {
                CharacterInquiryResult=ReputationSummary(bytes);LastInquiry=CharacterInquiry.Reputation;
            }
            else if((action,family)==(7,102) && bytes.Length>=8)
            {CharacterInquiryResult=$"Weekly kills: {EoWire.Number(bytes.Slice(4,4)):N0}";LastInquiry=CharacterInquiry.Kills;}
            else return false;
        }
        catch(InvalidDataException){return false;}
        PublishCharacterInquiry();
        return true;
    }

    private void SetCharacterInquiry(CharacterInquiry kind,string result)
    {
        LastInquiry=kind;CharacterInquiryResult=result;
        PublishCharacterInquiry();
    }

    private void PublishCharacterInquiry()
    {
        CharacterInquiryRevision++;
        AddChat(new(++chatId,WorldChatChannel.System,"Server",CharacterInquiryResult!));
    }
}
