namespace Endless.Apple.Protocol;

public sealed partial class RechargedWorldState
{
    public int WorldRefreshRequestsSent {get;private set;}
    public bool WorldRefreshPending {get;private set;}
    public const int WorldRefreshCooldownMilliseconds=10000;
    public int WorldRefreshCooldownRemainingMilliseconds=>(int)Math.Clamp(nextWorldRefresh-NowMilliseconds,0,WorldRefreshCooldownMilliseconds);
    private long nextWorldRefresh;
    private bool awaitingRefreshActor;
    public bool RequestWorldRefresh()
    {
        if(!TransferBaseReady || InventoryTransferBusy || WorldRefreshPending || NowMilliseconds<nextWorldRefresh)return false;
        if(!moves.Writer.TryWrite(new(CommandKind.WorldRefresh,0,Generation:SceneRevision)))return false;
        WorldRefreshPending=true;nextWorldRefresh=NowMilliseconds+WorldRefreshCooldownMilliseconds;return true;
    }
    // The send is observable, but is not an acknowledgement or a fabricated snapshot.
    private byte[]? PrepareWorldRefresh(WorldCommand command,RechargedSession session)
    {
        if(!WorldRefreshPending)return null;
        WorldRefreshPending=false;
        return command.Generation==SceneRevision && TransferBaseReady && !InventoryTransferBusy
            ?session.RequestWorldRefresh():null;
    }

    private bool ReceiveWorldRefresh(byte action,ReadOnlySpan<byte> body)
    {
        try
        {
            if(action==27)
            {
                if(body.Length!=1 || PendingTransition is not null)return false;
                int flags=EoWire.Number(body);
                if(flags>3)return false;
                // The official refresh clears the actor list and rebuilds it from
                // subsequent appearances. Quest-local floor items survive unless bit 0 is set.
                transitionPlayer=Player??transitionPlayer;
                actors.Clear();playerPresences.Clear();
                foreach(var id in npcs.Values.Where(n=>!n.MapLocal).Select(n=>n.Id).ToArray())npcs.Remove(id);npcPresences.Clear();
                foreach(var item in groundItems.Values.Where(i=>(flags&1)!=0 || !i.IsQuestItem).ToArray())
                    groundItems.Remove(item.Id);
                ClearDevices();ClearAppearanceRecovery();ClearPredictedMovement();CancelMovementIntent();
                MovePending=false;pendingMoveDestination=null;requestedDirection=null;
                ClearFishingRequest();FishingStatus=null;
                ClearWorldEffects();awaitingRefreshActor=awaitingMapPlayer=true;missingPlayers=[playerId];
                return true;
            }
            if(action==21)
            {
                if(body.Length!=2)return false;
                int x=EoWire.Number(body[..1]),y=EoWire.Number(body[1..]);
                if(x>249 || y>249)return false;
                ApplyRefreshPosition(playerId,x,y);return true;
            }
            // The desktop reader accepts groups of four bytes and a final terminator.
            if(!body.IsEmpty && body[^1]==255)body=body[..^1];
            if(body.Length%4!=0)return false;
            var updates=new List<(int Id,int X,int Y)>();
            var r=new EoSpanReader(body);
            while(r.Remaining>0)
            {
                int id=r.ReadNumber(2),x=r.ReadNumber(1),y=r.ReadNumber(1);
                if(id<=0 || x>249 || y>249)return false;
                updates.Add((id,x,y));
            }
            foreach(var (id,x,y) in updates)ApplyRefreshPosition(id,x,y);
            return true;
        }
        catch(InvalidDataException){return false;}
    }

    private void ApplyRefreshPosition(int id,int x,int y)
    {
        if(!actors.TryGetValue(id,out var actor))return;
        ApplyAuthoritativePosition(actor,actor with {X=x,Y=y});
    }

    private void ApplyAuthoritativePosition(WorldActor before,WorldActor updated)
    {
        actors[updated.Id]=updated;
        if(updated.Id!=playerId)return;
        if(MovePending || predictedSteps.Count>0 || before.X!=updated.X || before.Y!=updated.Y)
        {
            ClearPredictedMovement();CancelMovementIntent();MovementCorrectionRevision++;
            MovePending=false;requestedDirection=null;pendingMoveDestination=null;
        }
        PruneOutOfRangeGroundItems(updated.X,updated.Y);
    }
}
