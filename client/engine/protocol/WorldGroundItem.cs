namespace Endless.Apple.Protocol;

public sealed record WorldGroundItem(int Id, int ItemId, int Amount, int X, int Y)
{
    public bool IsQuestItem {get;init;}
    public long? AppearedMilliseconds {get;init;}
    public static IReadOnlyList<WorldGroundItem> ParseAppearance(ReadOnlySpan<byte> packet)
    {
        // Current 0x50a1f5..0x50a557: UID + descriptor + amount + X/Y.
        // Token reader 0x4f8764 returns the final remainder even without FF.
        if (packet.Length < 2 || packet[0] != 13 || packet[1] != 100)
            throw new InvalidDataException("Unexpected ground item appearance.");
        var items = new List<WorldGroundItem>();
        var rest = packet[2..];
        while (!rest.IsEmpty)
        {
            var end = rest.IndexOf((byte)255);
            if (end < 0) end = rest.Length;
            if (end != 17) throw new InvalidDataException("Unsupported ground item record.");
            var row = rest[..end];
            WorldGroundItem parsed;
            try { parsed = Read(row, false); }
            catch (InvalidDataException firstLayoutError)
            {
                // Current servers can also send descriptor-first appearance rows,
                // matching the established 17/100 drop layout. Both layouts must
                // validate completely before an item enters the shared world.
                try { parsed = Read(row, true); }
                catch (InvalidDataException)
                {
                    throw new InvalidDataException($"Unsupported ground item layout: firstId={EoWire.Number(row[..2])}, firstItem={EoWire.Number(row.Slice(2,2))}, alternateId={EoWire.Number(row.Slice(10,2))}; {firstLayoutError.Message}");
                }
            }
            items.Add(parsed);
            if (items.Count > 2048) throw new InvalidDataException("Too many ground items.");
            rest = end == rest.Length ? [] : rest[(end + 1)..];
        }
        return items;
    }

    public static WorldGroundItem ParseDrop(ReadOnlySpan<byte> packet)
    {
        // Current 0x51b9c6: descriptor first, UID at 11, amount at 13, X/Y at 16/17.
        // Optional owner information follows the 17-byte core.
        if (packet.Length < 19 || packet[0] != 17 || packet[1] != 100)
            throw new InvalidDataException("Truncated ground item drop.");
        return Read(packet[2..19], true);
    }

    private static WorldGroundItem Read(ReadOnlySpan<byte> data, bool descriptorFirst)
    {
        var id = EoWire.Number(data.Slice(descriptorFirst ? 10 : 0, 2));
        var item = ItemDescriptor.Parse(data.Slice(descriptorFirst ? 0 : 2, 10)).ItemId;
        var amount = EoWire.Number(data.Slice(12, 3));
        var x = EoWire.Number(data.Slice(15, 1));
        var y = EoWire.Number(data.Slice(16, 1));
        // The official map-item constructor accepts UID0 (63dc40..63dcc1);
        // Atlantis ground spawns use it. Negative/invalid wire numbers still fail.
        if (id < 0) throw new InvalidDataException("Invalid ground item identity.");
        if (item <= 0) throw new InvalidDataException("Invalid ground item type.");
        if (amount <= 0) throw new InvalidDataException("Invalid ground item quantity.");
        if (x > 249 || y > 249) throw new InvalidDataException("Invalid ground item location.");
        return new(id, item, amount, x, y);
    }
}
