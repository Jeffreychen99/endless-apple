using Endless.Apple.Protocol;
using Endless.Apple.World;

namespace Endless.Apple.Playtest;

public sealed partial class PlaytestController
{
    private bool FollowingPlayer(RechargedWorldState world,WorldNpc npc,long now)
        => world.Player is {} player && npc.DiedMilliseconds is null
            && !(npc.AttackTargetKind==1 && npc.AttackTargetId is {} other && other!=player.Id
                && npc.AttackObservedMilliseconds is {} hit && now-hit is >=0 and <=15000)
            && huntSightings.TryGetValue(npc.Id,out var seen) && seen.Definition==npc.DefinitionId
            && seen.PursuitSteps>=2 && now-seen.PursuitAt<=3000;

    private bool Contested(RechargedWorldState world, WorldNpc npc, bool allowRetaliation = false)
    {
        var now=Environment.TickCount64;
        return RetreatThreatRules.IsContested(npc,world.Player?.Id,now,allowRetaliation)
            && !(allowRetaliation && FollowingPlayer(world,npc,now));
    }

    private bool FreshCreature(RechargedWorldState world, WorldNpc npc, bool passiveOnly = false, bool allowRetaliation = false)
        => (passiveOnly ? npcs.Type(npc.DefinitionId) == 1 : npcs.Type(npc.DefinitionId) is 1 or 2)
            && npc.DiedMilliseconds is null && npc.HealthPercent is null or 100 && !Contested(world, npc, allowRetaliation);

    private bool CanResumeCreature(RechargedWorldState world, WorldNpc npc)
        => npc.DiedMilliseconds is null && npc.HealthPercent is >=0 and <100 && world.Player is {} player
            && (npc.Hits.Any(hit => hit.AttackerId == player.Id)
                || RetreatThreatRules.RecentlyAttackedPlayer(npc,player.Id,Environment.TickCount64)
                || FollowingPlayer(world,npc,Environment.TickCount64))
            && !Contested(world,npc,allowRetaliation:true);

    private bool HuntCreature(RechargedWorldState world, WorldNpc npc)
        => FreshCreature(world,npc,allowRetaliation:true) || (npcs.Type(npc.DefinitionId) is 1 or 2
            && npc.DiedMilliseconds is null
            && CanResumeCreature(world,npc));

    private WorldPathResult? CreatureApproach(RechargedWorldState world, WorldMap map, WorldNpc target)
    {
        if (world.Player is not {} p)
            return null;
        return WorldPathfinder.AttackPosition(map.Width, map.Height, p.X, p.Y, target.Id, target.X, target.Y,
            (fx, fy, x, y) => CanHuntStep(world, map, fx, fy, x, y));
    }

    private WorldPathResult? CreatureRoute(RechargedWorldState world, WorldMap map,
        IEnumerable<(int Id, int X, int Y)> targets)
    {
        if (world.Player is not {} p)
            return null;
        var goals = targets.SelectMany(t => new[]
        {
            (t.Id, t.X, t.Y + 1), (t.Id, t.X - 1, t.Y),
            (t.Id, t.X, t.Y - 1), (t.Id, t.X + 1, t.Y)
        });
        return WorldPathfinder.NearestGoal(map.Width, map.Height, p.X, p.Y, goals,
            (fx, fy, x, y) => CanHuntStep(world, map, fx, fy, x, y));
    }

    private static bool ClearNpcShot(RechargedWorldState world, WorldNpc target, int x, int y)
    {
        var dx=target.X-x;
        var dy=target.Y-y;
        if(dx!=0 && dy!=0)return false;
        var range=Math.Abs(dx)+Math.Abs(dy);
        for(var step=1;step<range;step++)
        {
            var shotX=x+Math.Sign(dx)*step;
            var shotY=y+Math.Sign(dy)*step;
            if(world.Npcs.Any(n=>n.Id!=target.Id && n.DiedMilliseconds is null
                && n.X==shotX && n.Y==shotY))return false;
        }
        return true;
    }

    private WorldPathResult? RangedApproach(RechargedWorldState world, WorldMap map, WorldNpc target)
    {
        if(world.Player is not {} p)return null;
        var now=Environment.TickCount64;
        var others=world.Npcs.Where(n=>n.Id!=target.Id && RetreatThreatRules.IsThreat(n,p.Id,now,npcs.Type(n.DefinitionId)==2))
            .Select(n=>(n.X,n.Y)).ToArray();
        bool Position(int x,int y)=>map.CanWalk(x,y)
            && !PlaytestKiting.OtherThreatNear(x,y,others)
            && !map.Portals.Any(q=>Math.Abs(q.X-x)+Math.Abs(q.Y-y)<=1)
            && PlaytestKiting.HasRoom(x,y,(ax,ay,bx,by)=>CanHuntStep(world,map,ax,ay,bx,by)
                && !map.Portals.Any(q=>Math.Abs(q.X-bx)+Math.Abs(q.Y-by)<=1));
        return PlaytestKiting.Approach(map.Width,map.Height,p.X,p.Y,target.X,target.Y,
            (fx,fy,x,y)=>CanHuntStep(world,map,fx,fy,x,y) && Position(x,y),target.Id,(x,y)=>Position(x,y) && ClearNpcShot(world,target,x,y),PlaytestKiting.BowRange(p.Equipment.ElementAtOrDefault(3)) ?? 2,others);
    }

    private int? RangedEscape(RechargedWorldState world,WorldMap map,WorldNpc target)
    {
        if(world.Player is not {} p)return null;
        var now=Environment.TickCount64;
        var others=world.Npcs.Where(n=>n.Id!=target.Id && n.DiedMilliseconds is null
            && RetreatThreatRules.IsThreat(n,p.Id,now,npcs.Type(n.DefinitionId)==2))
            .Select(n=>(n.X,n.Y)).ToArray();
        bool Terrain(int x,int y)=>map.CanWalk(x,y)
            && !map.Portals.Any(q=>Math.Abs(q.X-x)+Math.Abs(q.Y-y)<=1);
        return PlaytestKiting.SeparationStep(map.Width,map.Height,p.X,p.Y,target.X,target.Y,others,
            (fx,fy,x,y)=>CanHuntStep(world,map,fx,fy,x,y),
            (x,y)=>Terrain(x,y) && PlaytestKiting.HasRoom(x,y,
                (fx,fy,nx,ny)=>Terrain(nx,ny) && CanHuntStep(world,map,fx,fy,nx,ny)));
    }

    private int? NearbyOpportunity(RechargedWorldState world, WorldMap map, WorldNpc primary,
        int[] definitions, int primarySteps, int[]? excluded, int? minHp = null)
        => NearbyOpportunity(world, map, primary, definitions.ToHashSet(), primarySteps,
            (excluded ?? []).ToHashSet(), world.Npcs, minHp);

    private int? NearbyOpportunity(RechargedWorldState world, WorldMap map, WorldNpc primary,
        IReadOnlySet<int> allowed, int primarySteps, IReadOnlySet<int> ignored,
        IReadOnlyCollection<WorldNpc> creatures, int? minHp)
    {
        // The caller supplies estimated easy definitions; the host enforces passive, fresh, local targets.
        if (world.Player is not {} p || p.Hp < (minHp ?? (int)Math.Ceiling(p.MaxHp * .95)))
            return null;
        var candidates = creatures.Where(n => !ignored.Contains(n.Id) && allowed.Contains(n.DefinitionId)
            && n.DefinitionId != primary.DefinitionId && FreshCreature(world, n, passiveOnly: true)
            && Math.Abs(n.X - p.X) + Math.Abs(n.Y - p.Y) <= 3).OrderBy(n => n.Id).ToArray();
        if (candidates.Length == 0)
            return null;

        bool Step(int fx, int fy, int x, int y) => CanHuntStep(world, map, fx, fy, x, y);
        var primaryGoals = new[]
        {
            (primary.Id, primary.X, primary.Y + 1), (primary.Id, primary.X - 1, primary.Y),
            (primary.Id, primary.X, primary.Y - 1), (primary.Id, primary.X + 1, primary.Y)
        };
        // All accepted detours start here and must be shorter than 3 steps.
        var approachField = WorldPathfinder.DistanceField(map.Width, map.Height, p.X, p.Y, Step, maxSteps: 2);
        int? selected = null;
        var shortest = 3;
        foreach (var n in candidates)
        foreach (var (x, y) in new[] { (n.X, n.Y + 1), (n.X - 1, n.Y), (n.X, n.Y - 1), (n.X + 1, n.Y) })
        {
            if (!approachField.TryGetValue((x, y), out var approach) || approach.Steps >= shortest)
                continue;
            var onward = WorldPathfinder.NearestGoal(map.Width, map.Height, x, y, primaryGoals, Step);
            if (onward is not {} remaining || approach.Steps + remaining.Steps > primarySteps + 2)
                continue;
            selected = n.Id;
            shortest = approach.Steps;
        }
        return selected;
    }

    private WorldPathResult? RetainHuntTarget(
        RechargedWorldState world, WorldMap map, IReadOnlyCollection<WorldNpc> creatures,
        IReadOnlySet<int> primaryIds, IReadOnlySet<int> secondaryIds, IReadOnlySet<int> excluded,
        int? preferredId, bool keepPreferred, int secondaryHealthFloor, out WorldNpc? selected)
    {
        selected = null;
        if (!keepPreferred || preferredId is not {} id)
            return null;

        var preferred = creatures.FirstOrDefault(n => n.Id == id && !excluded.Contains(n.Id)
            && ((primaryIds.Contains(n.DefinitionId) && HuntCreature(world, n))
                || (secondaryIds.Contains(n.DefinitionId) && FreshCreature(world, n, passiveOnly: true)
                    && world.Player!.Hp >= secondaryHealthFloor)));
        if (preferred is null)
            return null;

        var route = CreatureApproach(world, map, preferred);
        if (route is not null)
            selected = preferred;
        return route;
    }

    private WorldPathResult? SelectPrimaryHuntRoute(
        RechargedWorldState world, WorldMap map, IReadOnlyCollection<WorldNpc> creatures,
        IReadOnlySet<int> primaryIds, IReadOnlySet<int> excluded, int? preferredId)
    {
        var player = world.Player!;
        var candidates = creatures.Where(n => !excluded.Contains(n.Id)
            && primaryIds.Contains(n.DefinitionId) && HuntCreature(world, n)).ToArray();
        var goals = candidates.SelectMany(n => new[]
        {
            (n.Id, n.X, n.Y + 1), (n.Id, n.X - 1, n.Y),
            (n.Id, n.X, n.Y - 1), (n.Id, n.X + 1, n.Y)
        });
        var routes = WorldPathfinder.NearestGoalRoutes(
            map.Width, map.Height, player.X, player.Y, goals,
            (fx, fy, x, y) => CanHuntStep(world, map, fx, fy, x, y), preferredId);
        if (routes.Preferred is {} preferred
            && (routes.Nearest is null
                || HuntNavigationMemory.KeepPreferred(preferred.Steps, routes.Nearest.Value.Steps)))
            return preferred;
        return routes.Nearest;
    }

    private WorldPathResult? SelectSecondaryHuntRoute(
        RechargedWorldState world, WorldMap map, IReadOnlyCollection<WorldNpc> creatures,
        IReadOnlySet<int> primaryIds, IReadOnlySet<int> secondaryIds, IReadOnlySet<int> excluded,
        int secondaryHealthFloor)
    {
        if (secondaryIds.Count == 0 || world.Player!.Hp < secondaryHealthFloor)
            return null;

        var candidates = creatures.Where(n => !excluded.Contains(n.Id)
            && secondaryIds.Contains(n.DefinitionId) && !primaryIds.Contains(n.DefinitionId)
            && FreshCreature(world, n, passiveOnly: true));
        return CreatureRoute(world, map, candidates.Select(n => (n.Id, n.X, n.Y)));
    }

    private WorldNpc SelectHuntDetour(
        RechargedWorldState world, WorldMap map, IReadOnlyCollection<WorldNpc> creatures,
        WorldPathResult route, IReadOnlySet<int> primaryIds, IReadOnlySet<int> secondaryIds,
        IReadOnlySet<int> excluded, int? minHp)
    {
        var selected = creatures.First(n => n.Id == route.TargetId);
        if (secondaryIds.Count == 0 || !primaryIds.Contains(selected.DefinitionId))
            return selected;

        // Preserve every exclusion supplied by the owning job.
        var detourExcluded = excluded;
        var opportunity = NearbyOpportunity(world, map, selected, secondaryIds, route.Steps,
            detourExcluded, creatures, minHp);
        return opportunity is {} id ? creatures.First(n => n.Id == id) : selected;
    }

    private WorldNpc? EngagedPrimary(RechargedWorldState world,IReadOnlySet<int> primaryIds)
        => world.Npcs.Where(n=>primaryIds.Contains(n.DefinitionId) && n.DiedMilliseconds is null
                && CanResumeCreature(world,n))
            .OrderByDescending(n=>n.Hits.Where(hit=>hit.AttackerId==world.Player?.Id)
                .Select(hit=>hit.StartedMilliseconds).DefaultIfEmpty(n.AttackObservedMilliseconds ?? 0).Max())
            .FirstOrDefault();

    private bool ReachableKitingPrimary(RechargedWorldState world,WorldMap map,PlaytestCommand command)
    {
        var primaryIds=command.PrimaryDefinitions!.ToHashSet();
        var engaged=EngagedPrimary(world,primaryIds);
        return world.Npcs.Any(n=>primaryIds.Contains(n.DefinitionId)
            && (engaged is null || n.Id==engaged.Id)
            && command.ExcludeTargets?.Contains(n.Id)!=true
            && HuntCreature(world,n) && RangedApproach(world,map,n) is not null);
    }

    private object HuntTarget(RechargedWorldState world, WorldMap map, int? definition,
        int[]? excluded = null, int[]? opportunities = null, int? minHp = null,
        int? preferredTarget = null, int[]? primaryDefinitions = null,
        bool keepPreferred = false, bool kite = false, bool nearestRangedTarget = false)
    {
        if (!world.Entered || world.TransitionPending || world.Player is not {} player || definition is null)
            return new { available = false };

        var creatures = world.Npcs;
        var primaryIds = (primaryDefinitions ?? [definition.Value]).ToHashSet();
        var excludedIds = (excluded ?? []).ToHashSet();
        var secondaryIds = (opportunities ?? []).ToHashSet();
        var secondaryHealthFloor = minHp ?? (int)Math.Ceiling(player.MaxHp * .95);

        var engagedPrimary = kite ? EngagedPrimary(world,primaryIds) : null;
        var lostPrimary = kite && engagedPrimary is null ? LostPrimaryTarget(world,primaryIds,Environment.TickCount64) : null;
        var rangedRoutes=new Dictionary<int,WorldPathResult?>();
        var candidates=creatures.Where(n=>!excludedIds.Contains(n.Id)
            && (engagedPrimary is null || n.Id==engagedPrimary.Id)
            && (lostPrimary is null || primaryIds.Contains(n.DefinitionId))
            && (primaryIds.Contains(n.DefinitionId) && HuntCreature(world,n)
                || secondaryIds.Contains(n.DefinitionId) && (kite ? HuntCreature(world,n) : FreshCreature(world,n)))).ToArray();
        WorldPathResult? route;
        WorldNpc? selected;
        if (kite)
        {
            // Rank by the same safe firing positions the fight will actually use.
            var eligible = candidates.Where(n => primaryIds.Contains(n.DefinitionId)
                || player.Hp >= secondaryHealthFloor);
            foreach (var candidate in eligible)
                rangedRoutes[candidate.Id] = RangedApproach(world, map, candidate);
            selected = eligible.Where(n => rangedRoutes[n.Id].HasValue)
                .OrderByDescending(n => !nearestRangedTarget && primaryIds.Contains(n.DefinitionId))
                .ThenBy(n => rangedRoutes[n.Id]!.Value.Steps)
                .ThenByDescending(n => n.Id == preferredTarget)
                .ThenBy(n => n.Id)
                .FirstOrDefault();
            route = selected is null ? null : rangedRoutes[selected.Id];
        }
        else if ((route = RetainHuntTarget(world, map, creatures, primaryIds, secondaryIds,
            excludedIds, preferredTarget, keepPreferred, secondaryHealthFloor, out selected)) is null)
        {
            route = SelectPrimaryHuntRoute(world, map, creatures, primaryIds, excludedIds, preferredTarget)
                ?? SelectSecondaryHuntRoute(world, map, creatures, primaryIds, secondaryIds,
                    excludedIds, secondaryHealthFloor);
            if (route is {} candidate)
            {
                selected = SelectHuntDetour(world, map, creatures, candidate, primaryIds,
                    secondaryIds, excludedIds, minHp);
                // Final A* preserves attack-position tie policy after selecting an identity.
                route = CreatureApproach(world, map, selected);
            }
        }

        var rejected=candidates.Count(n=>rangedRoutes.ContainsKey(n.Id) && rangedRoutes[n.Id] is null);
        var selectionNote=route is not null?null:engagedPrimary is not null
            ?"Waiting for a safe approach to the primary already in combat."
            :lostPrimary is not null
            ?"Looking for the primary that moved out of view."
            :candidates.Length==0
            ?"No fresh, uncontested hunt targets are available."
            :kite && rejected==candidates.Length
            ?"Enemies are present, but no reachable ranged position clears nearby threats."
            :"Hunt targets are present, but no supported approach is reachable.";
        return new
        {
            available = true,
            grouped = primaryDefinitions is { Length: > 0 },
            selectionNote, candidateCount=candidates.Length, rejectedCount=rejected,
            mapId = world.CurrentMapId,
            target = route is {} found ? new
            {
                Id = found.TargetId,
                DefinitionId = selected!.DefinitionId,
                name = npcs.Name(selected.DefinitionId),
                steps = found.Steps,
                nextX = player.X + (found.Direction == 1 ? -1 : found.Direction == 3 ? 1 : 0),
                nextY = player.Y + (found.Direction == 2 ? -1 : found.Direction == 0 ? 1 : 0)
            } : null
        };
    }
}
