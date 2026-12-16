using Endless.Apple.Protocol;
using Endless.Apple.World;
internal static class DesktopPlayerTileTests
{
    internal static int Run()
    {
        var checks=0;void Check(bool value,string why){if(!value)throw new Exception(why);checks++;}
        var layers=Enumerable.Range(0,14).Select(_=>(IReadOnlyList<MapTile>)Array.Empty<MapTile>()).ToArray();
        layers[3]=[new(9,10,1,8),new(10,9,1,8),new(11,10,1,8),new(10,11,1,8)];
        var map=new WorldMap("Stored tiles",20,20,0,layers);
        WorldActor Actor(int direction)=>new(1,"Synthetic",10,10,direction,0,0,1,0,100,100,new int[9]);
        foreach(var direction in new[]{0,1,2,3})
        {
            var tracker=new DesktopPlayerTiles();var motion=new WorldMotion();var actor=Actor(direction);
            motion.Update([(false,1,10,10)],0);tracker.Update(map,[actor],motion,0,0);
            var target=direction switch{0=>(10,11),1=>(9,10),2=>(10,9),_=>(11,10)};
            actor=actor with{X=target.Item1,Y=target.Item2};motion.Update([(false,1,actor.X,actor.Y)],.1);
            tracker.Update(map,[actor],motion,.1,100);
            Check(tracker.Positions[0]==(direction is 1 or 2?(10,10):target),"only raised-ground directions1/2 retain the old stored tile");
            tracker.Update(map,[actor],motion,.116,116);
            Check(tracker.Positions[0]==(direction is 1 or 2?(10,10):target),"higher display FPS does not advance the stored tile timer");
            tracker.Update(map,[actor],motion,.2,200);
            Check(tracker.Positions[0]==(direction is 1 or 2?(10,10):target),"native counter1 retains the raised-ground origin");
            tracker.Update(map,[actor],motion,.3,300);Check(tracker.Positions[0]==target,"native counter2 commits the stored tile");
        }
        var ordinary=map with{Layers=Enumerable.Range(0,14).Select(_=>(IReadOnlyList<MapTile>)Array.Empty<MapTile>()).ToArray()};
        var tiles=new DesktopPlayerTiles();var moving=new WorldMotion();var person=Actor(1);
        moving.Update([(false,1,10,10)],0);tiles.Update(ordinary,[person],moving,0,0);
        person=person with{X=9};moving.Update([(false,1,9,10)],.1);tiles.Update(ordinary,[person],moving,.1,100);
        Check(tiles.Positions[0]==(9,10),"ordinary ground copies the player tile immediately, independently of body interpolation");
        tiles.Update(map,[Actor(1)],null,.2,200);tiles.Update(map,[Actor(1) with{X=9}],null,.3,300);
        Check(tiles.Positions[0]==(9,10),"instant raised-ground relocation does not create a walking delay");
        tiles.Update(map,[],null,.4,400);Check(tiles.Positions.IsEmpty,"despawn removes stored players");
        var two=new[]{Actor(0),Actor(0) with{Id=2,X=15,Y=15}};tiles.Update(map,two,null,.5,500);
        Check(tiles.Positions.Length==2 && tiles.Positions.Contains((15,15)),"all stored players participate, not only the local character");
        tiles.Update(map,two,null,.4,400);Check(tiles.Positions.Length==2,"timer rollback rebuilds stored-player state");
        var allocated=GC.GetAllocatedBytesForCurrentThread();
        for(var i=6;i<1006;i++)tiles.Update(map,two,null,i*.1,i*100);
        Check(GC.GetAllocatedBytesForCurrentThread()==allocated,"stored-player ticks allocate nothing after preparation");
        return checks;
    }
}
