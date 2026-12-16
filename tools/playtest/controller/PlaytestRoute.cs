using Endless.Apple.World;

namespace Endless.Apple.Playtest;

/// <summary>Tool policy supplies exposure; the shared engine owns exact-destination A*.</summary>
public static class PlaytestRoute
{
    // An explicitly planned adjacent waypoint must not become a second route.
    // Collision and controller health/confirmation guards still apply.
    public static int? DirectDirection(int x,int y,int targetX,int targetY,Func<int,int,int,int,bool> canStep)
    {
        if(Math.Abs(targetX-x)+Math.Abs(targetY-y)!=1 || !canStep(x,y,targetX,targetY))return null;
        return targetX<x?1:targetX>x?3:targetY<y?2:0;
    }
    // Use the same collision/exposure route for both steps; never skip a turn.
    public static bool CanDash(int x,int y,int direction,int distance,int targetX,int targetY,
        Func<int,int,int,int,bool> canStep,Func<int,int,int?> routeDirection)
    {
        if(distance<2 || distance>10 || direction is <0 or >3)return false;
        for(var i=0;i<distance;i++)
        {
            if((x,y)==(targetX,targetY) || routeDirection(x,y)!=direction)return false;
            var nx=x+(direction==1?-1:direction==3?1:0);var ny=y+(direction==2?-1:direction==0?1:0);
            if(!canStep(x,y,nx,ny))return false;
            x=nx;y=ny;
        }
        return true;
    }
    public static int? NextDirection(int width,int height,int x,int y,int targetX,int targetY,
        Func<int,int,int,int,bool> canStep,Func<int,int,int> exposure)
        =>WorldPathfinder.Route(width,height,x,y,targetX,targetY,canStep,exposure)?.Direction;
}
