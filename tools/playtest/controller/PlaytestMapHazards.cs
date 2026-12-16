using System.Runtime.CompilerServices;
using Endless.Apple.World;
namespace Endless.Apple.Playtest;

/// <summary>Authored spikes remain hazardous even during a visually retracted phase.</summary>
public static class PlaytestMapHazards
{
    public static int Exposure(WorldMap map,int x,int y)=>IsSpike(map,x,y)?10000:0;
    private static readonly ConditionalWeakTable<IReadOnlyList<MapTrap>,HashSet<(int,int)>> tiles=new();
    public static bool IsSpike(WorldMap map,int x,int y)=>tiles.GetValue(map.Traps,
        traps=>traps.Where(t=>t.Kind==0).Select(t=>(t.X,t.Y)).ToHashSet()).Contains((x,y));
}

// In Deep Storage a shuffled door can place the character entirely inside a
// spike field. Only consider staying on the occupied tile after observing
// stationary regeneration or a prolonged undamaged stand with no escape.
public sealed class SpikeRoomRecovery
{
    private (int Scene,int X,int Y,int MaxHp)? tile;
    private int previousHp;
    private long since;
    public bool Regenerating {get; private set;}

    public bool CanHold {get; private set;}

    public void Observe(int mapId,int scene,int x,int y,int hp,int maxHp,bool settled,long now,bool trapped=false)
    {
        var current=(scene,x,y,maxHp);
        if(mapId!=665 || x is <44 or >55 || y is <41 or >51 || hp<=0 || !settled)
        {tile=null;Regenerating=CanHold=false;return;}
        if(tile!=current || hp<previousHp)
        {tile=current;since=now;Regenerating=CanHold=false;}
        else if(hp>previousHp && now-since>=10000)Regenerating=true;
        CanHold |= Regenerating || (trapped && now-since>=30000);
        previousHp=hp;
    }
}
