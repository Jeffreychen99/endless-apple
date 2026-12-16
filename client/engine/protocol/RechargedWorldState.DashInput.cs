namespace Endless.Apple.Protocol;

public sealed partial class RechargedWorldState
{
    private readonly record struct BufferedDashIntent(int Id,int Scene,int X,int Y,long Expires,WorldSkillUse Definition);
    private BufferedDashIntent? bufferedDash;
    private void CancelBufferedDash(string reason)
    {bufferedDash=null;DashOutcome=WorldActionOutcome.Canceled;SkillUseStatus=reason;}
    private bool BufferDash(int id)
    {
        if((PendingMoveDestination??(Player is {} p?(p.X,p.Y):null)) is not {} destination)return false;
        CancelMovementIntent();
        bufferedDash=new(id,SceneRevision,destination.X,destination.Y,NowMilliseconds+WorldRequestTimeouts.BufferedDashMilliseconds,SkillDefinition(id)!);
        DashOutcome=WorldActionOutcome.Queued;
        SkillUseStatus="Finishing step before Dash…";
        return true;
    }
    // A fast acknowledgement cannot end a still-visible walking segment.
    // Wake the sole writer exactly at the local phase boundary, not the next100ms tick.
    private long? BufferedDashDue=>bufferedDash is not null && !MovePending && PredictLocalMovement
        ?LocalWalkEndsAt:null;
    private void FlushBufferedDash()
    {
        if(bufferedDash is not {} dash)return;
        if(dash.Scene!=SceneRevision || NowMilliseconds>=dash.Expires || !Entered || TransitionPending
            || HumanVerificationRequired || CutsceneInputLocked || Player is not {Hp:>0,Sitting:false,Downed:false})
        {CancelBufferedDash("Dash canceled before movement completed.");return;}
        if(MovePending || LocalWalkPresentationPending)return;
        bufferedDash=null;
        if(Player is not {} player || (player.X,player.Y)!=(dash.X,dash.Y)){CancelBufferedDash("Dash canceled after position changed.");return;}
        // Re-evaluate resources, facing, terrain and ownership from the confirmed
        // arrival. Never send Dash from the pre-step origin or replay a timeout.
        if(SkillDefinition(dash.Id)!=dash.Definition){CancelBufferedDash("Skill changed. Choose it again.");return;}
        if(!RequestSkill(dash.Id))
        {
            if(CanUseSkill(dash.Id))bufferedDash=dash;
            else CancelBufferedDash(SkillUnavailableReason(dash.Id)??"Dash unavailable.");
        }
    }
}
