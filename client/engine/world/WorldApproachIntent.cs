namespace Endless.Apple.World;

public enum WorldObjectKind { Chest, Resource, Quest, Board, Chair, Water }
public sealed record WorldObjectTarget(WorldObjectKind Kind,int Id,int X,int Y,int Scene);
public enum WorldApproachAction { Move, Face, Interact, Canceled }
public readonly record struct WorldApproachStep(WorldApproachAction Action,int Direction=0);

/// <summary>One bounded approach intent. The caller dispatches the object-specific
/// request once, then cancels this intent; no replay of an unconfirmed interaction.</summary>
public sealed class WorldApproachIntent(WorldObjectTarget target,int x,int y,long now)
{
    public WorldObjectTarget Target {get;}=target;
    private int lastX=x,lastY=y;
    private long deadline=now+3000;
    private readonly long expires=now+120000;
    public WorldApproachStep Next(WorldMap map,int scene,int x,int y,int facing,long now,
        bool exists,Func<int,int,int,int,bool> canStep)
    {
        if(scene!=Target.Scene || !exists || now>=expires)return new(WorldApproachAction.Canceled);
        if((lastX,lastY)!=(x,y)){lastX=x;lastY=y;deadline=now+3000;}
        if(now>=deadline)return new(WorldApproachAction.Canceled);
        if(Math.Abs(x-Target.X)+Math.Abs(y-Target.Y)==1 && (Target.Kind!=WorldObjectKind.Chair || map.CanSitOnChair(x,y,Target.X,Target.Y)))
        {
            var direction=Target.X<x?1:Target.X>x?3:Target.Y<y?2:0;
            // Hand resources turn the player on the server when collection starts.
            // Tool swings still need an explicit facing before attacking.
            return Target.Kind==WorldObjectKind.Resource && map.ResourceById(Target.Id) is not {Type:>=0 and <=2} && facing!=direction
                ?new(WorldApproachAction.Face,direction):new(WorldApproachAction.Interact,direction);
        }
        var path=Target.Kind==WorldObjectKind.Chair
            ?WorldPathfinder.NearestGoal(map.Width,map.Height,x,y,
                new[]{(Target.Id,Target.X-1,Target.Y),(Target.Id,Target.X+1,Target.Y),(Target.Id,Target.X,Target.Y-1),(Target.Id,Target.X,Target.Y+1)}
                    .Where(p=>map.CanSitOnChair(p.Item2,p.Item3,Target.X,Target.Y)),canStep)
            :WorldPathfinder.AttackPosition(map.Width,map.Height,x,y,Target.Id,Target.X,Target.Y,canStep);
        return path?.Direction is {} d?new(WorldApproachAction.Move,d):new(WorldApproachAction.Canceled);
    }
}
