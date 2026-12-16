using Endless.Apple.World;
using Endless.Apple.Protocol;

internal static class LocalWalkCadenceTests
{
    public static int Run()
    {
        var checks=0;
        void Check(bool value,string why){if(!value)throw new Exception("Local walking: "+why);checks++;}
        foreach(var direction in new[]{(X:1,Y:0),(X:-1,Y:0),(X:0,Y:1),(X:0,Y:-1)})
        foreach(var intervals in new[]{new[]{.375},new[]{.4},new[]{.36,.39},new[]{.39,.42}})
        {
            var motion=new WorldMotion();motion.SetLocalIntent(1,true,0);motion.Update([(false,1,0,0)],0);
            double start=1,last=0,lastSample=1;var stalls=0;var samples=0;var bounded=true;var constantSpeed=true;var onAxis=true;var joined=true;
            for(var step=1;step<=24;step++)
            {
                var origin=(X:(step-1)*direction.X,Y:(step-1)*direction.Y);
                var target=(X:step*direction.X,Y:step*direction.Y);
                // One legal sent tile, confirmed mid-segment. Matching acknowledgements
                // must not restart presentation; no future tile is ever supplied.
                var joint=motion.Position(false,1,start);
                motion.Update([(false,1,origin.X,origin.Y)],start,target);
                joined &= motion.Position(false,1,start)==joint;
                var interval=intervals[(step-1)%intervals.Length];
                for(var elapsed=.01;elapsed<interval-.001;elapsed+=.01)
                {
                    if(elapsed>=.1)motion.Update([(false,1,target.X,target.Y)],start+elapsed);
                    var p=motion.Position(false,1,start+elapsed);var distance=p.X*direction.X+p.Y*direction.Y;
                    bounded &= distance>=last && distance<=step;
                    constantSpeed &= distance-last<=(start+elapsed-lastSample)/WorldMovementTiming.WalkSeconds+.000001;
                    lastSample=start+elapsed;
                    onAxis &= p.X*direction.Y-p.Y*direction.X==0;
                    if(step>6){samples++;if(distance-last<.000001)stalls++;}
                    last=distance;
                }
                start+=interval;
            }
            Check(bounded,"travel stays monotonic and within the sent destination");
            Check(onAxis && joined,"straight walking stays on axis and joins segments without snapping");
            Check(samples>300 && constantSpeed && stalls<=samples/3,$"fixed travel speed; gaps reflect actual {string.Join('/',intervals)}s dispatch delays ({stalls} stopped samples)");
            motion.SetLocalIntent(1,false,start);
            Check(motion.Position(false,1,start+.371)==new ScenePosition(24*direction.X,24*direction.Y)
                && motion.WalkingFrame(false,1,start+.371) is null,"release finishes the sent segment at walking pace and ends the stride");
        }
        var sustained=new WorldMotion();sustained.SetLocalIntent(1,true,0);sustained.Update([(false,1,0,0)],0);
        for(var step=1;step<=120;step++)
        {
            var at=1+(step-1)*WorldMovementTiming.WalkSeconds;
            sustained.Update([(false,1,step,0)],at,predictedLocal:true);
            Check(Math.Abs(sustained.Position(false,1,at+WorldMovementTiming.WalkSeconds/2).X-(step-.5))<.000001,"sustained hold keeps the same mid-step speed without accumulating lag");
        }
        var gait=new WorldMotion();gait.SetLocalIntent(1,true,0);gait.Update([(false,1,0,0)],0);
        gait.Update([(false,1,0,0)],1,(1,0));gait.Update([(false,1,1,0)],1.1);
        gait.Update([(false,1,1,0)],1.41,(2,0));
        // Local stride stays at fixed speed even when the next dispatch is later.
        Check(gait.WalkingFrame(false,1,1.6044)==3 && Math.Abs(gait.Position(false,1,1.6044).X-1.54)<.000001,"late dispatch cannot slow local travel or its foot phase");
        var frame=gait.WalkingFrame(false,1,1.6044);gait.SetLocalIntent(1,false,1.6044);
        Check(gait.WalkingFrame(false,1,1.6044)==frame,"release preserves the current foot pose before settling");
        gait.Update([(false,1,2,0)],1.8);
        Check(gait.Position(false,1,1.9)==new ScenePosition(2,0) && gait.WalkingFrame(false,1,1.9) is null,"matching late acknowledgement never replays a released tile");
        gait.SetLocalIntent(1,true,3);gait.Update([(false,1,2,0)],3,(3,0));
        Check(gait.Position(false,1,3.361)==new ScenePosition(3,0),"a fresh hold resets to the normal first-step duration");
        gait.Update([(false,1,3,0)],3.5);
        Check(gait.Position(false,1,4)==new ScenePosition(3,0),"waiting never predicts another tile");
        gait.Update([(false,1,3,0)],5,(4,0));
        Check(gait.Position(false,1,5.361)==new ScenePosition(4,0),"long stalls do not stretch later animation or create catch-up steps");
        foreach(var release in new[]{.01,.08,.17,.24})
        foreach(var direction in new[]{(X:1,Y:0),(X:-1,Y:0),(X:0,Y:1),(X:0,Y:-1)})
        {
            var released=new WorldMotion();var held=new WorldMotion();
            foreach(var motion in new[]{released,held})
            {motion.SetLocalIntent(1,true,0);motion.Update([(false,1,0,0)],0);motion.Update([(false,1,direction.X,direction.Y)],1);}
            released.SetLocalIntent(1,false,1+release);
            for(var t=1+release;t<1.36;t+=.005)
            {
                Check(released.Position(false,1,t)==held.Position(false,1,t),"release cannot accelerate or snap a sent segment");
                Check(released.WalkingFrame(false,1,t)==held.WalkingFrame(false,1,t),"release keeps feet synchronized with unchanged travel");
            }
            Check(released.WalkingFrame(false,1,1.361) is null,"release has no stationary foot shuffle after arrival");
        }
        var late=new WorldMotion();late.SetLocalIntent(1,false,0);late.Update([(false,1,0,0)],0);
        late.Update([(false,1,2,0)],1,localVia:(1,0),predictedLocal:true);
        Check(Math.Abs(late.Position(false,1,1.144).X-.4)<.000001,"two sent tiles received after release retain normal speed");
        Check(late.Position(false,1,1.721)==new ScenePosition(2,0) && late.WalkingFrame(false,1,1.721) is null,"two-tile settlement stops at its sent destination");
        return checks;
    }
}
