namespace Endless.Apple.Protocol;

public sealed partial class RechargedWorldState
{
    public WorldSkills? Skills {get;private set;}
    public bool SkillsPending {get;private set;}
    public string? SkillsStatus {get;private set;}
    private long skillsDeadline;
    public bool RequestSkills()
    {
        if(forgettingSkill is not null || DashPending || !Entered || TransitionPending || CutsceneInputLocked || SkillsPending || PreparingSkill is not null)return false;
        if(!moves.Writer.TryWrite(new(CommandKind.Skills,0,Generation:SceneRevision)))return false;
        if(PendingSkillUse is null)SkillUseStatus=null;
        BeginSkillRefreshDiagnostic();
        SkillsPending=true;SkillsStatus="Loading skills…";skillsDeadline=NowMilliseconds+10000;return true;
    }
    private void InterruptSkills()
    {FinishSkillDiagnostic(skillsDiagnostic,"interrupted");InterruptSkillUse();if(SkillsPending){SkillsPending=false;skillsDeadline=0;SkillsStatus="Open Skills to refresh.";}}
    private bool ExpireSkills(long now)
    {
        if(!SkillsPending || now<skillsDeadline)return false;
        FinishSkillDiagnostic(skillsDiagnostic,"timeout");
        SkillsPending=false;skillsDeadline=0;SkillsStatus="Skills did not respond. Refresh to retry.";
        if(PendingSkillUse is not null && castSent)SkillUseStatus="Skill response unconfirmed. Refresh Skills.";return true;
    }
    private bool ApplySkills(ReadOnlySpan<byte> packet)
    {
        try{Skills=WorldSkills.Parse(packet,NowMilliseconds);SkillsStatus=null;SkillRosterConfirmed();FinishSkillDiagnostic(skillsDiagnostic,"confirmed");}
        catch(InvalidDataException){FinishSkillDiagnostic(skillsDiagnostic,"malformed");SkillsStatus="Skills unavailable. Refresh to retry.";if(PendingSkillUse is not null && castSent)SkillUseStatus="Skill response could not be verified. Refresh Skills.";}
        SkillsPending=false;skillsDeadline=0;return true;
    }
}
