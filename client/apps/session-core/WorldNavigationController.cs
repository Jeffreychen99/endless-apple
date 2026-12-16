using Endless.Apple.Protocol;
using Endless.Apple.World;
namespace Endless.Apple.iOS;

internal sealed class WorldInteractionIntent
{
    public (int X,int Y)? RouteTarget,LastRoutePosition;
    public WorldApproachIntent? Approach;
    public long RouteDeadline,NextRouteStep;

    // A ground tap while seated is posture intent only. Even a rejected/pending
    // stand request must not leave a route that starts later without another tap.
    internal bool StandForGroundTap(WorldActor? player,Action requestStand)
    {
        if(player is not {Sitting:true})return false;
        RouteTarget=null;Approach=null;LastRoutePosition=null;
        RouteDeadline=NextRouteStep=0;
        requestStand();
        return true;
    }

    // Re-selecting a resource must not reset its approach deadline or discard
    // the server challenge while the harvest is completing.
    internal bool KeepsResourceInteraction(RechargedWorldState state,MapResource resource)=>
        state.Harvest.IsPending(resource.Id,state.SceneRevision) ||
        Approach?.Target is {Kind:WorldObjectKind.Resource} target && target.Id==resource.Id &&
        target.X==resource.X && target.Y==resource.Y && target.Scene==state.SceneRevision;
}

internal sealed record WorldNavigationActions(Func<int,int,int,int,bool,bool> CanStep,Func<int,int,bool> CanOpenChest,
    Func<int,int,bool> FillWater,Action ClearDestination,Action RefreshTransfers,Action<string> ShowMessage);

/// <summary>Advances one routing/approach intent; no timers, UIKit objects, login or transport ownership.</summary>
internal sealed class WorldNavigationController(RechargedWorldState state,WorldInteractionIntent intent,Func<WorldMap> currentMap,
    ItemCatalog items,WorldNavigationActions actions)
{
    private const int ProgressTimeoutMilliseconds=3000;
    internal bool Tick(long now)
    {
        var map=currentMap();
        if(intent.Approach is {} approach && !state.MovePending && state.Player is {} player && now>=intent.NextRouteStep)
        {
            var target=approach.Target;
            var next=approach.Next(map,state.SceneRevision,player.X,player.Y,player.Direction,now,Exists(map,target),
                (fx,fy,x,y)=>map.PortalAt(x,y) is null && actions.CanStep(fx,fy,x,y,false) && !state.IsOccupied(x,y));
            switch(next.Action)
            {
                case WorldApproachAction.Move:state.RequestMove(next.Direction);break;
                case WorldApproachAction.Face:state.RequestFace(next.Direction,interaction:true);break;
                case WorldApproachAction.Interact:
                    if(Interact(map,target,player)){intent.Approach=null;actions.ClearDestination();actions.RefreshTransfers();}
                    break;
                default:intent.Approach=null;actions.ClearDestination();actions.ShowMessage("Cannot reach that object.");break;
            }
            intent.NextRouteStep=now+RechargedWorldState.LocalStepMilliseconds;
        }
        if(intent.RouteTarget is {} goal && !state.MovePending && state.Player is {} walker && now>=intent.NextRouteStep)
        {
            if(intent.LastRoutePosition!=(walker.X,walker.Y))
            {intent.LastRoutePosition=(walker.X,walker.Y);intent.RouteDeadline=now+ProgressTimeoutMilliseconds;}
            if(now>=intent.RouteDeadline){intent.RouteTarget=null;intent.Approach=null;actions.ClearDestination();return false;}
            var direction=WorldPathfinder.NextDirection(map.Width,map.Height,walker.X,walker.Y,goal.X,goal.Y,
                (fx,fy,x,y)=>actions.CanStep(fx,fy,x,y,(x,y)==goal) && !state.IsWalkOccupied(x,y));
            if(direction is {} d)state.RequestMove(d);else intent.RouteTarget=null;
            intent.NextRouteStep=now+RechargedWorldState.LocalStepMilliseconds;
        }
        return true;
    }
    private bool Exists(WorldMap map,WorldObjectTarget target)=>target.Kind switch
    {
        WorldObjectKind.Water=>map.TileTypes.GetValueOrDefault((target.X,target.Y))==64,
        WorldObjectKind.Chair=>map.IsChair(target.X,target.Y) && !state.IsOccupied(target.X,target.Y),
        WorldObjectKind.Board=>map.TileTypes.GetValueOrDefault((target.X,target.Y)) is >=70 and <=77,
        WorldObjectKind.Quest=>map.TileTypes.GetValueOrDefault((target.X,target.Y)) is 60 or 61 or 62,
        WorldObjectKind.Chest=>actions.CanOpenChest(target.X,target.Y),
        _=>map.ResourceById(target.Id) is {} resource && resource.X==target.X && resource.Y==target.Y && state.CanAttemptResource(target.Id)
    };
    private bool Interact(WorldMap map,WorldObjectTarget target,WorldActor player)=>target.Kind switch
    {
        WorldObjectKind.Water=>actions.FillWater(target.X,target.Y),
        WorldObjectKind.Chair=>state.RequestChairSit(target.X,target.Y),
        WorldObjectKind.Board=>state.RequestBoard(target.X,target.Y),
        WorldObjectKind.Quest=>map.TileTypes.GetValueOrDefault((target.X,target.Y))==62?state.RequestQuestExit(target.X,target.Y):state.RequestQuestObject(target.X,target.Y),
        WorldObjectKind.Chest=>state.RequestChestOpen(target.X,target.Y),
        _=>map.ResourceById(target.Id) is {Type:>=0 and <=2}?state.RequestCollection(target.Id):map.GatheringTarget(player,items)==target.Id && state.RequestAttack(interaction:true)
    };
}
