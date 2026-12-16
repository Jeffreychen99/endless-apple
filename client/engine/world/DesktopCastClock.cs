using Endless.Apple.Protocol;

namespace Endless.Apple.World;

// The sprite must be composed before the next Windows actor tick can begin
// counting the five casting ticks (5b877c, 5adb49). Culling only inspects.
internal sealed class DesktopCastClock
{
    private readonly Dictionary<int,(long Start,long End)> poses=[];
    private readonly HashSet<int> present=[];
    private IReadOnlyCollection<WorldActor>? previous;
    private WorldMap? map;
    private long activeUntil;
    internal bool Animating(long now)=>now<System.Threading.Interlocked.Read(ref activeUntil);
    internal void BeginFrame(WorldMap current,IReadOnlyCollection<WorldActor>? actors)
    {
        // Environment-only map copies retain the loaded layer definitions.
        // A genuine map load creates new definitions and resets presentation.
        if(map is null || !ReferenceEquals(map.Layers,current.Layers)){poses.Clear();map=current;previous=null;System.Threading.Interlocked.Exchange(ref activeUntil,0);}
        // Prediction reuses its position wrapper. Cast identity comes from the
        // underlying snapshot, which changes even when the wrapper does not.
        if(actors is PresentedActors predicted)actors=predicted.Source;
        if(ReferenceEquals(actors,previous))return;
        previous=actors;
        if(poses.Count==0)return;
        present.Clear();
        if(actors is WorldActor[] array)
            foreach(var actor in array)Observe(actor);
        else if(actors is not null)
            foreach(var actor in actors)Observe(actor);
        long end=0;
        foreach(var entry in poses)
        {
            if(!present.Contains(entry.Key))poses.Remove(entry.Key);
            else end=Math.Max(end,entry.Value.End);
        }
        System.Threading.Interlocked.Exchange(ref activeUntil,end);

        void Observe(WorldActor actor)
        {
            if(!actor.Dead && !actor.Sitting && poses.TryGetValue(actor.Id,out var pose) &&
                actor.CastStartedMilliseconds==pose.Start)present.Add(actor.Id);
        }
    }
    internal bool Visible(WorldActor actor,long now,bool composed)
    {
        if(actor.Sitting || actor.Dead || actor.CastStartedMilliseconds is not {} start || now<start)return false;
        if(poses.TryGetValue(actor.Id,out var pose) && pose.Start==start)return now<pose.End;
        if(composed)
        {
            long end=RechargedWorldState.ActorTickDeadline(now,CharacterCastPresentation.DurationMilliseconds);
            poses[actor.Id]=(start,end);
            if(end>activeUntil)System.Threading.Interlocked.Exchange(ref activeUntil,end);
        }
        return true;
    }
}
