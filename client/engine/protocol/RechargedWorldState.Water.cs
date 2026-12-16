namespace Endless.Apple.Protocol;

public sealed record WorldWaterSource(int X,int Y,int Mode,string Name,int Scene);

public sealed partial class RechargedWorldState
{
    private enum WaterStage { None, Opening, AwaitingSource, Choosing, Starting, AwaitingApproval, Filling, AwaitingResult }
    public Func<int,int,bool>? CanFillWater {get;set;}
    public Func<int,bool>? FillableContainer {get;set;}
    public bool WaterPending=>waterStage!=WaterStage.None;
    public bool WaterChoosing=>waterStage==WaterStage.Choosing;
    public long? WaterFillRemaining=>waterStage==WaterStage.Filling?Math.Max(0,waterDue-NowMilliseconds):null;
    public WorldWaterSource? WaterSource {get;private set;}
    public string? WaterStatus {get;private set;}
    public WorldWaterFill? WaterResult {get;private set;}
    private WaterStage waterStage;
    private int waterX,waterY,waterScene,waterMode,waterContext,waterHp;
    private long waterDeadline,waterDue;
    private WorldInventory? waterInventory;
    private ItemDescriptor? waterBucket;
    private bool WaterSent=>waterStage>=WaterStage.AwaitingApproval;

    public bool CanFillContainer(int itemId)=>FillableContainer?.Invoke(itemId)??itemId==46;
    public bool RequestWaterSource(int x,int y)=>QueueWater(x,y,null);
    public bool RequestWaterFill(int x,int y,ItemDescriptor bucket)=>QueueWater(x,y,bucket);
    private bool QueueWater(int x,int y,ItemDescriptor? bucket)
    {
        if(WaterPending || HumanVerificationRequired || !TransferReady || InventoryTransferBusy || Player is not {Sitting:false} p
            || CanFillWater?.Invoke(x,y)!=true || Math.Abs(p.X-x)+Math.Abs(p.Y-y)!=1
            || Inventory is not {} bag || bucket is not null && !OwnedWaterContainer(bag,bucket))return false;
        CancelMovementIntent();WaterResult=null;WaterSource=null;waterInventory=bucket is null?null:bag;waterBucket=bucket;
        waterX=x;waterY=y;waterScene=SceneRevision;waterHp=p.Hp;
        waterStage=WaterStage.Opening;waterDeadline=NowMilliseconds+10000;WaterStatus="Opening water source…";return true;
    }
    private bool OwnedWaterContainer(WorldInventory bag,ItemDescriptor bucket)=>
        CanFillContainer(bucket.ItemId) && bag.Entries.Any(e=>e.Descriptor==bucket && e.Amount>0);
    public bool BeginWaterFill(WorldWaterSource source,ItemDescriptor bucket)
    {
        if(!WaterChoosing || !ReferenceEquals(WaterSource,source) || source.Scene!=SceneRevision ||
            HumanVerificationRequired || InventoryUnsupported || Inventory is not {} bag || !OwnedWaterContainer(bag,bucket) ||
            Player is not {Hp:>0,Sitting:false,Downed:false} player || player.Hp<waterHp ||
            TransitionPending || MovePending || CanFillWater?.Invoke(source.X,source.Y)!=true || Math.Abs(player.X-source.X)+Math.Abs(player.Y-source.Y)!=1)return false;
        waterBucket=bucket;waterInventory=bag;StartWater();return true;
    }
    public bool CloseWaterSource()
    {
        if(!WaterChoosing)return false;
        StopWater(null,false);return true;
    }
    private void StartWater()
    {waterStage=WaterStage.Starting;waterDeadline=NowMilliseconds+10000;WaterStatus="Filling one container…";}
    private void StopWater(string? message,bool uncertain)
    {if(uncertain)InventoryUnsupported=true;waterStage=WaterStage.None;waterInventory=null;waterBucket=null;WaterSource=null;WaterStatus=message;}
    private static bool SameWaterInventory(WorldInventory current,WorldInventory baseline)=>
        ReferenceEquals(current,baseline) || current.Entries.SequenceEqual(baseline.Entries);
    private async Task TickWater(Stream stream,RechargedSession session,CancellationToken token)
    {
        if(!WaterPending)return;
        if(SceneRevision!=waterScene || Player is not {Hp:>0,Sitting:false,Downed:false} p || MovePending || TransitionPending
            || p.Hp<waterHp || Math.Abs(p.X-waterX)+Math.Abs(p.Y-waterY)!=1 || NowMilliseconds>=waterDeadline
            || HumanVerificationRequired || waterBucket is not null && (InventoryUnsupported || Inventory is null || waterInventory is null || !SameWaterInventory(Inventory,waterInventory)))
        {StopWater(WaterSent?"Water filling interrupted. Reconnect before changing items.":"Water source closed.",WaterSent);return;}
        if(waterStage==WaterStage.Opening)
        {waterStage=WaterStage.AwaitingSource;await stream.WriteAsync(session.OpenWaterSource(waterX,waterY),token);}
        else if(waterStage==WaterStage.Starting)
        {waterStage=WaterStage.AwaitingApproval;waterDeadline=NowMilliseconds+10000;await stream.WriteAsync(session.FillWaterContainer(waterMode,waterContext,waterBucket!.ItemId,false),token);}
        else if(waterStage==WaterStage.Filling && NowMilliseconds>=waterDue)
        {waterStage=WaterStage.AwaitingResult;waterDeadline=NowMilliseconds+10000;await stream.WriteAsync(session.FillWaterContainer(waterMode,waterContext,waterBucket!.ItemId,true),token);}
    }
    private bool ApplyWater(ReadOnlySpan<byte> packet)
    {
        if(packet[1]!=237 || !WaterPending)return false;
        try
        {
            if(packet[0]==36 && waterStage==WaterStage.AwaitingSource)
            {
                // Windows 524237 family branch, raw 28/61: mode char, context int and display title.
                if(packet.Length<7)throw new InvalidDataException();
                waterMode=EoWire.Number(packet.Slice(2,1));waterContext=EoWire.Number(packet.Slice(3,4));
                if(waterMode!=1)throw new InvalidDataException("Not a water source.");
                if(waterBucket is not null)StartWater();
                else
                {
                    WaterSource=new(waterX,waterY,waterMode,WorldChat.Text(packet[7..],80),waterScene);
                    waterStage=WaterStage.Choosing;waterDeadline=long.MaxValue;WaterStatus=null;
                }
                return true;
            }
            if(packet[0]==3 && waterStage==WaterStage.AwaitingApproval)
            {
                // Current522d53: approval char + replacement challenge int.
                if(packet.Length!=7)throw new InvalidDataException();
                var approval=EoWire.Number(packet.Slice(2,1));
                if(approval==0){StopWater("Water filling was declined.",false);return true;}
                if(approval!=1)throw new InvalidDataException();
                waterContext=EoWire.Number(packet.Slice(3,4));waterDue=NowMilliseconds+5000;
                waterStage=WaterStage.Filling;waterDeadline=waterDue+10000;return true;
            }
            if(packet[0]==41 && waterStage==WaterStage.AwaitingResult)
            {
                var result=WorldWaterFill.Parse(packet);
                if(waterBucket is null || Inventory is null || waterInventory is null
                    || !SameWaterInventory(Inventory,waterInventory))throw new InvalidDataException("Water inventory changed.");
                var updated=result.Apply(Inventory,waterBucket);
                Inventory=updated;WaterResult=result;
                StopWater("Filled one water container.",false);return true;
            }
        }
        catch(InvalidDataException){StopWater("Water reply unverified. Reconnect before changing items.",WaterSent);return true;}
        return false;
    }
}
