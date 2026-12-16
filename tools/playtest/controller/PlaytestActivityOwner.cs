namespace Endless.Apple.Playtest;

/// <summary>Single-loop activity ownership. Persistent health/history/configuration stay with the session.
/// Terminal replies retain combat metrics until the next Begin; only command intent is released.</summary>
internal sealed class PlaytestActivityOwner
{
    public PlaytestCommand? Command {get;private set;}
    public PlaytestActivityKind Kind=>Recovery.Active?PlaytestActivityKind.Recovery:Command is null?PlaytestActivityKind.Idle:
        Mining.Sequence?PlaytestActivityKind.Mining:Command.MiningLure?PlaytestActivityKind.Baiting:
        Command.Op=="fight"?PlaytestActivityKind.Combat:Command.Op=="walk"?PlaytestActivityKind.Movement:PlaytestActivityKind.Interaction;
    public PlaytestMovementActivity Movement {get;}=new();
    public PlaytestMiningActivity Mining {get;}=new();
    public PlaytestCombatActivity Combat {get;}=new();
    public PlaytestRecoveryActivity Recovery {get;}=new();
    public PlaytestLootActivity Loot {get;}=new();
    public void Begin(PlaytestCommand command,bool mining=false)
    {
        if(Command is not null || Recovery.Active)throw new InvalidOperationException("Another activity owns the controller.");
        Command=command;Mining.Sequence=mining;Movement.Reset();Combat.Reset();Mining.SideCheckedAt=0;
    }
    public void Advance(PlaytestCommand next)
    {
        var current=Command??throw new InvalidOperationException("No activity to advance.");
        if((next with {Op=current.Op})!=current || !(current.GroundCollection && current.Op=="walk" && next.Op=="pickup"
            || Mining.Sequence && (current.Op=="walk" && next.Op=="face" || current.Op=="face" && next.Op=="gather")))
            throw new InvalidOperationException("Invalid activity handoff.");
        Command=next;Movement.ExpectedX=Movement.ExpectedY=null;
    }
    public void RetargetMining(PlaytestCommand next)
    {
        if(!Mining.Sequence || Command is not {Op:"walk"} current || (next with {X=current.X,Y=current.Y,Direction=current.Direction})!=current)
            throw new InvalidOperationException("Mining retarget must preserve command and node identity.");
        Command=next;
    }
    public void RetargetHeldFight(PlaytestCommand next)
    {
        if(Command is not {Op:"fight",HoldPosition:true,HuntContinuation:true} current || Combat.Attacks!=0
            || next.Target is null || (next with {Target=current.Target})!=current)
            throw new InvalidOperationException("Only an unstarted held fight may select a blocking creature.");
        Command=next;
    }
    public void Complete(){Command=null;Mining.Sequence=false;Movement.ExpectedX=Movement.ExpectedY=null;}
    public void BeginRecovery(bool requireRest,bool awaitResources)
    {Complete();Loot.End();Recovery.Begin(requireRest,awaitResources);}
}
internal sealed class PlaytestMovementActivity
{
    public int OriginX,OriginY,Reversals,FilterReports,StepOriginX,StepOriginY;
    public int? Direction,ExpectedX,ExpectedY;
    public long StepRequestedAt;
    public (int X,int Y)[]? TravelThreats;
    public void Reset(){OriginX=OriginY=Reversals=FilterReports=StepOriginX=StepOriginY=0;Direction=ExpectedX=ExpectedY=null;StepRequestedAt=0;TravelThreats=null;}
}
internal sealed class PlaytestMiningActivity
{
    public bool Sequence;
    public long SideCheckedAt;
    public PlaytestMiningRoute Route {get;}=new();
}
internal sealed class PlaytestCombatActivity
{
    public int Damage,LargestHit,Attacks;
    public int? Definition;
    public bool Death,OwnKillingBlow;
    public long NextDiagnostic,NextKiteAttack,NextPrimaryCheck;
    public bool CloseShotUsed;
    public (int Distance,long PreviousHit,long SentAt)? PendingBowSample;
    public HuntProgressWatch Watch {get;}=new();
    public void Reset(){Damage=LargestHit=Attacks=0;Definition=null;Death=OwnKillingBlow=CloseShotUsed=false;PendingBowSample=null;NextDiagnostic=NextKiteAttack=NextPrimaryCheck=0;Watch.Reset(0,0,0,null);}
}
internal sealed class PlaytestLootActivity
{
    public int? Reserve {get;private set;}
    public void Begin(int reserve)=>Reserve=reserve;
    public void End()=>Reserve=null;
}
internal sealed class PlaytestRecoveryActivity
{
    public bool Active {get;private set;}
    public bool RequireRest,AwaitResources,UseTravelDash,TravelDashInFlight;
    public long SafeSince,DiagnosticAt,NextStep,NoticeAt;
    public int PlanCount,NoRouteCount;
    public double PlanMilliseconds;
    public (int Source,int Destination)? Exit;
    public MiningRestRoute? RestTarget;
    public (int X,int Y)? Destination;
    public (int Map,int Id)? Target;
    public (int Map,int X,int Y,int NextX,int NextY,long Sent)? Step;
    public void Begin(bool requireRest,bool awaitResources)
    {Active=true;RequireRest=requireRest;AwaitResources=awaitResources;UseTravelDash=TravelDashInFlight=false;SafeSince=DiagnosticAt=NextStep=NoticeAt=0;Exit=null;RestTarget=null;Destination=null;Step=null;PlanCount=NoRouteCount=0;PlanMilliseconds=0;}
    public void End(){Active=false;RequireRest=AwaitResources=UseTravelDash=TravelDashInFlight=false;SafeSince=0;Exit=null;RestTarget=null;Destination=null;Target=null;Step=null;}
}

internal enum PlaytestActivityKind {Idle,Movement,Mining,Baiting,Combat,Interaction,Recovery}
