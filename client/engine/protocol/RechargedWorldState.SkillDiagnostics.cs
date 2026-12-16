namespace Endless.Apple.Protocol;

public sealed partial class RechargedWorldState
{
    private SkillRequestDiagnostic? dashDiagnostic,skillsDiagnostic;
    public WorldSkillRequestDiagnostic? LastDashDiagnostic=>dashDiagnostic?.Snapshot(NowMilliseconds);
    public WorldSkillRequestDiagnostic? LastSkillRefreshDiagnostic=>skillsDiagnostic?.Snapshot(NowMilliseconds);
    public event Action<WorldSkillRequestDiagnostic>? SkillRequestDiagnosticCompleted;
    private void BeginSkillRefreshDiagnostic()=>skillsDiagnostic=new("skill-refresh",CurrentMapId,SceneRevision,null,NowMilliseconds);
    private void FinishSkillDiagnostic(SkillRequestDiagnostic? diagnostic,string outcome)
    {if(diagnostic?.Finish(outcome,NowMilliseconds)==true)SkillRequestDiagnosticCompleted?.Invoke(diagnostic.Snapshot(NowMilliseconds));}
    private async Task WriteSkillRefreshAsync(Stream stream,RechargedSession session,CancellationToken token)
    {
        skillsDiagnostic?.Writing(NowMilliseconds);
        await stream.WriteAsync(session.RequestSkills(),token);
        skillsDiagnostic?.Written(NowMilliseconds);
        // Queue/write time is distinct from the server response budget.
        if(SkillsPending)skillsDeadline=NowMilliseconds+WorldRequestTimeouts.InteractionMilliseconds;
    }
    private async Task WriteSkillUseAsync(Stream stream,RechargedSession session,byte[] packet,CancellationToken token)
    {
        var dash=DashPending;
        if(dash)dashDiagnostic?.Writing(NowMilliseconds);
        await stream.WriteAsync(packet,token);
        if(dash)
        {dashDiagnostic?.Written(NowMilliseconds);if(DashPending)dashDeadline=NowMilliseconds+7000;}
        else await WriteSkillRefreshAsync(stream,session,token);
    }
}
