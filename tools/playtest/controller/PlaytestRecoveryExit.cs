using Endless.Apple.World;
namespace Endless.Apple.Playtest;

public static class PlaytestRecoveryExit
{
    public static bool IsExit(MapPortal portal)=>portal.IsOrdinaryDoor
        || portal.Type==0 && portal.Key==0 && portal.MinimumLevel==0;
    public static WorldRoute? Route(WorldMap map,int x,int y,int destination,
        Func<int,int,int,int,bool> canStep,Func<int,int,int> exposure)
        =>map.Portals.Where(p=>p.DestinationMapId==destination && IsExit(p))
            .Select(p=>WorldPathfinder.CompleteRoute(map.Width,map.Height,x,y,p.X,p.Y,
                (fx,fy,tx,ty)=>canStep(fx,fy,tx,ty)
                    && (map.PortalAt(tx,ty) is null || (tx,ty)==(p.X,p.Y)),exposure))
            .Where(p=>p is not null).OrderBy(p=>p!.Cost).FirstOrDefault();
}
