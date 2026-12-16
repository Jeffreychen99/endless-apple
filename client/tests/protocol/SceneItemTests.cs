using Endless.Apple.Protocol;
using Endless.Apple.World;
internal static class SceneItemTests
{
    public static int Run(string? root)
    {
        var checks=0;void Check(bool ok,string why){if(!ok)throw new Exception(why);checks++;}
        WorldCutscene Scene(CutsceneEvent[] events,bool deferred=false)=>new(new(1,events),_=>null,deferred,0);
        var scene=Scene([new(25,2,4,5),new(25,3,4,5),new(1,1)]);
        Check(scene.Snapshot().Items.Length==0,"scene item invisible before timeline");scene.Advance(0,[],null);
        var items=scene.Snapshot().Items;Check(items.Length==2 && items[0] is {Id:70001,ItemId:2,Amount:1,X:4,Y:5} && items[1].ItemId==3,"verified item operand and position, duplicate visual sentinel supported");
        Check(scene.TakeClientSounds().SequenceEqual(new[]{91,91}) && scene.TakeClientSounds().Length==0 && scene.TakeSounds().Length==0,"item cues use client91 once each, never custom91");
        scene.Advance(399,[],null);Check(scene.Snapshot().Items.Length==2,"local items retained during scene wait");scene.Advance(400,[],null);Check(!scene.Playing && scene.Snapshot().Items.Length==0,"natural completion clears scene items");
        scene=Scene([new(25,2,4,5),new(1,1)],true);scene.Advance(1000,[],null);Check(scene.Snapshot().Items.Length==0,"deferred scene has no item before readiness");scene.Ready(1000);scene.Advance(1000,[],null);Check(scene.Snapshot().Items.Length==1,"readiness presents item once");scene.Stop();Check(scene.Snapshot().Items.Length==0,"explicit stop clears scene items");
        scene=Scene([new(25,0,4,5),new(25,64009,4,5),new(25,2,-1,5),new(25,2,250,5),new(25,2,4,-1),new(25,2,4,250),new(1,1)]);scene.Advance(0,[],null);Check(scene.Snapshot().Items.Length==0,"invalid presentation operands do not fabricate items");
        scene=Scene(Enumerable.Repeat(new CutsceneEvent(25,2,4,5),2000).Append(new(1,1)).ToArray());scene.Advance(0,[],null);Check(scene.Snapshot().Items.Length==64,"bounded scene item collection");
        Check(scene.TakeClientSounds().Length==32,"client sounds share the total pending sound bound");
        scene=Scene([new(25,2,4,5),new(101)]);scene.Advance(0,[],null);Check(scene.TakeClientSounds().SequenceEqual(new[]{91}),"last client cue survives natural completion");
        scene=Scene([new(25,2,4,5),new(1,1)]);scene.Advance(0,[],null);scene.Stop();Check(scene.TakeClientSounds().Length==0,"explicit stop discards client cues");
        if(root is not null)
        {
            Check(WorldSceneSound.RelativePath(91,WorldSoundBank.Client)=="sfx/client/sfx091.wav" && WorldSceneSound.RelativePath(91,(WorldSoundBank)99) is null,"sound banks have explicit fixed paths");
            var sound=File.ReadAllBytes(Path.Combine(root,WorldSceneSound.RelativePath(91,WorldSoundBank.Client)!));Check(sound.AsSpan(0,4).SequenceEqual("RIFF"u8) && sound.AsSpan(8,4).SequenceEqual("WAVE"u8),"original scene-item cue exists as WAV");
            var art=new WorldArtwork(root);var map=WorldMap.Load(File.ReadAllBytes(Path.Combine(root,"data","maps","00001.emf")));var x=map.Width/2;var y=map.Height/2;
            var id=Enumerable.Range(1,art.Items.Count).First(id=>art.Items.Find(id)?.Name=="Old Choppy");
            var camera=new WorldCamera(x,y,320,300);var source=new[]{new WorldGroundItem(7,1,100,x-1,y)};
            var normal=WorldRenderer.Render(map,root,[],camera,art,groundItems:source,presentationMilliseconds:0);
            scene=Scene([new(25,id,x,y),new(1,1)]);scene.Advance(0,[],null);var before=source.ToArray();
            var shown=WorldRenderer.Render(map,root,[],camera,art,groundItems:source,cutscene:scene.Snapshot(),presentationMilliseconds:0);
            Check(!shown.Rgba.SequenceEqual(normal.Rgba) && source.SequenceEqual(before),"original item artwork appears without changing authoritative ground collection");
            scene.Stop();Check(WorldRenderer.Render(map,root,[],camera,art,groundItems:source,cutscene:scene.Snapshot(),presentationMilliseconds:0).Rgba.SequenceEqual(normal.Rgba),"ending presentation removes only local prop pixels");
            var outside=new CutscenePresentation(1,"Playing","",null,[],[],null,100,true){Items=[new(70001,id,1,map.Width+1,y)]};
            Check(WorldRenderer.Render(map,root,[],camera,art,groundItems:source,cutscene:outside,presentationMilliseconds:0).Rgba.SequenceEqual(normal.Rgba),"optional out-of-bounds scene item does not draw into map void");
        }
        return checks;
    }
}
