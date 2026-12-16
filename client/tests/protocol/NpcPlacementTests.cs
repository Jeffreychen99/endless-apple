using Endless.Apple.Protocol;
using Endless.Apple.World;

internal static class NpcPlacementTests
{
    public static int Run(string root)
    {
        var checks=0;void Check(bool value,string why){if(!value)throw new Exception(why);checks++;}
        var original=File.ReadAllBytes(Path.Combine(root,"data/meta/mdat_npcs001.epf"));
        var catalog=NpcPlacementCatalog.Parse(original);
        Check(catalog.Find(6)==new NpcPlacementCatalog.Placement(-2,7,-8,-4),"Sky Fox original placement fields");
        Check(catalog.Offset(6,0)==(-2,9) && catalog.Offset(6,2)==(2,9),"Fox front/rear offsets include original floor half-height exactly once");
        Check(catalog.Offset(6,0,true)==(-10,13) && catalog.Offset(6,1,true)==(-10,5)
            && catalog.Offset(6,2,true)==(10,5) && catalog.Offset(6,3,true)==(10,13),"Contact offsets use official independent facing signs");
        Check(catalog.Offset(2,0)==(0,0),"Rat's existing tile-center correction remains intact");
        foreach(var bad in new[]{original[..12],original[..^1],original.Concat(new byte[]{1}).ToArray()})
        {try{NpcPlacementCatalog.Parse(bad);throw new Exception("Malformed NPC metadata accepted");}catch(InvalidDataException){checks++;}}
        var invalid=(byte[])original.Clone();invalid[13]=255;
        try{NpcPlacementCatalog.Parse(invalid);throw new Exception("Invalid coordinate accepted");}catch(InvalidDataException){checks++;}
        var art=new WorldArtwork(root,new(_=>0));
        var map=WorldMap.Load(File.ReadAllBytes(Path.Combine(root,"data/maps/00153.emf")));
        var actor=new WorldActor(1,"Fixture",map.Width/2,map.Height/2,0,0,0,1,0,100,100,new int[9]);
        // Exercise the actual native worker facade against the spectator's renderer,
        // rather than testing only the direct renderer both older fixtures used.
        foreach(var scale in new[]{.5,1.0,2.0})foreach(var facing in Enumerable.Range(0,4))
        {
            WorldNpc[] npcs=[new(2,187,actor.X+1,actor.Y,facing)];
            var input=new WorldFrameInput(map,1,0,320,480,scale,[actor],npcs,[],new HashSet<(int,int)>(),null,[],[],[],1,false,null,null,null,true,0);
            var worker=new WorldFrameRenderer(root,art);var picking=new WorldPicking();var target=new Raster(320,480,new byte[320*480*4]);
            var output=worker.Render(input,target,picking,0);
            var directPicking=new WorldPicking();var direct=WorldRenderer.Render(map,root,[actor],output.Camera,new WorldArtwork(root,new(_=>0)),npcs,scale:scale,picking:directPicking);
            Check(target.Rgba.SequenceEqual(direct.Rgba),"iPhone worker and spectator scene pixels agree at every facing and zoom");
            for(var y=0;y<480;y+=3)for(var x=0;x<320;x+=3)
                Check(picking.ActorAt(x,y)==directPicking.ActorAt(x,y) && picking.NpcAt(x,y)==directPicking.NpcAt(x,y),"Native worker retains direct renderer picking identities");
        }
        foreach(var direction in Enumerable.Range(0,4))
        {
            var nativeArt=new WorldArtwork(root,new(_=>0));var directArt=new WorldArtwork(root,new(_=>0));
            var worker=new WorldFrameRenderer(root,nativeArt);var motion=new WorldMotion();
            var camera=new WorldCamera(actor.X,actor.Y,320,480);
            var origin=new WorldNpc(2,187,actor.X+2,actor.Y,direction);
            var moved=origin with {X=origin.X+(direction==1?-1:direction==3?1:0),Y=origin.Y+(direction==0?1:direction==2?-1:0)};
            foreach(var time in new[]{0.0,.25,.375,.6})
            {
                WorldNpc[] npcs=[time==0?origin:moved];
                var input=new WorldFrameInput(map,1,0,320,480,1,[actor],npcs,[],new HashSet<(int,int)>(),null,[],[],[],1,false,null,null,null,true,0);
                var target=new Raster(320,480,new byte[320*480*4]);var picking=new WorldPicking();
                worker.Render(input,target,picking,time);
                motion.SetLocalIntent(1,false,time);
                motion.Update(new[]{(false,actor.Id,actor.X,actor.Y)}.Concat(npcs.Select(n=>(true,n.Id,n.X,n.Y))),time);
                var expected=WorldRenderer.Render(map,root,[actor],camera,directArt,npcs,motion:motion,seconds:time);
                Check(target.Rgba.SequenceEqual(expected.Rgba),"Moving Fox keeps identical native/direct artwork placement through interpolation and settlement");
            }
        }
        return checks;
    }
}
