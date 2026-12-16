namespace Endless.Apple.Protocol;

public sealed record WorldPartyInvitation(int Kind,int PlayerId,string Name,int Generation,int Scene,long Expires)
{
    internal static WorldPartyInvitation Parse(ReadOnlySpan<byte> packet,int generation,int scene,long now)
    {
        // Current52f0f7: mode char, inviter/requester session short, name.
        if(packet.Length is <6 or >37 || packet[0]!=1 || packet[1]!=225)throw new InvalidDataException("Unsupported party invitation.");
        var kind=EoWire.Number(packet.Slice(2,1));var id=EoWire.Number(packet.Slice(3,2));
        if(kind is not (0 or 1) || id<=0)throw new InvalidDataException("Invalid party invitation identity.");
        return new(kind,id,WorldChat.Text(packet[5..],32),generation,scene,now+30000);
    }
}
