using Endless.Apple.Protocol;
using Endless.Apple.World;

internal static class NpcScenePoseTests
{
    public static int Run(string? root,string? previews)
    {
        var checks=0;void Check(bool ok,string why){if(!ok)throw new Exception(why);checks++;}
        var brief=new WorldNpcScenePose(1000,2);
        foreach(var (time,active) in new[]{(999,false),(1000,false),(1099,false),(1100,true),(1499,true),(1500,false)})
            Check(brief.Active(time)==active,"special pose follows the original counter boundaries");
        Check(new WorldNpcScenePose(1000,-1).Active(1499) && !new WorldNpcScenePose(1000,-1).Active(1500),"original negative counter is clamped to2");
        Check(new WorldNpcScenePose(1000,10000).Active(1001299) && !new WorldNpcScenePose(1000,10000).Active(1001300),"held pose remains bounded");
        var source=new WorldNpc(7,2,3,4,0);
        WorldCutscene Scene(int kind,int direction=2)=>new(new(1,[new(kind,314,direction),new(1,10)]),_=>2,false,1000);
        var scene=Scene(14);scene.Advance(1000,[source],null);
        Check(scene.Snapshot().Npcs.Single() is {Direction:2,ScenePose.CounterLimit:2,AttackStartedMilliseconds:null},"ESS14 sets a special pose rather than an attack");
        Check(source.ScenePose is null && source.Direction==0,"scene overrides never alter server NPC state");
        scene.Stop();Check(WorldCutscene.PresentNpcs([source],scene.Snapshot()).Single()==source,"stop restores the authoritative NPC");
        scene=Scene(15,9);scene.Advance(1000,[source],null);
        Check(scene.Snapshot().Npcs.Single() is {Direction:0,ScenePose.CounterLimit:10000},"ESS15 holds pose and preserves facing for an invalid direction");
        scene.Advance(5000,[source],null);Check(!scene.Playing && scene.Snapshot().Npcs.Length==0,"natural completion clears held poses");
        scene=new(new(1,[new(15,314,0),new(5,314),new(1,1)]),_=>2,false,0);scene.Advance(0,[source],null);
        Check(scene.Snapshot().Npcs.Length==0,"release returns scene NPC control without a lingering pose");
        scene=Scene(14);scene.Advance(1000,[],null);Check(scene.Snapshot().Npcs.Length==0,"missing NPC cannot materialize from a pose event");
        if(root is null)return checks;
        var art=new WorldArtwork(root);
        var definition=Enumerable.Range(1,art.Npcs.Count).First(id=>
        {
            var graphic=art.Npcs.Graphic(id);if(graphic is <=0 or >1600)return false;
            var first=(graphic-1)*40+1;
            return art.Archive(24).Bitmap(first).Height>=60 && art.Archive(24).HasVisibleBitmap(first+16) && art.Archive(24).HasVisibleBitmap(first+17)
                && !art.Archive(24).Bitmap(first).Rgba.SequenceEqual(art.Archive(24).Bitmap(first+16).Rgba);
        });
        var map=new WorldMap("Scene pose fixture",8,8,0,Enumerable.Range(0,14).Select(_=>(IReadOnlyList<MapTile>)Array.Empty<MapTile>()).ToArray());
        var camera=new WorldCamera(3,4,220,220);
        var idle=new WorldNpcIdleAnimation(_=>0);
        var held=source with {AnimationStartedMilliseconds=1000,ScenePose=new(1000,2)};
        foreach(var time in new[]{1000L,1100,1200,1400,1500,1600})idle.Update(map,[held],_=>1,time);
        Check(!idle.AlternateFrame(held),"idle animation pauses during a special pose without catching up on release");
        idle.Update(map,[held],_=>1,1700);Check(idle.AlternateFrame(held),"idle animation resumes after pose expiry");

        foreach(var direction in Enumerable.Range(0,4))
        {
            var npc=source with {DefinitionId=definition,Direction=direction};
            var posed=npc with {ScenePose=new(1000,2)};
            Raster Render(WorldNpc n,long time)=>WorldRenderer.Render(map,root,camera:camera,artwork:art,npcs:[n],presentationMilliseconds:time);
            var normal=Render(npc,1100);var shown=Render(posed,1100);
            Check(!normal.Rgba.SequenceEqual(shown.Rgba),"original special body differs from standing in each facing");
            Check(Render(posed,1500).Rgba.SequenceEqual(Render(npc,1500).Rgba),"expired pose returns to ordinary body");
            var attacking=npc with {AttackStartedMilliseconds=1100};
            Check(Render(attacking with {ScenePose=new(1000,2)},1100).Rgba.SequenceEqual(Render(attacking,1100).Rgba),"ordinary attack takes precedence over special pose");
            if(previews is not null)
            {
                Directory.CreateDirectory(previews);
                File.WriteAllBytes(Path.Combine(previews,$"npc-special-{direction}.png"),WorldRenderer.Png(shown));
                File.WriteAllBytes(Path.Combine(previews,$"npc-standing-{direction}.png"),WorldRenderer.Png(normal));
            }
        }
        Console.WriteLine($"Special scene pose original fixture: {definition} ({art.Npcs.Name(definition)}).");
        return checks;
    }
}
