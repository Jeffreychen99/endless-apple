using Endless.Apple.Protocol;
namespace Endless.Apple.World;

public readonly record struct ScenePosition(double X, double Y);

/// <summary>Interpolates remote motion and bounded sent local steps; never changes server state.</summary>
public sealed class WorldMotion
{
    private sealed record Move(ScenePosition From, ScenePosition To, double Started, double Duration, double CycleStarted,
        ScenePosition? Via=null,double GaitDistance=0,bool Anticipated=false,ScenePosition? BeforeVia=null,bool Dash=false);
    private readonly Dictionary<(bool Npc,int Id),Move> moves = new();
    private readonly HashSet<(bool,int)> present=[];
    private readonly List<(bool Npc,int Id)> removed=[];
    public const double StepSeconds = 0.25;
    private sealed record DashStart(WorldDashPresentation Event,ScenePosition From,ScenePosition? BeforeVia);
    private readonly Dictionary<int,DashStart> dashStarts=[];
    /// <summary>Capture the visible walk position before a Dash endpoint replaces the snapshot.</summary>
    public void PrepareDashes(IReadOnlyList<WorldActor> actors,double seconds,long now)
    {
        for(var i=0;i<actors.Count;i++)
        {
            var actor=actors[i];
            if(!DashTrailPresentation.TryGet(actor,now,out _,out _))continue;
            var dash=actor.DashPresentation!;
            if(dashStarts.TryGetValue(actor.Id,out var retained) && retained.Event==dash)continue;
            var origin=new ScenePosition(dash.FromX,dash.FromY);var from=origin;ScenePosition? bend=null;
            if(moves.TryGetValue((false,actor.Id),out _))
            {
                var time=seconds-(now-dash.StartedMilliseconds)/1000.0;
                var visible=Position(false,actor.Id,time);
                if(Distance(visible,origin)<=RechargedWorldState.PredictedMovementLimit+.001)
                {
                    from=visible;
                    if(from.X!=origin.X && from.Y!=origin.Y) bend=WalkingEdge(false,actor.Id,time)?.To;
                }
            }
            dashStarts[actor.Id]=new(dash,from,bend);
        }
    }
    private int? localId;
    private bool localMoving=true;
    public void SetLocalIntent(int? id,bool moving,double seconds)
    {
        localId=id;localMoving=moving;
        // Releasing cancels input, not the distance already sent to the server.
        // Keep this segment's speed and gait; compressing it into a fixed80ms
        // creates a visible scurry, especially with two predicted tiles.
    }
    public int? MovingDirection(bool npc,int id,double seconds)
    {
        if(!moves.TryGetValue((npc,id),out var move) || seconds>=move.Started+move.Duration)return null;
        var position=Position(npc,id,seconds);
        var travelled=Travelled(move,seconds);
        var target=move.BeforeVia is {} first && travelled<Distance(move.From,first)-.0001?first:
            move.Via is {} via && travelled<Distance(move.From,move.BeforeVia??move.From)+Distance(move.BeforeVia??move.From,via)-.0001?via:move.To;
        var dx=target.X-position.X;var dy=target.Y-position.Y;
        return Math.Abs(dx)+Math.Abs(dy)<.0001?null:Math.Abs(dx)>Math.Abs(dy)?dx<0?1:3:dy<0?2:0;
    }
    private static double Distance(ScenePosition a,ScenePosition b)=>Math.Abs(a.X-b.X)+Math.Abs(a.Y-b.Y);

    /// <summary>The ground edge currently being traversed, including a retained corner segment.</summary>
    internal (ScenePosition From,ScenePosition To,double Progress)? WalkingEdge(bool npc,int id,double seconds)
    {
        if(MovingDirection(npc,id,seconds) is not {} direction)return null;
        var position=Position(npc,id,seconds);
        var horizontal=direction is 1 or 3;
        var coordinate=horizontal?position.X:position.Y;
        var start=direction is 0 or 3?Math.Floor(coordinate):Math.Ceiling(coordinate);
        var end=start+(direction is 0 or 3?1:-1);
        var from=horizontal?new ScenePosition(start,position.Y):new ScenePosition(position.X,start);
        var to=horizontal?new ScenePosition(end,position.Y):new ScenePosition(position.X,end);
        return (from,to,Math.Abs(coordinate-start));
    }

    internal void ResetPlayer(int id){moves.Remove((false,id));dashStarts.Remove(id);}
    private Dictionary<int,long>? positionRevisions;
    internal void ApplyPositionCorrection(WorldActor actor)
    {
        if(actor.PositionRevision==0 || positionRevisions?.GetValueOrDefault(actor.Id)==actor.PositionRevision)return;
        (positionRevisions??=[])[actor.Id]=actor.PositionRevision;
        ResetPlayer(actor.Id);
    }

    public void Update(IEnumerable<(bool Npc,int Id,int X,int Y)> entities, double seconds, (int X,int Y)? localDestination=null,(int X,int Y)? localVia=null,bool predictedLocal=false,double? localStepStarted=null)
    {
        if (!double.IsFinite(seconds)) throw new ArgumentOutOfRangeException(nameof(seconds));
        present.Clear();
        if(entities is IReadOnlyList<(bool Npc,int Id,int X,int Y)> list)
        {
            for(var i=0;i<list.Count;i++)UpdateEntity(list[i]);
        }
        else
        {
            foreach(var entity in entities)UpdateEntity(entity);
        }
        removed.Clear();
        foreach(var key in moves.Keys)if(!present.Contains(key))removed.Add(key);
        foreach(var key in removed){moves.Remove(key);if(!key.Npc){dashStarts.Remove(key.Id);positionRevisions?.Remove(key.Id);}}
        removed.Clear();present.Clear();

        void UpdateEntity((bool Npc,int Id,int X,int Y) entity)
        {
            var key = (entity.Npc,entity.Id);
            present.Add(key);
            var target = new ScenePosition(entity.X,entity.Y);
            if (!moves.TryGetValue(key,out var previous))
            {
                previous=new(target,target,seconds,StepSeconds,seconds);
                moves[key]=previous;
            }
            // The strict caller can anticipate one sent step; prediction callers
            // supply their bounded sent target directly. A matching reply keeps
            // the existing animation instead of replaying the tile after release.
            var anticipated=!entity.Npc && entity.Id==localId && localDestination is {} pending
                && Math.Abs(pending.X-entity.X)+Math.Abs(pending.Y-entity.Y)==1;
            if(anticipated)target=new(localDestination!.Value.X,localDestination.Value.Y);
            if (previous.To != target)
            {
                var adjacent = Math.Abs(previous.To.X-target.X)+Math.Abs(previous.To.Y-target.Y)==1;
                var pathForward=predictedLocal && !entity.Npc && entity.Id==localId && !adjacent && localVia is {} waypoint
                    && Distance(previous.To,new(waypoint.X,waypoint.Y))==1 && Distance(new(waypoint.X,waypoint.Y),target)==1;
                var local=!entity.Npc && entity.Id==localId;
                // Sent local steps retain their dispatch clock across worker delay.
                // Remote replies continue to use arrival-time interpolation.
                var started=local && localStepStarted is {} sent && double.IsFinite(sent)
                    ?Math.Clamp(sent,previous.Started,seconds):seconds;
                var interval=started-previous.Started;
                var continuous=(adjacent || pathForward) && previous.From!=previous.To && interval is >=.1 and <=.6;
                // Match observed confirmed-step cadence, without predicting a destination.
                // Smooth measured cadence and retain a small (~40 ms steady-state)
                // buffer within the confirmed tile. This absorbs ordinary packet jitter
                // without predicting a tile or restarting the stride on every response.
                var duration=continuous ? Math.Clamp(previous.Duration*.5+interval*.5+.02,.2,.4) : StepSeconds;
                // If two sent steps arrive in one snapshot, the local send gate
                // means the earlier tile is complete by the latest dispatch.
                // Resume from its known waypoint; never replay a missed old step.
                var timedForward=pathForward && localStepStarted is not null;
                var from=timedForward?new ScenePosition(localVia!.Value.X,localVia.Value.Y)
                    :adjacent || pathForward?Position(key.Npc,key.Id,started):target;
                // Finish the confirmed old segment before rounding a corner, instead
                // of blending diagonally while already displaying the new facing.
                ScenePosition? via=timedForward?null:pathForward?new(localVia!.Value.X,localVia.Value.Y):adjacent && from.X!=target.X && from.Y!=target.Y?previous.To:null;
                ScenePosition? beforeVia=pathForward && via is {} next && from.X!=next.X && from.Y!=next.Y?previous.To:null;
                var gaitDistance=0.0;
                if(!entity.Npc && entity.Id==localId)
                {
                    // Local motion has a fixed world speed, like desktop local
                    // stepping. Packet/input jitter must not progressively slow
                    // the body or build an ever-growing presentation buffer.
                    var remaining=Distance(from,beforeVia??from)+Distance(beforeVia??from,via??target)
                        +(via is {} bend?Distance(bend,target):0);
                    duration=Math.Max(.001,WorldMovementTiming.WalkSeconds*remaining);
                    if(continuous)gaitDistance=previous.GaitDistance+Travelled(previous,started);
                }
                moves[key] = new(from,target,started,duration,continuous ? previous.CycleStarted : started,via,gaitDistance,anticipated,beforeVia);
            }
            else if(previous.Anticipated && !anticipated)moves[key]=previous with {Anticipated=false};
        }
    }

    /// <summary>Retains a bounded confirmed skill segment independently of held walking/release.</summary>
    public void PresentDashes(IEnumerable<WorldActor> actors,double seconds,long now)
    {
        if (actors is IReadOnlyList<WorldActor> list)
        {
            for (int i=0;i<list.Count;i++) PresentDash(list[i],seconds,now);
            return;
        }
        foreach (var actor in actors) PresentDash(actor,seconds,now);
    }

    private void PresentDash(WorldActor actor,double seconds,long now)
    {
        if(!DashTrailPresentation.TryGet(actor,now,out _,out _) || !moves.ContainsKey((false,actor.Id)))return;
        var dash=actor.DashPresentation!;var age=now-dash.StartedMilliseconds;
        // The event clock fixes the start: repeated snapshots cannot replay it.
        var origin=new ScenePosition(dash.FromX,dash.FromY);
        var start=dashStarts.TryGetValue(actor.Id,out var held) && held.Event==dash?held:null;
        var from=start?.From??origin;
        moves[(false,actor.Id)]=new(from,new(dash.ToX,dash.ToY),
            seconds-age/1000.0,DashMilliseconds/1000.0,seconds-age/1000.0,
            Via:from!=origin?origin:null,BeforeVia:start?.BeforeVia,Dash:true);
    }
    // Mobile frame-time adaptation of the official short Dash sequence. This
    // glide is deliberately distinct from ordinary walking steps and corrections.
    public const int DashMilliseconds=WorldDashPresentation.DurationMilliseconds;

    public int? WalkingFrame(bool npc,int id,double seconds)
    {
        if (!moves.TryGetValue((npc,id),out var move) || move.From==move.To) return null;
        var progress=(seconds-move.Started)/move.Duration;
        // Keep the final stride pose briefly across packet/render jitter. Position
        // remains clamped to the confirmed tile; this never predicts another step.
        if(progress<0 || seconds-move.Started>move.Duration+(!npc && id==localId && !localMoving?0:.08))return null;
        var poseTime=Math.Min(seconds,move.Started+move.Duration-.001);
        // Two foot frames per tile, regardless of local confirmation cadence.
        // Freeze at a waiting destination; do not run the feet on the spot or
        // skip gait phases merely because the next input arrived later.
        if(!npc && id==localId)return (int)((move.GaitDistance+Travelled(move,poseTime))*2)%4;
        return (int)((poseTime-move.CycleStarted)/(.5/4))%4;
    }

    private static double PathLength(Move move)=>Distance(move.From,move.BeforeVia??move.From)
        +Distance(move.BeforeVia??move.From,move.Via??move.To)+(move.Via is {} via?Distance(via,move.To):0);
    private static double Travelled(Move move,double seconds)=>
        Math.Clamp((seconds-move.Started)/move.Duration,0,1)*PathLength(move);

    public ScenePosition Position(bool npc,int id,double seconds)
    {
        if (!double.IsFinite(seconds)) throw new ArgumentOutOfRangeException(nameof(seconds));
        if (!moves.TryGetValue((npc,id),out var move)) throw new KeyNotFoundException("Entity has no scene position.");
        var travel=Travelled(move,seconds);var from=move.From;
        if(move.BeforeVia is {} first)
        {
            var distance=Distance(from,first);
            if(distance>0 && travel<distance)return Lerp(from,first,travel/distance);
            travel-=distance;from=first;
        }
        if(move.Via is {} via)
        {
            var distance=Distance(from,via);
            if(distance>0 && travel<distance)return Lerp(from,via,travel/distance);
            travel-=distance;from=via;
        }
        var last=Distance(from,move.To);
        return Lerp(from,move.To,last>0?Math.Clamp(travel/last,0,1):1);
    }
    private static ScenePosition Lerp(ScenePosition a,ScenePosition b,double t)=>new(a.X+(b.X-a.X)*t,a.Y+(b.Y-a.Y)*t);
}
