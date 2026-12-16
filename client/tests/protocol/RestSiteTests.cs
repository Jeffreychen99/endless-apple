using Endless.Apple.Playtest;
using Endless.Apple.Protocol;
using Endless.Apple.World;

internal static class RestSiteTests
{
    public static int Run()
    {
        var checks=0;
        void Check(bool value,string note){checks++;if(!value)throw new Exception(note);}
        WorldMap Map(IReadOnlySet<(int,int)>? walls=null)=>new("Rest geometry",20,12,0,
            Enumerable.Range(0,14).Select(_=>(IReadOnlyList<MapTile>)Array.Empty<MapTile>()).ToArray())
            {RestrictedTiles=walls??new HashSet<(int,int)>()};
        var open=Map();var doors=new WorldDoors();
        var distances=WorldPathfinder.DistanceField(7,1,[(-1,0),(1,0),(1,0),(5,0)],(_,_,_,_)=>true,maxSteps:2);
        Check(distances.Count==7 && distances[(3,0)] is {Steps:2,Direction:3}
            && distances[(4,0)] is {Steps:1,Direction:1},"nearest origin wins, preserving input order on ties");
        var limited=WorldPathfinder.DistanceField(7,1,[(1,0),(5,0),(6,0)],(_,_,_,_)=>true,maxTiles:2);
        Check(limited.Count==2 && limited.ContainsKey((1,0)) && limited.ContainsKey((5,0)),
            "origin seeding respects the tile budget");
        Check(!PlaytestRestSite.ThreatsSeparated(open,doors,4,4,[(6,4)]),"reachable creature prevents unguarded rest");
        Check(!PlaytestRestSite.ThreatsSeparated(open,doors,4,4,[(5,4)]),"adjacent attacker is never separated");
        var sealedRoom=Map(Enumerable.Range(0,12).Select(y=>(5,y)).ToHashSet());
        Check(PlaytestRestSite.ThreatsSeparated(sealedRoom,doors,4,4,[(6,4)]),"sealed neighboring room does not block rest");
        Check(!PlaytestRestSite.ThreatsSeparated(sealedRoom,doors,4,4,[(6,4),(3,4)]),"sealed room cannot hide a reachable attacker");
        var directional=Map() with {TileTypes=new Dictionary<(int,int),int>{[(4,4)]=3}};
        foreach(var layout in new[]{open,sealedRoom,directional})
        {
            (int X,int Y)[] enemies=[(8,4),(15,6),(8,4)];
            var field=PlaytestMiningThreats.AttackField(layout,doors,enemies,17);
            for(var y=0;y<layout.Height;y++)
            for(var x=0;x<layout.Width;x++)
            {
                if(!PlaytestRestSite.IsTerrain(layout,x,y))continue;
                var reverse=PlaytestMiningThreats.AttackSteps(layout,doors,x,y,enemies)!.Value;
                Check(field(x,y)==Math.Min(reverse,17),"rest planner agrees with the terrain-aware arrival check");
            }
        }
        MiningRestRoute? Plan(int enemyX,MiningRestRoute? prior=null,bool damaged=false)
            =>PlaytestRestSite.PlanHuntRest(open,doors,10,4,[(enemyX,4)],
                (fx,fy,x,y)=>y==4 && x>=10 && open.CanStep(fx,fy,x,y,doors),
                (x,y)=>damaged && x>=17,(_,_)=>0,prior);
        var route=Plan(0);
        Check(route is {X:18,Y:4},"prefer a buffered seat within four extra steps");
        Check(Plan(4,route) is {X:18,Y:4},"retain a seat with thirteen steps of separation");
        Check(!PlaytestRestSite.CanContinueHuntRest(10,4,[(7,4)],null),"initial escape still has priority");
        Check(PlaytestRestSite.CanContinueHuntRest(10,4,[(8,5),(6,4)],route),
            "allow a fresh route check instead of reversing at three tiles");
        Check(!PlaytestRestSite.CanContinueHuntRest(10,4,[(6,4),(9,5)],route),
            "a second enemy two tiles away restores immediate escape priority");
        Check(PlaytestRestSite.PlanHuntRest(open,doors,10,4,[(7,4)],(_,_,_,_)=>false,
            (_,_)=>false,(_,_)=>0,route) is null,"a blocked route cannot override immediate escape");
        Check(Plan(5,route) is null,"twelve steps suffice for arrival but not to plan further movement");
        Check(Plan(0,route,true) is {X:15,Y:4},"recent damage invalidates an otherwise appealing destination");
        Check(!PlaytestRestSite.HasSingleApproach(open,doors,4,4),"open ground has multiple approaches");
        var corner=Map(new HashSet<(int,int)>{(4,3),(3,4),(4,5)});
        var far=new WorldNpc(1,838,14,4,0);
        Check(PlaytestRestSite.QuietHold(corner,doors,4,4,[far],_=>true),"passive distant spawn permits a protected seat");
        Check(!PlaytestRestSite.QuietHold(corner,doors,4,4,[far],_=>false)
            && !PlaytestRestSite.QuietHold(corner,doors,4,4,[far,far with {X=13}],_=>true)
            && !PlaytestRestSite.QuietHold(open,doors,4,4,[far],_=>true),
            "pursuit, a closer second enemy or open ground prevent protected rest");
        Check(PlaytestRestSite.HasSingleApproach(corner,doors,4,4),"three walls leave one attack approach");
        var pocket=Map(new HashSet<(int,int)>{(4,3),(3,4)});
        Check(!PlaytestRestSite.HasSingleApproach(pocket,doors,4,4),"two-entry pocket retains overrun protection");
        foreach(var (kind,dx,dy) in new[]{(40,0,-1),(41,1,0),(42,0,1),(43,-1,0)})
        {
            var bed=Map() with {TileTypes=new Dictionary<(int,int),int>{{(4,4),kind}},
                Portals=[new(4+dx,4+dy,0,DestinationMapId:55)]};
            Check(PlaytestSeatWait.IsTravelSeat(bed,4,4),"travel seats support every facing direction");
            Check(!PlaytestSeatWait.IsTravelSeat(bed with {Portals=[]},4,4),"ordinary chairs do not retain a transfer wait");
        }
        Check(!PlaytestSeatWait.IsTravelSeat(Map() with {Portals=[new(4,3,0,DestinationMapId:55)]},4,4),"floor beside portal is not a travel seat");
        var seat=new PlaytestSeatWait();seat.Confirm(55,2,4,4,50,1000);
        Check(seat.Pending(55,2,4,4,true,true,80,2000),"confirmed travel seat retains delayed transfer above reserve");
        Check(!seat.Pending(55,2,4,4,true,true,50,2000),"travel seat never suppresses escape at HP reserve");
        seat.Confirm(55,2,4,4,50,1000);
        Check(!seat.Pending(55,2,5,4,false,false,80,2000),"standing or displacement ends travel seat wait");
        seat.Confirm(55,2,4,4,50,1000);
        Check(!seat.Pending(55,3,4,4,true,true,80,2000),"new scene cannot inherit a travel seat hold");
        seat.Confirm(55,2,4,4,50,1000);
        Check(!seat.Pending(55,2,4,4,true,true,80,121000),"travel seat wait remains bounded");
        return checks;
    }
}
