namespace Endless.Apple.Protocol;

public sealed partial class RechargedWorldState
{
    // Current walk packets carry destination coordinates, not an acknowledgement
    // sequence. Keep a short unique path so replies can be reconciled unambiguously.
    public bool PredictLocalMovement {get;init;}
    public bool MovementRecoveryPending {get;private set;}
    public long? PendingMoveAgeMilliseconds=>MovePending?Math.Max(0,NowMilliseconds-lastWalkSent):null;
    public const int PredictedMovementLimit=2;
    public const int LocalStepMilliseconds=WorldMovementTiming.WalkMilliseconds;
    private sealed record PredictedStep(int X,int Y,int Direction,long Sent,bool Continue);
    private readonly List<PredictedStep> predictedSteps=[];
    private Func<int,int,bool>? predictionAllowed,predictionEntryAllowed;
    private long lastWalkSent=long.MinValue/2;
    private long LocalWalkEndsAt=>lastWalkSent+LocalStepMilliseconds;
    private bool wakeOnWalkReady;

    // For movement that requires a fresh decision every tile. Unlike held
    // movement, this schedules no successor input and does not predict steps.
    public bool RequestMoveWithReadyTick(int direction)
    {
        if(!RequestMove(direction))return false;
        wakeOnWalkReady=true;
        return true;
    }

    private int NextTickDelay()
    {
        const int interval=100;
        if(!wakeOnWalkReady || queuedMovementGeneration is not null)return interval;
        // Measure from the actual send, which can be later than the request.
        var remaining=LocalWalkEndsAt-NowMilliseconds;
        if(remaining>0)return (int)Math.Min(interval,remaining);
        wakeOnWalkReady=false;
        return interval;
    }
    private bool LocalWalkPresentationPending=>PredictLocalMovement && NowMilliseconds<LocalWalkEndsAt;
    private int predictionRevision;
    public long? LocalStepStartedMilliseconds {get;private set;}
    public (int X,int Y)? LocalStepOrigin {get;private set;}
    public int MovementCorrectionRevision {get;private set;}
    public int UnconfirmedMovementCount=>predictedSteps.Count;
    public (int X,int Y)? PredictedMovementVia=>predictedSteps.Count>1?(predictedSteps[0].X,predictedSteps[0].Y):null;
    public int? PredictedMovementDirection=>predictedSteps.Count>0?predictedSteps[^1].Direction:null;
    public (int X,int Y)? MovementPosition=>predictedSteps.Count>0?(predictedSteps[^1].X,predictedSteps[^1].Y):Player is {} p?(p.X,p.Y):null;
    private bool MovementWindowAvailable=>!MovePending || PredictLocalMovement && predictedSteps.Count is >0 and <PredictedMovementLimit && predictedSteps[^1].Continue;
    private bool WalkCadenceReady=>NowMilliseconds>=walkAfterDash
        && NowMilliseconds-lastWalkSent>=LocalStepMilliseconds;
    private bool MovementInputAllowed=>bufferedDash is null && !DashPending && !(PendingSkillUse is {} skill && SkillDefinition(skill)?.Mode==WorldSkillUseMode.Dash) && !HumanVerificationRequired && Entered && !TransitionPending && !CutsceneMovementLocked && !CombatTransferBusy
        && !EquipmentPending && !ItemUsePending && !PosturePending && Player is {Hp:>0,Sitting:false,Downed:false};
    public bool CanRequestMovement=>MovementInputAllowed && WalkCadenceReady && queuedMovementGeneration is null && MovementWindowAvailable;
    private WorldActor? predictionSource,predictionDisplay;
    private int displayedPredictionRevision=-1;
    private WorldActor? PredictedDisplayPlayer
    {
        get
        {
            if(Player is not {} player || predictedSteps.Count==0 || player.Hp<=0 || player.Sitting)return Player;
            if(!ReferenceEquals(predictionSource,player) || displayedPredictionRevision!=predictionRevision)
            {
                var step=predictedSteps[^1];predictionSource=player;displayedPredictionRevision=predictionRevision;
                predictionDisplay=player with {X=step.X,Y=step.Y,Direction=step.Direction};
            }
            return predictionDisplay;
        }
    }
    private void RecordPredictedStep(int x,int y,int direction,bool canContinue)
    {
        LocalStepStartedMilliseconds=lastWalkSent;
        LocalStepOrigin=(x-(direction==1?-1:direction==3?1:0),y-(direction==2?-1:direction==0?1:0));
        predictedSteps.Add(new(x,y,direction,lastWalkSent,canContinue));predictionRevision++;
    }
    private int? ReconcilePredictedMovement(int x,int y)
    {
        if(predictedSteps.Count==0)return null;
        var index=predictedSteps.FindIndex(step=>step.X==x && step.Y==y);
        if(index<0)
        {
            ClearPredictedMovement();bufferedFace=null;MovementCorrectionRevision++;CancelMovementIntent();return null;
        }
        var direction=predictedSteps[index].Direction;
        predictedSteps.RemoveRange(0,index+1);predictionRevision++;
        MovePending=predictedSteps.Count>0;
        pendingMoveDestination=MovePending?(predictedSteps[^1].X,predictedSteps[^1].Y):null;
        return direction;
    }
    private void ClearPredictedMovement()
    {
        LocalStepStartedMilliseconds=null;LocalStepOrigin=null;
        if(predictedSteps.Count==0)return;
        predictedSteps.Clear();predictionRevision++;MovePending=false;pendingMoveDestination=null;requestedDirection=null;
    }
    private long? PredictedMovementDeadline=>predictedSteps.Count>0
        ?predictedSteps[0].Sent+(long)WorldRequestTimeouts.Movement.TotalMilliseconds:null;
}
