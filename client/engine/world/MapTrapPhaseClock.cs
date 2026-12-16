using System.Collections.Frozen;
using Endless.Apple.Protocol;

namespace Endless.Apple.World;

/// <summary>Per-session latch state, separate from immutable map geometry and frame timing.</summary>
public sealed class MapTrapPhaseClock
{
    private IReadOnlyList<MapTrap>? definitions;
    private readonly HashSet<(int,int)> held=[];
    public IReadOnlySet<(int,int)> HeldTiles {get;private set;}=FrozenSet<(int,int)>.Empty;

    public void Enter(WorldMap map)
    {
        if(ReferenceEquals(definitions,map.Traps))return;
        definitions=map.Traps;held.Clear();HeldTiles=FrozenSet<(int,int)>.Empty;
    }

    public WorldSoundCue[] Receive(WorldMap map,int phase,int x,int y,IReadOnlyCollection<WorldActor> actors)
    {
        Enter(map);var changed=false;
        foreach(var trap in map.Traps)
        {
            if(trap.Mode!=0)continue;
            trap.Evaluate(phase,out var hold);
            if(hold is not {} value)continue;
            changed|=value?held.Add((trap.X,trap.Y)):held.Remove((trap.X,trap.Y));
        }
        if(changed)HeldTiles=held.Count==0?FrozenSet<(int,int)>.Empty:held.ToFrozenSet();
        return MapTrap.Sounds(map,phase,x,y,actors);
    }
}
