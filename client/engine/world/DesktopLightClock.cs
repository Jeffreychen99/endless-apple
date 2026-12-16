using Endless.Apple.Protocol;

namespace Endless.Apple.World;

/// <summary>Official46efd8 advances daylight channels by one per100ms tick.</summary>
internal sealed class DesktopLightClock
{
    private IReadOnlyList<MapTile>[]? layers;
    private (int Bright,int Ambient) current,target;
    private long tick;
    internal bool Animating=>current!=target;
    internal int EmitterPhase {get;private set;}
    internal (int Bright,int Ambient) Update(WorldMap map,CutscenePresentation? scene,long now)
    {
        var next=WorldLighting.Range(map,scene);var at=now/100;
        // Direct server light overrides and cutscene lighting are independent
        // of the daylight fade. Initial map entry starts at its supplied range.
        var fade=map.LightMode>=4 && scene?.LightRange is null && map.ServerLight?.ApplyPhase!=false;
        var newMap=!ReferenceEquals(layers,map.Layers);
        if(newMap || !fade || at<tick)
        {
            if(newMap || map.LightMode<4 || at<tick)EmitterPhase=TargetPhase(map);
            layers=map.Layers;current=target=next;tick=at;return current;
        }
        if(at>tick)
        {
            var steps=(int)Math.Min(255,at-tick);
            current=(Toward(current.Bright,target.Bright,steps),Toward(current.Ambient,target.Ambient,steps));
            tick=at;
        }
        target=next;
        // Original46efd8 changes the emitter selector when ambient reaches
        // its target, independently of whether the bright channel is settled.
        if(current.Ambient==target.Ambient)EmitterPhase=TargetPhase(map);
        return current;
    }
    private static int TargetPhase(WorldMap map)
    {
        if(map.LightMode<4)return map.LightMode;
        var phase=map.LightMode==5 && map.LightPhase==0?1:map.LightPhase;
        return phase==0?0:phase==2?2:1;
    }
    private static int Toward(int value,int target,int steps)=>value<target?Math.Min(target,value+steps):Math.Max(target,value-steps);
}
