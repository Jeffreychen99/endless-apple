using Endless.Apple.World;

namespace Endless.Apple.Playtest;

/// <summary>A confirmed scripted travel seat keeps its delayed transfer, within its HP budget.</summary>
public sealed class PlaytestSeatWait
{
    public static bool IsTravelSeat(WorldMap map,int x,int y)=>
        map.TileTypes.GetValueOrDefault((x,y)) is >=40 and <=46
        && map.Portals.Any(p=>p.DestinationMapId>0 && Math.Abs(p.X-x)+Math.Abs(p.Y-y)==1);

    private (int Map,int Scene,int X,int Y,int Reserve,long At)? seat;
    public void Confirm(int map,int scene,int x,int y,int reserve,long now)=>seat=(map,scene,x,y,reserve,now);
    public bool Pending(int map,int scene,int x,int y,bool sitting,bool chair,int hp,long now)
    {
        if(seat is not {} s)return false;
        if(s.Map==map && s.Scene==scene && s.X==x && s.Y==y && sitting && chair
            && hp>s.Reserve && now>=s.At && now-s.At<120000)return true;
        seat=null;return false;
    }
}
