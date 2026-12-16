using Endless.Apple.Protocol;
using Endless.Apple.World;
internal static class MotionHandoffTests
{
    public static int Run(string root)
    {
        var checks=0;
        var map=new WorldMap("Handoff",30,30,0,Enumerable.Range(0,14).Select(_=>(IReadOnlyList<MapTile>)Array.Empty<MapTile>()).ToArray());
        var art=new WorldArtwork(root);
        foreach(var walk in Enumerable.Range(0,4))foreach(var dashDirection in Enumerable.Range(0,4))
        {
            int Dx(int d)=>d==1?-1:d==3?1:0;int Dy(int d)=>d==2?-1:d==0?1:0;
            var who=new WorldActor(42,"Fixture",12,12,walk,0,0,1,0,100,100,new int[9]);
            var renderer=new WorldFrameRenderer(root,art);var target=new Raster(128,128,new byte[128*128*4]);var picking=new WorldPicking();
            var input=new WorldFrameInput(map,1,0,128,128,1,[who],[],[],new HashSet<(int,int)>(),null,[],[],[],42,true,null,null,null,true,0){PresentationMilliseconds=0};
            renderer.Render(input,target,picking,0);
            who=who with {X=12+Dx(walk),Y=12+Dy(walk)};
            input=input with {Actors=[who],PresentationMilliseconds=1000};renderer.Render(input,target,picking,1);
            var before=renderer.Render(input with {PresentationMilliseconds=1100},target,picking,1.1).PlayerPosition!.Value;
            var dashed=who with {X=who.X+Dx(dashDirection)*2,Y=who.Y+Dy(dashDirection)*2,Direction=dashDirection,
                DashPresentation=new(who.X,who.Y,who.X+Dx(dashDirection)*2,who.Y+Dy(dashDirection)*2,1100)};
            var dashInput=input with {Actors=[dashed],PresentationMilliseconds=1100};
            var during=renderer.Render(dashInput,target,picking,1.1).PlayerPosition!.Value;
            if(Math.Abs(during.X-before.X)>.0001 || Math.Abs(during.Y-before.Y)>.0001)
                throw new Exception($"Walk-to-Dash teleported from {before} to {during} at the same presentation time");checks++;
            foreach(var age in new[]{25,75,150,200})
            {
                var frame=renderer.Render(dashInput with {PresentationMilliseconds=1100+age},target,picking,1.1+age/1000.0);
                if(age==200 && frame.PlayerPosition!=new ScenePosition(dashed.X,dashed.Y))throw new Exception("Dash did not finish at its authoritative endpoint");
                var repeated=renderer.Render(dashInput with {PresentationMilliseconds=1100+age},target,picking,1.1+age/1000.0);
                if(repeated.PlayerPosition!=frame.PlayerPosition)throw new Exception("Repeated Dash snapshot restarted the handoff");checks++;
            }
        }
        foreach(var direction in Enumerable.Range(0,4))
        {
            var dx=direction==1?-1:direction==3?1:0;var dy=direction==2?-1:direction==0?1:0;
            var actor=new WorldActor(42,"Timed",12,12,direction,0,0,1,0,100,100,new int[9]);
            var renderer=new WorldFrameRenderer(root,art);var target=new Raster(128,128,new byte[128*128*4]);var picking=new WorldPicking();
            var input=new WorldFrameInput(map,1,0,128,128,1,[actor],[],[],new HashSet<(int,int)>(),null,[],[],[],42,true,null,null,null,true,0){PresentationMilliseconds=0,LocalPrediction=true};
            renderer.Render(input,target,picking,0);
            for(var step=1;step<=30;step++)
            {
                var sent=1000+(step-1)*WorldMovementTiming.WalkMilliseconds;
                actor=actor with {X=12+dx*step,Y=12+dy*step};
                // Snapshot/render scheduling must not become a second movement clock.
                var delay=step%2==0?30:10;
                var shown=renderer.Render(input with {Actors=[actor],PresentationMilliseconds=sent+delay,LocalStepStartedMilliseconds=sent},target,picking,(sent+delay)/1000.0).PlayerPosition!.Value;
                var travel=step-1+delay/(double)WorldMovementTiming.WalkMilliseconds;
                if(Math.Abs(shown.X-(12+dx*travel))>.00001 || Math.Abs(shown.Y-(12+dy*travel))>.00001)
                    throw new Exception($"Local step restarted at render time rather than dispatch: step={step}, delay={delay}ms, shown={shown}");checks++;
            }
        }
        // A skipped first snapshot/early acknowledgement must not restart its
        // completed tile when the second sent step finally reaches the worker.
        foreach(var acknowledged in new[]{false,true})
        {
            var who=new WorldActor(42,"Skipped",12,12,3,0,0,1,0,100,100,new int[9]);
            var renderer=new WorldFrameRenderer(root,art);var target=new Raster(128,128,new byte[128*128*4]);var picking=new WorldPicking();
            var input=new WorldFrameInput(map,1,0,128,128,1,[who],[],[],new HashSet<(int,int)>(),null,[],[],[],42,true,null,null,null,true,0){LocalPrediction=true,PresentationMilliseconds=0};
            renderer.Render(input,target,picking,0);
            var latest=input with {Actors=[who with {X=13,Y=13}],Destination=acknowledged?null:(13,13),MovementVia=(13,12),LocalStepStartedMilliseconds=1360,PresentationMilliseconds=1432};
            var shown=renderer.Render(latest,target,picking,1.432).PlayerPosition!.Value;
            if(Math.Abs(shown.X-13)>.00001 || Math.Abs(shown.Y-12.2)>.00001)throw new Exception("Skipped walking snapshot replayed an already-completed old tile");checks++;
        }
        return checks;
    }
}
