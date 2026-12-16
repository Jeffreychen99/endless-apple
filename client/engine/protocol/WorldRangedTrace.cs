namespace Endless.Apple.Protocol;

/// <summary>A visual ray, never an attack result, target or damage calculation.</summary>
public sealed record WorldRangedTrace(int X,int Y,int Direction,int Range,int Style,long StartedMilliseconds)
{
    public const int DurationMilliseconds=200;
    public bool Active(long now)=>now>=StartedMilliseconds && now-StartedMilliseconds<DurationMilliseconds;
    public static WorldRangedTrace Parse(ReadOnlySpan<byte> packet,long now)
    {
        // Current510650..5108cc, raw16/15: direction,X,Y,range,style.
        if(packet.Length!=7 || packet[0]!=17 || packet[1]!=102)throw new InvalidDataException("Invalid ranged visual.");
        var direction=EoWire.Number(packet.Slice(2,1));var x=EoWire.Number(packet.Slice(3,1));var y=EoWire.Number(packet.Slice(4,1));
        var range=EoWire.Number(packet.Slice(5,1));var style=EoWire.Number(packet.Slice(6,1));
        if(direction>3 || x>=250 || y>=250)throw new InvalidDataException("Invalid ranged visual coordinates.");
        return new(x,y,direction,range,Math.Min(style,2),now);
    }
}

public sealed partial class RechargedWorldState
{
    private const int MaximumRangedTraces=32;
    private readonly List<WorldRangedTrace> rangedTraces=[];
    private IReadOnlyList<WorldRangedTrace>? rangedTraceSnapshot;
    public Func<WorldActor,WorldRangedTrace?>? RangedAttack {get;set;}
    public IReadOnlyList<WorldRangedTrace> RangedTraces
    {
        get
        {
            if(rangedTraces.Count==0)return Array.Empty<WorldRangedTrace>();
            PruneRangedTraces();
            return rangedTraceSnapshot??=rangedTraces.Count==0?Array.Empty<WorldRangedTrace>():Array.AsReadOnly(rangedTraces.ToArray());
        }
    }

    private void PruneRangedTraces()
    {
        var now=NowMilliseconds;
        for(var index=rangedTraces.Count-1;index>=0;index--)
        {
            if(now-rangedTraces[index].StartedMilliseconds<WorldRangedTrace.DurationMilliseconds)continue;
            rangedTraces.RemoveAt(index);
            rangedTraceSnapshot=null;
        }
    }
    private void StartAttackRay(WorldActor actor,long now)
    {
        if(!TransitionPending && RangedAttack?.Invoke(actor) is {} trace)
            AddRangedTrace(trace with {StartedMilliseconds=now+ActorTickMilliseconds});
    }

    private void AddRangedTrace(WorldRangedTrace trace)
    {
        PruneRangedTraces();
        foreach(var existing in rangedTraces)
            if(existing.X==trace.X && existing.Y==trace.Y && existing.Direction==trace.Direction &&
                existing.Range==trace.Range && existing.Style==trace.Style &&
                Math.Abs(existing.StartedMilliseconds-trace.StartedMilliseconds)<WorldRangedTrace.DurationMilliseconds)
                return;
        if(rangedTraces.Count>=MaximumRangedTraces)rangedTraces.RemoveAt(0);
        rangedTraces.Add(trace);
        rangedTraceSnapshot=null;
    }

    private bool ApplyRangedTrace(ReadOnlySpan<byte> packet)
    {
        try{var trace=WorldRangedTrace.Parse(packet,NowMilliseconds);if(!TransitionPending && Player is not null)AddRangedTrace(trace);}
        catch(InvalidDataException){WorldEffectIssue="An unsupported ranged effect was skipped.";}return true;
    }
}
