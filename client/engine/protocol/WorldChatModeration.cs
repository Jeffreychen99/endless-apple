namespace Endless.Apple.Protocol;

/// <summary>Current52d30f mute notification and52cf42 explicit release.</summary>
public sealed record WorldChatModeration(bool Muted,int Minutes=0,string? Moderator=null)
{
    public string Message=>Muted?$"You are muted for {Minutes:N0} minutes by {Moderator}.":"You are no longer muted.";
    public static WorldChatModeration Parse(ReadOnlySpan<byte> packet)
    {
        if(packet.Length<3 || packet[1]!=200)throw new InvalidDataException("Invalid chat moderation.");
        if(packet[0]==24 && packet.Length==3)
        {return new(false);} // Desktop release ignores the one-byte payload.
        if(packet[0]!=31 || packet.Length is <5 or >36)throw new InvalidDataException("Unsupported chat moderation.");
        return new(true,EoWire.Number(packet.Slice(2,2)),WorldChat.Text(packet[4..],32));
    }
}
