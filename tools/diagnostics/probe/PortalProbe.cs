using Endless.Apple.Protocol;
using Endless.Apple.World;

/// <summary>One bounded traversal through an ordinary portal; no gated doors or item actions.</summary>
internal sealed class PortalProbe(int initialMapId, bool door = false, int? destinationMap = null)
{
    private MapPortal? target;
    private long nextStep;
    public int? RemainingDistance {get;private set;}
    public bool TargetOccupied {get;private set;}
    public bool AtTarget {get;private set;}
    public bool DoorOpened {get;private set;}
    public bool TargetFound => target != null;
    public bool TransitionRequested { get; private set; }
    public bool UnexpectedTransition {get;private set;}
    public bool Completed { get; private set; }
    public bool MovementResumed { get; private set; }
    private (int X,int Y,int Direction)? arrivalStep;
    private bool movedAfterArrival;
    public void Update(RechargedWorldState world, WorldMap map)
    {
        if(target is {} entrance) DoorOpened |= world.Doors.IsOpen(entrance.X,entrance.Y);
        TransitionRequested |= target is not null && world.TransitionPending;
        if((world.CurrentMapId!=initialMapId || TransitionRequested) && !world.TransitionPending && world.Player is not null)
        {
            if(target is {} requested && world.CurrentMapId==requested.DestinationMapId)Completed=true;
            else UnexpectedTransition=true;
        }
        if(UnexpectedTransition)return;
        if (MovementResumed || world.TransitionPending || !world.Entered || world.MovePending
            || world.Player is not {} player || Environment.TickCount64 < nextStep) return;
        if (Completed)
        {
            if (arrivalStep is not {} origin)
            {
                for (var d=0;d<4;d++)
                {
                    var x=player.X+(d==1?-1:d==3?1:0);
                    var y=player.Y+(d==2?-1:d==0?1:0);
                    if (!map.CanStep(player.X,player.Y,x,y,world.Doors) || world.IsOccupied(x,y) || map.Portals.Any(p=>p.X==x&&p.Y==y)) continue;
                    arrivalStep=(player.X,player.Y,d);
                    world.RequestMove(d); nextStep=Environment.TickCount64+260;
                    break;
                }
            }
            else if (!movedAfterArrival && (player.X,player.Y)!=(origin.X,origin.Y))
            {
                movedAfterArrival=true;
                // Do not step back onto an arrival portal merely to prove movement;
                // it can trigger a second transition and leave the session on a threshold.
                if(map.Portals.Any(p=>p.X==origin.X && p.Y==origin.Y)){MovementResumed=true;return;}
                world.RequestMove((origin.Direction+2)%4);
                nextStep=Environment.TickCount64+260;
            }
            else if (movedAfterArrival && (player.X,player.Y)==(origin.X,origin.Y)) MovementResumed=true;
            return;
        }
        bool Walkable(int fx,int fy,int x,int y) => map.CanStep(fx,fy,x,y,world.Doors,planDoorOpening:door && target is {} gate && (x,y)==(gate.X,gate.Y)) && !world.IsOccupied(x,y)
            && (!map.Portals.Any(p=>p.X==x&&p.Y==y) || target is {} t && t.X==x && t.Y==y);
        if (target == null)
        {
            foreach (var portal in map.Portals.Where(p=>(destinationMap is null || p.DestinationMapId==destinationMap) && (door ? p.IsOrdinaryDoor && p.DestinationMapId>0 : p.Type==0))
                .OrderBy(p=>Math.Abs(p.X-player.X)+Math.Abs(p.Y-player.Y)))
            {
                target = portal;
                if (WorldPathfinder.NextDirection(map.Width,map.Height,player.X,player.Y,portal.X,portal.Y,Walkable) != null) break;
                target = null;
            }
        }
        if (target is not {} selected) return;
        RemainingDistance=Math.Abs(player.X-selected.X)+Math.Abs(player.Y-selected.Y);
        AtTarget=RemainingDistance==0; TargetOccupied=world.IsOccupied(selected.X,selected.Y);
        var direction = WorldPathfinder.NextDirection(map.Width,map.Height,player.X,player.Y,selected.X,selected.Y,Walkable);
        if (direction is {} step && world.RequestMove(step)) nextStep = Environment.TickCount64+260;
    }
}
