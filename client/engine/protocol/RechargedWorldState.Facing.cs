namespace Endless.Apple.Protocol;

public sealed partial class RechargedWorldState
{
    private (int Direction,int Scene,int X,int Y,long Expires)? bufferedFace;
    private (int Direction,long Expires)? queuedFace;
    private int facingGeneration;
    /// <summary>Latest manual turn, independent of HUD refresh and walking readiness.</summary>
    public int? InputFacing=>bufferedFace?.Direction??queuedFace?.Direction??PredictedMovementDirection??Player?.Direction;
    public bool RequestManualFace(int direction)
    {
        if(direction is <0 or >3 || HumanVerificationRequired || !Entered || TransitionPending || CutsceneInputLocked
            || InventoryTransferBusy || EquipmentPending || ItemUsePending || PosturePending
            || Player is not {Hp:>0,Sitting:false,Downed:false})return false;
        CancelManualFacing();
        if(!MovePending)return QueueManualFace(direction,NowMilliseconds+620);
        if(PendingMoveDestination is not {} destination)return false;
        // A released turn still completes after the already-sent step. It never
        // authorizes a walking step, survives neither a correction nor a new move.
        bufferedFace=(direction,SceneRevision,destination.X,destination.Y,NowMilliseconds+620);
        return true;
    }
    /// <summary>Release unsent walking while retaining a turn from this tap.</summary>
    public void ReleaseManualMovement()
        =>CancelMovementIntentCore(preserveGhosting:false,preserveFacing:true);
    private void CancelManualFacing(){bufferedFace=null;queuedFace=null;facingGeneration++;}
    private bool QueueManualFace(int direction,long expires)
    {
        if(!moves.Writer.TryWrite(new(CommandKind.Face,direction,Generation:-1,IntentGeneration:facingGeneration,Expires:expires)))return false;
        queuedFace=(direction,expires);return true;
    }
    private bool TakeManualFace(WorldCommand command)
    {
        if(command.IntentGeneration!=facingGeneration)return false;
        queuedFace=null;
        return NowMilliseconds<command.Expires;
    }
    private void FlushBufferedFace()
    {
        if(queuedFace is {} queued && NowMilliseconds>=queued.Expires)queuedFace=null;
        if(bufferedFace is not {} face)return;
        if(face.Scene!=SceneRevision || NowMilliseconds>=face.Expires || !Entered || TransitionPending
            || HumanVerificationRequired || CutsceneInputLocked || InventoryTransferBusy || EquipmentPending
            || ItemUsePending || PosturePending || Player is not {Hp:>0,Sitting:false,Downed:false})
        {bufferedFace=null;return;}
        if(MovePending)return;
        if(Player is not {} player || (player.X,player.Y)!=(face.X,face.Y)){bufferedFace=null;return;}
        if(QueueManualFace(face.Direction,face.Expires))bufferedFace=null;
    }
}
