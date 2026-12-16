namespace Endless.Apple.Protocol;

public sealed partial class RechargedWorldState
{
    private (int Direction,int Generation)? heldMovement;
    private bool HeldMovementAllowed=>MovementInputAllowed && QuestDialogue is null;
    /// <summary>One sampled continuation, not a repeating input source. Release invalidates it.</summary>
    public void MaintainHeldMovement(int direction)
    {
        if(!PredictLocalMovement || direction is <0 or >3 || !HeldMovementAllowed)return;
        if(heldMovement is {} old && old==(direction,movementGeneration))return;
        heldMovement=(direction,movementGeneration);
        // Wake the sole writer without consuming or dispatching another walk.
        if(!moves.Writer.TryWrite(new(CommandKind.HeldMovementWake,0)))heldMovement=null;
    }
    private void FlushHeldMovement()
    {
        if(heldMovement is not {} held)return;
        if(held.Generation!=movementGeneration || !HeldMovementAllowed){heldMovement=null;return;}
        if(!CanRequestMovement)return;
        heldMovement=null;
        RequestMove(held.Direction);
    }
    private long? HeldMovementDue=>heldMovement is {} held && held.Generation==movementGeneration
        && HeldMovementAllowed && queuedMovementGeneration is null && MovementWindowAvailable
        ?Math.Max(walkAfterDash,LocalWalkEndsAt):null;
}
