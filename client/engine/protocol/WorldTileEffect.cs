namespace Endless.Apple.Protocol;

public sealed record WorldTileEffect(int X,int Y,int EffectId)
{
    public static IReadOnlyList<WorldTileEffect> Parse(ReadOnlySpan<byte> packet)
    {
        // Current529469..52961c, raw19/12: repeated X1/Y1/effect2,
        // no count or separator. Parse the whole batch before presentation.
        if(packet.Length<6 || packet.Length>2+64*4 || packet[0]!=22 || packet[1]!=80 || (packet.Length-2)%4!=0)
            throw new InvalidDataException("Unsupported tile effect batch.");
        var effects=new List<WorldTileEffect>((packet.Length-2)/4);
        for(var at=2;at<packet.Length;at+=4)
        {
            var x=EoWire.Number(packet.Slice(at,1));var y=EoWire.Number(packet.Slice(at+1,1));var id=EoWire.Number(packet.Slice(at+2,2));
            if(x>=250 || y>=250 || id<=0)throw new InvalidDataException("Invalid tile effect.");
            effects.Add(new(x,y,id));
        }
        return effects.AsReadOnly();
    }
}
