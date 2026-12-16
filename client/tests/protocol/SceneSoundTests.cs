using Endless.Apple.Protocol;
internal static class SceneSoundTests
{
    public static int Run(string? root)
    {
        var checks=0;void Check(bool ok,string why){if(!ok)throw new Exception(why);checks++;}
        WorldCutscene Scene(CutsceneEvent[] events,bool deferred=false)=>new(new(1,events),_=>null,deferred,0);
        var scene=Scene([new(21,3),new(1,1),new(21,4),new(101)]);
        Check(scene.TakeSounds().Length==0,"no sound before timeline advancement");scene.Advance(0,[],null);
        Check(scene.TakeSounds().SequenceEqual(new[]{3}) && scene.TakeSounds().Length==0,"one-shot cue consumed once");
        Check(!scene.Advance(399,[],null) && scene.TakeSounds().Length==0,"wait does not replay cues");scene.Advance(400,[],null);
        Check(!scene.Playing && scene.TakeSounds().SequenceEqual(new[]{4}) && scene.TakeCompletion()==1,"last cue survives natural completion");
        scene=Scene([new(21,3),new(1,1)],true);scene.Advance(2000,[],null);
        Check(scene.TakeSounds().Length==0,"deferred scene remains silent");scene.Ready(2000);scene.Advance(2000,[],null);
        Check(scene.TakeSounds().SequenceEqual(new[]{3}),"ready begins current cues without catch-up");
        scene=Scene([new(21,3),new(1,1)]);scene.Advance(0,[],null);scene.Stop();Check(scene.TakeSounds().Length==0,"explicit cancellation discards queued sound");
        scene=Scene([new(21,0),new(21,-1),new(21,1000),new(31,3),new(34,3),new(35,3),new(1,1)]);scene.Advance(0,[],null);
        Check(scene.TakeSounds().Length==0,"unknown banks and no-op kind31 never become audio");
        scene=Scene(Enumerable.Repeat(new CutsceneEvent(21,3),2000).Append(new(1,1)).ToArray());scene.Advance(0,[],null);
        Check(scene.TakeSounds().Length==32,"bounded pending cues under an oversized sequence");
        foreach(var id in new[]{1,34,999})Check(WorldSceneSound.RelativePath(id)==$"sfx/custom/sfx{id:000}.wav","verified custom bank path");
        foreach(var id in new[]{int.MinValue,-1,0,1000,int.MaxValue})Check(WorldSceneSound.RelativePath(id) is null,"no arbitrary path from invalid ID");
        if(root is not null)
        {
            foreach(var bank in new[]{WorldSoundBank.Npc,WorldSoundBank.Voice})
                Check(File.Exists(Path.Combine(root,WorldSceneSound.RelativePath(1,bank)!)),"server sound banks resolve the shipped WAVs");
            var items=Endless.Apple.World.ItemCatalog.Load(root);
            var boxes=Enumerable.Range(1,items.Count).Select(items.Find).Where(item=>item is {Type:35,InventoryGraphic:>0}).ToArray();
            Check(boxes.Length>0,"original catalog includes custom sound boxes");
            foreach(var box in boxes)Check(WorldItemUse.SupportsItem(box!.Type,box.EffectTarget) && File.Exists(Path.Combine(root,WorldSceneSound.RelativePath(box.EffectTarget)!)),"original sound-box target maps to a bundled custom WAV");
            var cues=Directory.GetFiles(Path.Combine(root,"data","scene"),"*.ess").SelectMany(file=>WorldCutsceneScript.Parse(int.Parse(Path.GetFileNameWithoutExtension(file)[3..]),File.ReadAllBytes(file)).Events).Where(e=>e.Kind==21).Select(e=>e.A).Distinct().Order().ToArray();
            Check(cues.Length>0,"shipped scripts contain actual custom sound cues");
            foreach(var id in cues)
            {
                var path=WorldSceneSound.RelativePath(id);Check(path is not null,"shipped sound ID in supported path range");
                var bytes=File.ReadAllBytes(Path.Combine(root,path!));Check(bytes.Length<8_000_000 && bytes.AsSpan(0,4).SequenceEqual("RIFF"u8) && bytes.AsSpan(8,4).SequenceEqual("WAVE"u8),"original scene cue has bounded WAV asset");
            }
        }
        return checks;
    }
}
