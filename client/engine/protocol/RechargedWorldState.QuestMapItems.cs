namespace Endless.Apple.Protocol;

public sealed partial class RechargedWorldState
{
    private int questMapItemId=63003;
    private WorldGroundItem? pendingQuestPickup;
    private bool ApplyQuestMapItems(ReadOnlySpan<byte> packet)
    {
        // Official0458 508e31/50b3b4..50b6b4: FF-separated X char,
        // Y char, item short. 45a87c assigns local IDs63004..64000.
        var parsed=new List<(int X,int Y,int Item)>();
        var rest=packet[2..];
        try
        {
            while(!rest.IsEmpty)
            {
                var end=rest.IndexOf((byte)255);if(end<0)end=rest.Length;
                if(end!=4)throw new InvalidDataException("Invalid quest map item record.");
                var row=rest[..end];var item=EoWire.Number(row[2..4]);
                if(item<=0)throw new InvalidDataException("Invalid quest map item identity.");
                parsed.Add((EoWire.Number(row[..1]),EoWire.Number(row[1..2]),item));
                rest=end<rest.Length?rest[(end+1)..]:[];
            }
            if(parsed.Count>997)throw new InvalidDataException("Too many quest map items.");
        }
        catch(InvalidDataException){GroundItemIssue="Unsupported quest map item list.";return true;}
        foreach(var row in parsed)
        {
            if(++questMapItemId>64000)questMapItemId=63003;
            groundItems[questMapItemId]=new(questMapItemId,row.Item,1,row.X,row.Y){IsQuestItem=true};
        }
        return true;
    }
    private bool ApplyQuestMapItemSpawn(ReadOnlySpan<byte> packet)
    {
        // Official0458 51c6be..51c940: item short, X char, Y char.
        // 63f174 suppresses an existing object at this position before45a87c.
        try
        {
            if(packet.Length!=6)throw new InvalidDataException();
            var item=EoWire.Number(packet.Slice(2,2));
            var x=EoWire.Number(packet.Slice(4,1));var y=EoWire.Number(packet.Slice(5,1));
            if(item<=0 || x>249 || y>249)throw new InvalidDataException();
            if(groundItems.Values.Any(i=>i.X==x && i.Y==y))return true;
            if(++questMapItemId>64000)questMapItemId=63003;
            groundItems[questMapItemId]=new(questMapItemId,item,1,x,y){IsQuestItem=true};
        }
        catch(InvalidDataException){GroundItemIssue="Unsupported quest map item spawn.";}
        return true;
    }
    private void ReconcileQuestPickup(WorldItemAward award)
    {
        if(pendingQuestPickup is not {} item || award.Descriptor.ItemId!=item.ItemId || award.Amount!=1)return;
        // A matching authoritative award settles this sole pending quest pickup;
        // never add inventory again or infer success from a socket write.
        groundItems.Remove(item.Id);pendingQuestPickup=null;
        if(PendingPickup is null || PendingPickup==item.Id)
        {PendingPickup=null;PickupStatus=null;ConfirmedPickup=new(award.Descriptor,item.Id,award.Amount,award.Weight,award.Capacity);Sound(20);}
    }
}
