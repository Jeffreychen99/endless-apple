using Endless.Apple.Protocol;
using Endless.Apple.World;

internal static class CharacterHopTests
{
    public static int Run(string? root)
    {
        var checks=0;void Check(bool ok,string why){if(!ok)throw new Exception("Character hop: "+why);checks++;}
        var layers=Enumerable.Range(0,14).Select(_=>(IReadOnlyList<MapTile>)Array.Empty<MapTile>()).ToArray();
        var plain=new WorldMap("Hop fixture",12,12,0,layers);
        var stone=plain with {TileTypes=new Dictionary<(int,int),int>{{(5,5),33}}};
        var actor=new WorldActor(1,"Preview",5,5,3,0,0,1,0,100,100,new int[9]);
        const long now=1000;
        foreach(var direction in new[]{(X:1,Y:0),(X:-1,Y:0),(X:0,Y:1),(X:0,Y:-1)})
        foreach(var entering in new[]{false,true})
        {
            var from=entering?(X:5-direction.X,Y:5-direction.Y):(X:5,Y:5);
            var to=(X:from.X+direction.X,Y:from.Y+direction.Y);
            var motion=new WorldMotion();motion.SetLocalIntent(1,true,0);motion.Update([(false,1,from.X,from.Y)],0);
            motion.Update([(false,1,from.X,from.Y)],1,to);
            foreach(var sample in new[]{(P:0.0,H:0),(P:.2,H:8),(P:.4,H:16),(P:.5,H:16),(P:.6,H:16),(P:.8,H:8),(P:1.0,H:0)})
                Check(CharacterHop.Height(stone,motion,actor,1+sample.P*WorldMovementTiming.WalkSeconds,now)==sample.H,"enter/leave arc in all four directions");
            var height=CharacterHop.Height(stone,motion,actor,1.1,now);
            motion.Update([(false,1,to.X,to.Y)],1.1);
            Check(CharacterHop.Height(stone,motion,actor,1.1,now)==height,"matching acknowledgement preserves airborne height");
            motion.SetLocalIntent(1,false,1.1);
            Check(CharacterHop.Height(stone,motion,actor,1.1,now)==height,"release preserves height before settling");
            Check(CharacterHop.Height(stone,motion,actor,1+WorldMovementTiming.WalkSeconds+.001,now)==0,"release lands at the original walking pace");
            motion.Update([(false,1,to.X,to.Y)],2);
            Check(CharacterHop.Height(stone,motion,actor,2,now)==0,"late acknowledgement does not replay a hop");
        }
        var walk=new WorldMotion();walk.Update([(false,1,4,5)],0);walk.Update([(false,1,5,5)],1);
        Check(CharacterHop.Height(plain,walk,actor,1.1,now)==0,"ordinary ground does not hop");
        foreach(var type in new[]{29,30,34,35})
            Check(CharacterHop.Height(plain with {TileTypes=new Dictionary<(int,int),int>{{(5,5),type}}},walk,actor,1.1,now)==0,"classic and other current special IDs do not trigger hops");
        Check(CharacterHop.Height(stone,walk,actor with {Sitting=true},1.1,now)==0,"seated pose takes priority");
        Check(CharacterHop.Height(stone,walk,actor with {Hp=0},1.1,now)==0,"dead players do not hop");
        Check(CharacterHop.Height(stone,walk,actor with {AttackStartedMilliseconds=now},1.1,now)==0,"attack pose takes priority");
        Check(CharacterHop.Height(stone,walk,actor with {CastStartedMilliseconds=now},1.1,now)==0,"casting pose takes priority");
        walk.Update([(false,1,10,10)],1.15);
        Check(CharacterHop.Height(stone,walk,actor,1.16,now)==0,"teleports have no airborne interpolation");
        var corner=new WorldMotion();corner.Update([(false,1,4,5)],0);corner.Update([(false,1,5,5)],1);
        var before=CharacterHop.Height(stone,corner,actor,1.2,now);corner.Update([(false,1,5,6)],1.2);
        Check(CharacterHop.Height(stone,corner,actor,1.2,now)==before,"early corner retains the current arc and axis");
        Check(stone.CanWalk(5,5)==plain.CanWalk(5,5) && !stone.CanStep(4,5,6,5,new WorldDoors()),"hop presentation grants no longer step or collision exception");
        if(root is not null)
        {
            var real=WorldMap.Load(File.ReadAllBytes(Path.Combine(root,"data/maps/00018.emf")));
            Check(CharacterHop.IsHopTile(real,22,6) && CharacterHop.IsHopTile(real,23,6),"current Aeven West stepping stones use type33");
            var art=new WorldArtwork(root);
            var weapon=Enumerable.Range(1,art.Items.Count).First(id=>art.Items.Find(id)?.Type==10 && art.Items.Find(id)!.Graphic>0);
            actor=actor with {Equipment=[0,0,0,weapon,0]};
            var motion=new WorldMotion();motion.Update([(false,1,4,5)],0);motion.Update([(false,1,5,5)],1);
            var reference=new WorldMotion();reference.Update([(false,1,4,5)],0);reference.Update([(false,1,5,5)],1.025);
            var camera=new WorldCamera(4.4,5,240,240);var originalPicking=new WorldPicking();var hopPicking=new WorldPicking();
            // Ordinary motion is still on walking frame0; the hopper has reached
            // frame1. Both are camera-centered: the airborne pose must stay fixed.
            var original=WorldRenderer.Render(plain,root,[actor],camera,art,motion:reference,seconds:1.125,picking:originalPicking);
            var hopped=WorldRenderer.Render(stone,root,[actor],new WorldCamera(4.5,5,240,240),art,motion:motion,seconds:1.125,picking:hopPicking);
            var pixels=true;var picking=true;var visible=false;
            for(var y=20;y<220;y++)for(var x=0;x<240;x++)
            {
                pixels &= hopped.Rgba.AsSpan((y*240+x)*4,4).SequenceEqual(original.Rgba.AsSpan(((y+16)*240+x)*4,4));
                picking &= hopPicking.ActorAt(x,y)==originalPicking.ActorAt(x,y+16);
                visible |= hopPicking.ActorAt(x,y)==actor.Id;
            }
            Check(pixels,"original body, hair and equipment share exactly the desktop apex lift");
            Check(picking && visible,"picking follows the airborne sprite rather than its old ground silhouette");
            var speaking=actor with {Speech=new WorldSpeech("Hello",Environment.TickCount64)};
            var a=new List<WorldSpeechPlacement>();var b=new List<WorldSpeechPlacement>();
            WorldRenderer.Render(plain,root,[speaking],camera,art,motion:motion,seconds:1.1,speechPlacements:a);
            WorldRenderer.Render(stone,root,[speaking],camera,art,motion:motion,seconds:1.1,speechPlacements:b);
            Check(a.Single().HeadY-b.Single().HeadY==16,"speech follows the same lifted head anchor");
        }
        return checks;
    }
}
