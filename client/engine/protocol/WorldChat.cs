using System.Text;

namespace Endless.Apple.Protocol;

public enum WhisperReception { Off, Everyone, Friends }
public enum WorldChatChannel { Local, Whisper, Guild, System, Global, Party, Guide, Announcement, AdminCommand }
public readonly record struct WorldChatFilterPolicy(int Level,int ReplacementMode=3,int MatchMode=0,int GapLimit=2);
public enum WorldChatDelivery { Received, Sending, SentToServer, Failed, Unconfirmed }
public sealed record WorldChatEntry(long Id,WorldChatChannel Channel,string Speaker,string Message,
    WorldChatDelivery Delivery=WorldChatDelivery.Received,string? Recipient=null,int? PlayerId=null)
{
    [System.Text.Json.Serialization.JsonIgnore]
    public string? FilteredMessage {get;init;}
    [System.Text.Json.Serialization.JsonIgnore]
    public string DisplayMessage=>FilteredMessage??Message;
    [System.Text.Json.Serialization.JsonIgnore]
    public DateTime? LocalTime {get;init;}
}
public sealed record WorldChatSubmission(WorldChatChannel Channel,string Message,string? Recipient=null);

/// <summary>Verified current channels, including permission-gated Shadow Guide chat; no classic Talk enum assumptions.</summary>
public static class WorldChat
{
    // A conservative mobile composition limit, not a claim about the server maximum.
    public const int ComposeLimit=128,HistoryLimit=200;
    public static string? Validate(WorldChatSubmission value)
    {
        if(value.Channel is not (WorldChatChannel.Local or WorldChatChannel.Whisper or WorldChatChannel.Guild or WorldChatChannel.Global or WorldChatChannel.Party or WorldChatChannel.Guide or WorldChatChannel.Announcement or WorldChatChannel.AdminCommand))return "Choose a chat channel.";
        if(value.Channel==WorldChatChannel.AdminCommand && (!value.Message.StartsWith('$') || value.Message.Length<2))return "Begin an administrative command with $.";
        if(string.IsNullOrWhiteSpace(value.Message))return "Enter a message.";
        if(value.Message.Length>ComposeLimit)return $"Use at most {ComposeLimit} characters.";
        if(value.Message.Any(c=>c is <' ' or >'~'))return "Use plain letters, numbers and punctuation.";
        if(value.Channel==WorldChatChannel.Whisper && (string.IsNullOrEmpty(value.Recipient) || !ValidPlayerName(value.Recipient)))return "Enter the character's name for Whisper.";
        return null;
    }
    public static string? WhisperPartner(WorldChatEntry entry)=>entry.Channel!=WorldChatChannel.Whisper?null:
        entry.Delivery==WorldChatDelivery.Received?entry.Speaker:entry.Recipient;

    // Recharged chat.ehf uses !name message normally and !message in a named
    // whisper tab. Never carry a previous private recipient into local chat.
    public static string? DesktopLocalCommand(string text)
    {
        if(!text.StartsWith('#'))return null;
        var space=text.IndexOf(' ');
        var command=(space<0?text:text[..space]).ToLowerInvariant();
        return command switch
        {
            "#item" or "#range" or "#npc" or "#shop" or "#craft" or "#find"=>command,
            "#mute" or "#bank" or "#locker" or "#usage" or "#engine" or "#ping" or "#impsoc" or "#guide" or "#g" or "#rep" or "#expsoc" or "#spawn" or "#spawnpoint" or "#kills" or "#server" or "#warmth" or "#readme" or "#weather" or "#stats" or "#st" or "#score" or "#here" or "#chan" or "#ch" or "#pc" or "#loc" or "#location" or "#clearsoc" when space<0=>command,
            _=>null
        };
    }
    public static WorldChatSubmission DesktopSubmission(string input,WorldChatChannel channel,string? whisperRecipient,string? namedTab)
    {
        if(DesktopLocalCommand(input) is not null)return new(WorldChatChannel.Local,input);
        if(input.StartsWith('!'))
        {
            var body=input[1..];
            if(namedTab is not null)return new(WorldChatChannel.Whisper,body.TrimStart(),namedTab);
            var split=body.IndexOf(' ');
            return split<0?new(WorldChatChannel.Whisper,"",body):
                new(WorldChatChannel.Whisper,body[(split+1)..].TrimStart(),body[..split]);
        }
        if(input.StartsWith('~'))return new(WorldChatChannel.Global,input[1..]);
        if(input.StartsWith('&'))return new(WorldChatChannel.Guild,input[1..]);
        return new(channel,input,channel==WorldChatChannel.Whisper?namedTab??whisperRecipient:null);
    }
    internal static bool ValidPlayerName(string name)
    {
        if(name.Length is <1 or >32)return false;
        int letters=0;
        if(!char.IsAsciiLetter(name[0]))return false;
        while(letters<name.Length && (char.IsAsciiLetter(name[letters]) || name[letters]=='-'))letters++;
        return name[letters-1]!='-' && name.Length-letters<=2 && name.AsSpan(letters).IndexOfAnyExceptInRange('0','9')<0;
    }
    internal static byte Action(WorldChatChannel channel)=>channel switch
    {WorldChatChannel.Local=>21,WorldChatChannel.Guild=>1,WorldChatChannel.Whisper=>51,WorldChatChannel.Global=>70,WorldChatChannel.Party=>36,WorldChatChannel.Guide=>180,WorldChatChannel.Announcement=>55,WorldChatChannel.AdminCommand=>21,_=>throw new ArgumentOutOfRangeException(nameof(channel))};
    internal static byte[] Payload(WorldChatSubmission value)
    {
        if(Validate(value) is {} issue)throw new ArgumentException(issue,nameof(value));
        return Encoding.Latin1.GetBytes(value.Channel==WorldChatChannel.Whisper?value.Recipient+'\u00ff'+value.Message:value.Message);
    }
    internal static (WorldChatChannel Channel,string? Name,int? PlayerId,string Message)? Parse(ReadOnlySpan<byte> body)
    {
        if(body.Length<2 || body[1]!=200)return null;
        var data=body[2..];
        if(body[0]==21)
        {
            if(data.Length<3)throw new InvalidDataException("Truncated local chat.");
            var id=EoWire.Number(data[..2]);if(id<=0)throw new InvalidDataException("Invalid chat speaker.");
            return (WorldChatChannel.Local,null,id,Text(data[2..]));
        }
        // Current52bc03 (raw59) is private Shadow Guide chat;52c1e7 (raw11)
        // is a named server notice. Both use name/message FF fields. A received
        // line never grants a permission to send in the Guide channel.
        if(body[0] is 1 or 51 or 70 or 180 or 55 or 12)
        {
            var split=data.IndexOf((byte)255);
            if(split is <1 or >32)throw new InvalidDataException("Invalid chat name field.");
            var message=data[(split+1)..];
            if(!message.IsEmpty && message[^1]==255)message=message[..^1]; // FF field reader also permits a final delimiter.
            return (body[0] switch {1=>WorldChatChannel.Guild,70=>WorldChatChannel.Global,51=>WorldChatChannel.Whisper,180=>WorldChatChannel.Guide,55=>WorldChatChannel.Announcement,_=>WorldChatChannel.System},Text(data[..split],32),null,Text(message));
        }
        // Current wire19/250 are plain system log messages (0x52c657/0x52c6c0).
        if(body[0] is 9 or 22 or 56 or 250)return (WorldChatChannel.System,body[0]==9?"Announcement":"Server",null,Text(data));
        return null;
    }
    internal static IReadOnlyList<(string Speaker,string Message)> ParseBackfill(ReadOnlySpan<byte> packet)
    {
        // 0.4.58 0x52c8f3..0x52cb8c: up to 50 name/message FF pairs,
        // with no header or count. Validate the whole batch before publishing it.
        if(packet.Length<2 || packet.Length>64003 || packet[0]!=38 || packet[1]!=200)
            throw new InvalidDataException("Unsupported global history.");
        var data=packet[2..];var rows=new List<(string,string)>();
        while(!data.IsEmpty)
        {
            if(rows.Count==50)throw new InvalidDataException("Oversized global history.");
            var split=data.IndexOf((byte)255);
            if(split<2 || split>32)throw new InvalidDataException("Invalid history speaker.");
            var speaker=Text(data[..split],32);data=data[(split+1)..];
            split=data.IndexOf((byte)255);if(split<0)split=data.Length;
            if(split<2)throw new InvalidDataException("Invalid history message.");
            var message=Text(data[..split]);rows.Add((speaker,message));
            data=split==data.Length?[]:data[(split+1)..];
        }
        return rows.AsReadOnly();
    }
    internal static string Text(ReadOnlySpan<byte> bytes,int limit=2048)
    {
        if(bytes.Length<1 || bytes.Length>limit || bytes.Contains((byte)255) || bytes.ContainsAnyInRange((byte)0,(byte)31) || bytes.ContainsAnyInRange((byte)127,(byte)159))
            throw new InvalidDataException("Unsupported chat text.");
        return Encoding.Latin1.GetString(bytes);
    }
}
