using Endless.Apple.Protocol;
namespace Endless.Apple.World;

/// <summary>Viewport-owned100ms float clock recovered from5ac468. Never submits fishing commands.</summary>
internal sealed class DesktopFishingClock(Func<int,int>? random=null)
{
    internal readonly record struct Sample(int Frame,int Ripple,int RippleFrame);
    private sealed class Pose(WorldFishing source,long tick)
    {
        internal WorldFishing Source=source;
        internal long LastTick=tick;
        internal int Event=source.Event,Tick,Pattern,Repeats,Frame,Ripple,RippleFrame;
    }
    private readonly Dictionary<int,Pose> poses=[];
    private readonly HashSet<int> active=[];
    private WorldMap? map;
    private IReadOnlyCollection<WorldActor>? previous;
    private int Next(int count)=>random is null?Random.Shared.Next(count):random(count);
    internal void BeginFrame(WorldMap current,IReadOnlyCollection<WorldActor>? actors)
    {
        if(map is null || !ReferenceEquals(map.Layers,current.Layers)){poses.Clear();map=current;previous=null;}
        if(actors is PresentedActors predicted)actors=predicted.Source;
        if(ReferenceEquals(previous,actors))return;
        previous=actors;
        if(poses.Count==0)return;
        active.Clear();
        if(actors is not null)foreach(var actor in actors)
            if(actor.Fishing is not null && actor.Sitting && !actor.Dead)active.Add(actor.Id);
        foreach(var id in poses.Keys)if(!active.Contains(id))poses.Remove(id);
    }
    internal Sample Get(WorldActor actor,long now)
    {
        if(actor.Fishing is not {} fishing)return default;
        var tick=now/100;
        if(!poses.TryGetValue(actor.Id,out var pose) || !ReferenceEquals(pose.Source,fishing))
        {
            if(poses.Count>=1024)poses.Clear();
            poses[actor.Id]=pose=new(fishing,Math.Min(tick,fishing.StartedMilliseconds/100));
        }
        // Backgrounding must not replay an unbounded sequence of random water effects.
        pose.LastTick=Math.Max(pose.LastTick,tick-64);
        while(pose.LastTick<tick){pose.LastTick++;Advance(pose);}
        return new(pose.Frame,pose.Ripple,pose.RippleFrame);
    }
    private void Advance(Pose p)
    {
        if(p.Ripple!=0 && ++p.RippleFrame>2)p.Ripple=0;
        p.Tick++;
        if(p.Event is 1 or 3)
        {
            p.Frame=FishingPresentation.FrameAtTick(p.Event,p.Tick);
            if(p.Event==1 && p.Tick<5 || p.Event==3 && p.Tick==32){p.Ripple=1;p.RippleFrame=0;}
            if(p.Tick>(p.Event==1?20:33)){p.Event=0;p.Tick=0;}
            return;
        }
        if(p.Pattern==0)
        {
            p.Frame=0;
            if(p.Tick>15 && Next(2)==0){p.Pattern=Next(8);p.Repeats=Next(2)+1;p.Tick=0;}
            return;
        }
        if(p.Pattern==1)
        {
            p.Frame=p.Tick==1?1:0;
            if(p.Tick==1){p.Ripple=1;p.RippleFrame=0;}
            if(p.Tick>5)Repeat(p);
        }
        else if(p.Pattern<4)
        {p.Frame=(p.Tick>1?2:0)+p.Pattern-2;if(p.Tick>3)p.Pattern=0;}
        else if(p.Pattern<6)
        {
            p.Frame=(p.Tick>3?2:0)+p.Pattern-2;
            if(p.Tick==4){p.Ripple=p.Pattern-2;p.RippleFrame=1;}
            if(p.Tick>15){p.Frame=0;Repeat(p);}
        }
        else
        {
            p.Frame=p.Pattern==6?(p.Tick<5?6:1):(p.Tick<5?8:7);
            if(p.Pattern==6 && p.Tick<4 || p.Pattern==7 && p.Tick<5){p.Ripple=1;p.RippleFrame=0;}
            if(p.Tick>6)Repeat(p);
        }
    }
    private static void Repeat(Pose p){p.Tick=0;if(--p.Repeats==0)p.Pattern=0;}
}
