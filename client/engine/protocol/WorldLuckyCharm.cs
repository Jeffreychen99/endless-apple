namespace Endless.Apple.Protocol;

/// <summary>Current52167b..521ad9: seven status chars, selected item short, charge short.</summary>
public sealed record WorldLuckyCharm(int ResetHours,int ResetMinutes,int UsesLeft,int ItemId,int Charge,IReadOnlyList<int> Status)
{
    public static WorldLuckyCharm Parse(ReadOnlySpan<byte> packet)
    {
        if(packet.Length!=13 || packet[0]!=2 || packet[1]!=230)throw new InvalidDataException("Unsupported Lucky Charm response.");
        var status=new int[7];for(var i=0;i<7;i++)status[i]=EoWire.Number(packet.Slice(2+i,1));
        return new(status[0],status[1],status[2],EoWire.Number(packet.Slice(9,2)),EoWire.Number(packet.Slice(11,2)),Array.AsReadOnly(status));
    }
}
