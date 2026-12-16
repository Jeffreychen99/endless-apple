namespace Endless.Apple.Protocol;

/// <summary>Current page2: the shared 11-byte header, then packed quest-ID shorts.</summary>
public sealed record WorldQuestHistory(IReadOnlyList<int> QuestIds)
{
    public static WorldQuestHistory Parse(ReadOnlySpan<byte> packet)
    {
        // 0x590887 removes 11 bytes, 0x590942 selects page2; 0x6d6dc8
        // repeatedly reads/removes two bytes and resolves the ID from the catalog.
        if(packet.Length<13 || packet[0]!=38 || packet[1]!=57 || EoWire.Number(packet.Slice(2,1))!=2
            || (packet.Length-13)%2!=0 || packet.Length>4109)
            throw new InvalidDataException("Unsupported quest history.");
        var ids=new List<int>();
        for(var offset=13;offset<packet.Length;offset+=2)
        {
            var id=EoWire.Number(packet.Slice(offset,2));
            if(id<=0)throw new InvalidDataException("Invalid completed quest identity.");
            // Preserve server order and repeatable completions; no invented dates,
            // rewards, states or active-objective entries.
            ids.Add(id);
        }
        return new(ids.AsReadOnly());
    }
}
