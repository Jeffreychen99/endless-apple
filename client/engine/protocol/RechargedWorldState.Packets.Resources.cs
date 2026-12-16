using System.Text;

namespace Endless.Apple.Protocol;

public sealed partial class RechargedWorldState
{
    // Null means unhandled; false remains a handled packet without an applied update.
    private bool? ApplyResourcesPackets(ReadOnlySpan<byte> packet)
    {
        if(packet[1]==237 && packet[0] is 13 or 14 or 22)
        {
            var updates=new Dictionary<int,int>();
            if(packet[0]==13)
            {
                if(packet.Length<4)throw new InvalidDataException("Truncated resource snapshot.");
                var map=EoWire.Number(packet.Slice(2,2));
                var rest=packet[4..];
                while(!rest.IsEmpty)
                {
                    var end=rest.IndexOf((byte)255);
                    if(end!=2)throw new InvalidDataException("Invalid resource snapshot record.");
                    updates[EoWire.Number(rest[..1])]=EoWire.Number(rest.Slice(1,1));rest=rest[3..];
                }
                // Same-map warps carry MapId=0, not a new destination map.
                var destination=PendingTransition is {Kind:2} warp ? warp.MapId : CurrentMapId;
                LastResourceSnapshot=(map,updates.Count,map==destination);
                if(map!=destination)return false;
            }
            else
            {
                // 22/237 is one update (official 0x52153d); 14/237 is a batch.
                if(packet[0]==22 && packet.Length>=4)
                    updates[EoWire.Number(packet.Slice(2,1))]=EoWire.Number(packet.Slice(3,1));
                else
                {
                    if((packet.Length-2)%2!=0)
                    {
                        // Unknown optional resource variants must not disconnect movement or dialogue.
                        UnsupportedResourceUpdate=(packet[0],packet.Length);return false;
                    }
                    for(var i=2;i<packet.Length;i+=2)updates[EoWire.Number(packet.Slice(i,1))]=EoWire.Number(packet.Slice(i+1,1));
                }
            }
            foreach(var (id,amount) in updates)
            {
                ResourceAmounts[id]=amount;
                // Entry snapshots can contain display zeros for harvestable nodes.
                if(amount>0)depletedResources.Remove(id);
                else if(packet[0]!=13)depletedResources.Add(id);
            }
            if(ResourceReceived is {} received)
                received(new(PendingTransition is {Kind:2} resourceWarp?resourceWarp.MapId:CurrentMapId,packet[0],NowMilliseconds,updates));
            return true;
        }
        if(packet[0]==42 && packet[1]==237)
        {
            try
            {
                var reward=WorldHarvestReward.Parse(packet);
                var updated=Inventory?.Add(reward.Descriptor,1,reward.Weight,reward.Capacity);
                if(updated is not null)Inventory=updated;else InventoryUnsupported=true;
                ConfirmedHarvest=reward;ConfirmedPickup=null;PickupStatus=null;Harvest.Cancel();GatheringIssue=null;
                if(updated is not null && ResourceReceived is {} received)
                    received(new(CurrentMapId,packet[0],NowMilliseconds,new Dictionary<int,int>(),reward.ResourceId));
            }
            catch(Exception error)when(error is InvalidDataException or OverflowException)
            {Harvest.Cancel();InventoryUnsupported=true;GatheringIssue="Gathering reward unconfirmed. Reconnect before changing items.";}
            return true;
        }
        try{if(Harvest.Apply(packet,NowMilliseconds)){GatheringIssue=null;return true;}}
        catch(InvalidDataException){Harvest.Cancel();GatheringIssue="Gathering response unavailable. Select the resource again.";return true;}
        return null;
    }
}
