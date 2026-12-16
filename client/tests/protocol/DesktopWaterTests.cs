using Endless.Apple.Protocol;
using Endless.Apple.World;
internal static class DesktopWaterTests
{
    internal static int Run(string root,string? previews)
    {
        var checks=0;void Check(bool value,string why){if(!value)throw new Exception(why);checks++;}
        Check(WorldEffectArtwork.BlendChannel(255,3,WorldEffectArtwork.NativeHalfBlend,255)==128,
            "original half blend truncates both operands independently");
        var original=WorldMap.Load(File.ReadAllBytes(Path.Combine(root,"data/maps/00021.emf")));
        var actor=new WorldActor(7,"Synthetic",13,10,0,0,0,1,0,100,100,new int[9]);var camera=new WorldCamera(10,10,320,240);
        var target=new Raster(320,240,new byte[320*240*4]);var sounds=new List<WorldSoundCue>();
        foreach(var kind in new[]{55,59})
        {
            var effect=new MapAmbientEffect(10,10,kind,0,10,80,0,16,0,0,0,0,0,0,0,0,0);
            var map=original with{AmbientEffects=[effect],LightMode=0};
            var bare=SceneCompositor.Render(map with{AmbientEffects=[]},root,actors:[actor],camera:camera,
                artwork:new(root){DesktopEnvironmentEffects=true},presentationMilliseconds:0);
            var art=new WorldArtwork(root){DesktopEnvironmentEffects=true};var asset=art.Archive(3).Bitmap(13);
            sounds.Clear();SceneCompositor.Render(map,root,actors:[actor],camera:camera,artwork:art,target:target,presentationMilliseconds:0,localPlayerId:7,ambientSounds:sounds);
            Check(sounds.Count==1 && sounds[0].Id==(kind==55?107:116) && sounds[0].Bank==WorldSoundBank.Client &&
                Math.Abs(sounds[0].Gain-.5011872f)<.00001f,"original local water sound has Manhattan attenuation and the client WAV bank");
            var first=target.Rgba.ToArray();sounds.Clear();
            SceneCompositor.Render(map,root,actors:[actor],camera:camera,artwork:art,target:target,presentationMilliseconds:16,localPlayerId:7,ambientSounds:sounds);
            Check(sounds.Count==0 && target.Rgba.AsSpan().SequenceEqual(first),"high-FPS redraw neither repeats the sound nor advances drops");
            var reference=new DesktopWaterParticles(kind);var referenceImage=new Raster(320,240,new byte[target.Rgba.Length]);
            var seed=new DesktopEffectRandom(0);reference.Advance(0,10,10,(13,10),null,ref seed);
            var visible=0;
            for(uint tick=1;tick<=100;tick++)
            {
                SceneCompositor.Render(map,root,actors:[actor],camera:camera,artwork:art,target:target,presentationMilliseconds:tick*100L,localPlayerId:7,ambientSounds:sounds);
                var sample=unchecked(tick*0x9e3779b9u);sample^=sample>>16;
                seed=new DesktopEffectRandom(((ulong)tick<<32)|sample);reference.Advance(tick*100L,10,10,(13,10),null,ref seed);
                bare.Rgba.CopyTo(referenceImage.Rgba,0);reference.Draw(referenceImage,asset,140,-46,1);
                Check(target.Rgba.AsSpan().SequenceEqual(referenceImage.Rgba),"original water atlas and geometry reach their scene stage");
                if(!target.Rgba.AsSpan().SequenceEqual(bare.Rgba) && visible++==20 && previews is not null)
                {Directory.CreateDirectory(previews);File.WriteAllBytes(Path.Combine(previews,$"map-water-{kind}.png"),WorldRenderer.Png(target));}
            }
            Check(visible>20,"water fixture shows rising original particles");
            Check(sounds.All(c=>c.Frequency==0 || c.Frequency is >=22100 and <=23300),"only original pitch offsets are published");
            if(kind==55)Check(sounds.Any(c=>c.Id is 108 or 109),"the rising drop eventually plays a pop");
            foreach(var listener in new[]{(Id:(int?)null,Actor:actor),(Id:(int?)7,Actor:actor with{X=65})})
            {
                sounds.Clear();SceneCompositor.Render(map,root,actors:[listener.Actor],camera:camera,artwork:new(root){DesktopEnvironmentEffects=true},
                    target:target,presentationMilliseconds:0,localPlayerId:listener.Id,ambientSounds:sounds);
                Check(sounds.Count==0,"unlocated and out-of-range listeners hear no water cue");
            }
        }
        var workerMap=original with{AmbientEffects=[new MapAmbientEffect(10,10,55,0,10,80,0,16,0,0,0,0,0,0,0,0,0)]};
        var frameInput=new WorldFrameInput(workerMap,1,1,320,240,1,[actor],[],[],new HashSet<(int,int)>(),null,
            [],[],[],7,false,null,null,null,false,0){PresentationMilliseconds=0};
        var worker=new WorldFrameRenderer(root,new(root){DesktopEnvironmentEffects=true});var picking=new WorldPicking();
        var published=worker.Render(frameInput,target,picking,0);
        var redraw=worker.Render(frameInput with{PresentationMilliseconds=16},target,picking,.016);
        Check(published.AmbientSounds is [{Id:107}] && redraw.AmbientSounds.Count==0,
            "frame worker publishes immutable original cues only on a new ambient tick");
        foreach(var id in new[]{107,108,109,116})Check(File.Exists(Path.Combine(root,WorldSceneSound.RelativePath(id,WorldSoundBank.Client)!)),"each verified water sound is shipped");
        return checks;
    }
}
