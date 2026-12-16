namespace Endless.Apple.Protocol;

public sealed partial class RechargedWorldState
{
    private Func<int,(int X,int Y)?>? collectionTarget;
    private WorldCommand? collectionCommand;
    private (int X,int Y,int PlayerX,int PlayerY,int Direction) collectionAt;
    public int CollectionRequestRevision {get;private set;}
    public string? GatheringIssue {get;private set;}
    private bool CollectionReady=>TransferBaseWithoutHarvest && !InventoryTransferBusy && Player is {Sitting:false};
    private (int X,int Y)? AvailableCollection(int id)=>id is >=0 and <=252 && !ResourceDepleted(id)?collectionTarget?.Invoke(id):null;
    public bool RequestCollection(int resource)
    {
        if(!CollectionReady || Harvest.Pending || Player is not {} player || AvailableCollection(resource) is not {} at
            || Math.Abs(at.X-player.X)+Math.Abs(at.Y-player.Y)!=1)return false;
        CancelMovementIntent();
        var command=new WorldCommand(CommandKind.CollectResource,resource,Generation:SceneRevision,IntentGeneration:movementGeneration);
        if(!moves.Writer.TryWrite(command))return false;
        collectionAt=(at.X,at.Y,player.X,player.Y,player.Direction);collectionCommand=command;GatheringIssue=null;
        Harvest.BeginCollection(resource,player,SceneRevision,NowMilliseconds);return true;
    }
    private bool PrepareCollection(WorldCommand command,RechargedSession session,out byte[]? packet)
    {
        packet=null;if(command!=collectionCommand)return false;collectionCommand=null;
        if(!CollectionReady || !Harvest.IsCollection(command.Value) || command.Generation!=SceneRevision || command.IntentGeneration!=movementGeneration
            || Player is not {} player || player.X!=collectionAt.PlayerX || player.Y!=collectionAt.PlayerY || player.Direction!=collectionAt.Direction
            || AvailableCollection(command.Value)!=(collectionAt.X,collectionAt.Y)
            || Math.Abs(collectionAt.X-player.X)+Math.Abs(collectionAt.Y-player.Y)!=1)
        {if(Harvest.IsCollection(command.Value))Harvest.Cancel();return false;}
        packet=session.CollectResource(command.Value);return true;
    }
}
