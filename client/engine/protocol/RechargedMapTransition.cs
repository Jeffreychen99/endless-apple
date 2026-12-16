namespace Endless.Apple.Protocol;

/// <summary>Verified current-client warp request (3/216); never a local teleport command.</summary>
public sealed record RechargedMapTransition(int Kind, int MapId, int RevisionLow, int RevisionHigh, int FileSize)
{
    [System.Text.Json.Serialization.JsonIgnore]
    public int SessionId { get; init; }

    public static RechargedMapTransition Parse(ReadOnlySpan<byte> packet)
    {
        // Official 0x46feec: type zero acknowledges a same-map transition;
        // type two validates the destination's revisions and length before accepting it.
        if (packet.Length < 3 || packet[0] != 3 || packet[1] != 216)
            throw new InvalidDataException("Invalid map transition request.");
        var data = packet[2..];
        var kind = EoWire.Number(data[..1]);
        if (kind == 0 && data.Length == 1) return new(0, 0, 0, 0, 0);
        if (kind != 2 || data.Length != 12)
            throw new InvalidDataException("Unsupported map transition request.");
        var map = EoWire.Number(data.Slice(1, 2));
        var low = EoWire.Number(data.Slice(3, 2));
        var high = EoWire.Number(data.Slice(5, 2));
        var size = EoWire.Number(data.Slice(7, 3));
        var session = EoWire.Number(data.Slice(10, 2));
        if (map <= 0 || size < 135)
            throw new InvalidDataException("Invalid destination map metadata.");
        return new(kind, map, low, high, size) { SessionId = session };
    }

    public void ValidateCompletion(ReadOnlySpan<byte> packet)
    {
        // 0x54c18d: types 2/3 have a 17-byte map header. Remaining fields
        // describe map effects/objects, not the player's authoritative position.
        if (packet.Length < 3 || packet[0] != 22 || packet[1] != 216)
            throw new InvalidDataException("Invalid map transition completion.");
        var kind = EoWire.Number(packet.Slice(2, 1));
        if (Kind == 0 && kind is 0 or 1) return;
        if (Kind != 2 || kind is not (2 or 3) || packet.Length < 19
            || EoWire.Number(packet.Slice(3, 2)) != MapId)
            throw new InvalidDataException("Map completion does not match the requested destination.");
        foreach (var (offset,width) in new[]{(5,1),(6,1),(7,1),(8,2),(10,2),(12,1),(13,1),(14,1),(15,1),(16,1),(17,1),(18,1)})
            _ = EoWire.Number(packet.Slice(offset,width));
    }
}
