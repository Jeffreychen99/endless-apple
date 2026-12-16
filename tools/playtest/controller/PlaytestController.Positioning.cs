using Endless.Apple.Protocol;
using Endless.Apple.World;
namespace Endless.Apple.Playtest;

public sealed partial class PlaytestController
{
    private readonly Dictionary<int,(int Definition,int X,int Y,long Seen,bool Alive,bool Contested,bool NeedsReacquisition,int PursuitSteps,long PursuitAt)> huntSightings=new();
    private int sightingMap=-1;
    private HuntNavigationMemory huntNavigation=>emergencyRoute.Navigation;
    private readonly Dictionary<(int X,int Y),long> visitedHuntAreas=new();
    private (int X,int Y)? explorationGoal;
    private WorldMap? huntPortalMap;
    private HashSet<(int X, int Y)> huntPortals = [];

    private bool IsHuntPortal(WorldMap map, int x, int y)
    {
        // Maps are immutable snapshots; replacement naturally invalidates this cache.
        if (!ReferenceEquals(huntPortalMap, map))
        {
            huntPortalMap = map;
            huntPortals = map.Portals.Select(portal => (portal.X, portal.Y)).ToHashSet();
        }
        return huntPortals.Contains((x, y));
    }

    private bool CanTravelStep(RechargedWorldState world,WorldMap map,int fx,int fy,int x,int y,bool planDoorOpening=false)
    {
        var level=world.ConfirmedLevel??(world.Experience is {} xp?WorldLevelProgress.FromTotal(xp.Total).Level:(int?)null);
        return !huntNavigation.IsBlocked(fx,fy,x,y,Environment.TickCount64)
            && WorldPortalRules.CanEnter(map.PortalAt(x,y),level) && map.CanStep(fx,fy,x,y,world.Doors,planDoorOpening,
            portal=>WorldPortalRules.CanInteract(portal) || WorldPortalRules.CanRequest(portal,world.Inventory,items,world.QuestJournal,world.QuestHistory,level));
    }
    private bool CanHuntStep(RechargedWorldState world,WorldMap map,int fx,int fy,int x,int y)
    {
        var now=Environment.TickCount64;
        if(world.IsOccupied(x,y)){huntNavigation.Block(fx,fy,x,y,now);return false;}
        var plannedHold=activity.Command is {Op:"walk",DirectStep:true,DefensivePosition:true} hold
            && (hold.X,hold.Y)==(x,y) && PlaytestRestSite.HasSingleApproach(map,world.Doors,x,y);
        if(emergencyMeleeMap==world.CurrentMapId && emergencyMeleeDefinitions.Count>0 && !plannedHold
            && !PlaytestEmergencyMelee.ApproachHasRoom(x,y,RetreatThreats(world).Select(n=>(n.X,n.Y)).ToArray(),
                (tx,ty)=>!world.IsOccupied(tx,ty) && !IsHuntPortal(map,tx,ty)
                    && map.CanStep(x,y,tx,ty,world.Doors)))return false;
        return PlaytestMovementRecovery.CombatTile(map.TileTypes.GetValueOrDefault((x,y)))
            && !huntNavigation.IsBlocked(fx,fy,x,y,now) && map.CanStep(fx,fy,x,y,world.Doors)
            && !IsHuntPortal(map,x,y) && !PlaytestMapHazards.IsSpike(map,x,y);
    }
    private void RememberHuntSightings(RechargedWorldState world,long now)
    {
        if(sightingMap!=world.CurrentMapId){huntSightings.Clear();visitedHuntAreas.Clear();huntNavigation.Clear();explorationGoal=null;sightingMap=world.CurrentMapId;}
        if(world.Player is {} player)visitedHuntAreas[(player.X/4,player.Y/4)]=now;
        foreach(var n in world.Npcs)
        {
            var alive=n.DiedMilliseconds is null;
            huntSightings.TryGetValue(n.Id,out var old);
            if(!alive && old.Seen!=0 && !old.Alive)continue;
            var steps=0;
            var pursuitAt=0L;
            if(alive && old.Alive && old.Definition==n.DefinitionId && now-old.Seen<=3000)
            {
                if((old.X,old.Y)==(n.X,n.Y))
                {
                    steps=old.PursuitSteps;
                    pursuitAt=old.PursuitAt;
                }
                else if(world.Player is {} own && RetreatThreatRules.ClosesOnPlayer(n,(old.X,old.Y),own,world.Actors))
                {
                    steps=now-old.PursuitAt<=3000?Math.Min(2,old.PursuitSteps+1):1;
                    pursuitAt=now;
                }
            }
            huntSightings[n.Id]=(n.DefinitionId,n.X,n.Y,now,alive,false,false,steps,pursuitAt);
            huntSightings[n.Id]=(n.DefinitionId,n.X,n.Y,now,alive,
                Contested(world,n,allowRetaliation:true),alive && CanResumeCreature(world,n),steps,pursuitAt);
        }
        foreach(var id in huntSightings.Where(s=>now-s.Value.Seen>300000).Select(s=>s.Key).ToArray())huntSightings.Remove(id);
        foreach(var id in huntSightings.OrderByDescending(s=>s.Value.Seen).ThenBy(s=>s.Key).Skip(128).Select(s=>s.Key).ToArray())huntSightings.Remove(id);
    }
    private object HuntUnstuck(RechargedWorldState world, WorldMap map)
    {
        object? position=null;
        if(world.Entered && !world.TransitionPending && !world.MovePending && !world.PosturePending
            && !world.EquipmentPending && !world.Harvest.Pending && !Threatened(world) && world.Player is {Hp:>0} p)
        {
            // One perpendicular step breaks a settled approach loop. No portals,
            // occupied tiles or aggressive exposure; boxed-in scenes yield no move.
            foreach(var direction in new[]{(p.Direction+1)%4,(p.Direction+3)%4,(p.Direction+2)%4,p.Direction})
            {
                var x=p.X+(direction==1?-1:direction==3?1:0);
                var y=p.Y+(direction==2?-1:direction==0?1:0);
                if(CanHuntStep(world,map,p.X,p.Y,x,y) && map.TileTypes.GetValueOrDefault((x,y))==0
                    && !world.Npcs.Any(n=>n.DiedMilliseconds is null && npcs.Type(n.DefinitionId)==2 && Math.Abs(n.X-x)+Math.Abs(n.Y-y)<=12)
                    && !map.Portals.Any(q=>Math.Abs(q.X-x)+Math.Abs(q.Y-y)<=1))
                {position=new {x,y};break;}
            }
        }
        return new {mapId=world.CurrentMapId,position};
    }

    private void RememberInterruptedPrimaryApproach(PlaytestCommand command)
    {
        if(command.Target is not {} id || !huntSightings.TryGetValue(id,out var last)
            || !last.Alive || last.Contested || command.PrimaryDefinitions?.Contains(last.Definition)!=true)
            return;
        last.NeedsReacquisition=true;
        huntSightings[id]=last;
    }

    private const int ReacquireDistance=8;

    private int? LostPrimaryTarget(RechargedWorldState world,IReadOnlySet<int> definitions,long now)
    {
        if(world.Player is not {} p)return null;
        var visible=world.Npcs.Select(n=>n.Id).ToHashSet();
        return huntSightings
            .Where(s=>s.Value.NeedsReacquisition && definitions.Contains(s.Value.Definition)
                && now-s.Value.Seen<=60000 && !visible.Contains(s.Key)
                && Math.Abs(s.Value.X-p.X)+Math.Abs(s.Value.Y-p.Y)>ReacquireDistance)
            .OrderByDescending(s=>s.Value.Seen).ThenBy(s=>s.Key)
            .Select(s=>(int?)s.Key).FirstOrDefault();
    }

    private object HuntPosition(RechargedWorldState world,WorldMap map,int[]? definitions,bool kite)
    {
        if(!world.Entered || world.TransitionPending || world.MovePending || world.Player is not {} p)return new {available=false};
        var allowed=(definitions ?? []).ToHashSet();var now=Environment.TickCount64;
        var sources=huntSightings.Where(s=>allowed.Contains(s.Value.Definition)).Select(s=>{
            var v=s.Value;var age=now-v.Seen;
            // A removed/defeated monster contributes only a fading activity-location hint.
            var live=v.Alive && age<2000;
            return new HuntSighting(s.Key,v.X,v.Y,v.Contested?0:live?8:2*Math.Max(0,1-age/300000.0));
        }).ToArray();
        var threats=world.Npcs.Where(n=>n.DiedMilliseconds is null && npcs.Type(n.DefinitionId)==2).ToArray();
        bool Stay(int x,int y)=>map.CanWalk(x,y) && map.TileTypes.GetValueOrDefault((x,y))==0
            && !map.Portals.Any(q=>Math.Abs(q.X-x)+Math.Abs(q.Y-y)<=1)
            && !threats.Any(n=>Math.Abs(n.X-x)+Math.Abs(n.Y-y)<=12);
        bool Step(int fx,int fy,int x,int y)=>CanHuntStep(world,map,fx,fy,x,y) && !threats.Any(n=>Math.Abs(n.X-x)+Math.Abs(n.Y-y)<=3);
        if(kite && LostPrimaryTarget(world,allowed,now) is {} id)
        {
            var last=huntSightings[id];
            var goals=from x in Enumerable.Range(last.X-ReacquireDistance,2*ReacquireDistance+1)
                      from y in Enumerable.Range(last.Y-ReacquireDistance,2*ReacquireDistance+1)
                      where x>=0 && x<map.Width && y>=0 && y<map.Height
                          && Math.Abs(x-last.X)+Math.Abs(y-last.Y)==ReacquireDistance && map.CanWalk(x,y)
                      select (Id:y*map.Width+x,X:x,Y:y);
            if(WorldPathfinder.NearestGoal(map.Width,map.Height,p.X,p.Y,goals,Step) is {Direction:{} d} route)
            {
                return new {available=true,mapId=world.CurrentMapId,mode="explore",
                    position=new {x=route.TargetId%map.Width,y=route.TargetId/map.Width,
                        nextX=p.X+(d==1?-1:d==3?1:0),nextY=p.Y+(d==2?-1:d==0?1:0),
                        steps=route.Steps,score=1,currentScore=0}};
            }
        }
        // Old kill locations must not repeatedly pull an exploration route
        // backwards. Fresh living primaries can still interrupt it immediately.
        var livePrimary=world.Npcs.Any(n=>allowed.Contains(n.DefinitionId) && n.DiedMilliseconds is null
            && !Contested(world,n));
        var position=explorationGoal is not null && !livePrimary?null
            :HuntPositioning.Choose(map.Width,map.Height,p.X,p.Y,sources,Step,Stay);
        var mode="activity";
        if(position is not null){explorationGoal=null;}
        else
        {
            mode="explore";
            if(explorationGoal is {} old && old==(p.X,p.Y))
                explorationGoal=null; // Return no destination once so the runner applies its arrival cooldown.
            else
            {
                if(explorationGoal is {} goal && Stay(goal.X,goal.Y))
                {
                    var path=WorldPathfinder.NearestGoal(map.Width,map.Height,p.X,p.Y,[(0,goal.X,goal.Y)],Step);
                    if(path is {} route && route.Direction is {} d)
                        position=new(goal.X,goal.Y,p.X+(d==1?-1:d==3?1:0),p.Y+(d==2?-1:d==0?1:0),route.Steps,1,0);
                }
                if(position is null)
                {
                    position=HuntPositioning.Explore(map.Width,map.Height,p.X,p.Y,Step,Stay,visitedHuntAreas,now);
                    explorationGoal=position is {} v?(v.X,v.Y):null;
                }
            }
        }
        return new {available=true,mapId=world.CurrentMapId,mode,position=position is {} selected
            ?new {x=selected.X,y=selected.Y,nextX=selected.NextX,nextY=selected.NextY,steps=selected.Steps,score=selected.Score,currentScore=selected.CurrentScore}:null};
    }
}
