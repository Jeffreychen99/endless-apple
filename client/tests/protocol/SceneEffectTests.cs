using Endless.Apple.Protocol;
using Endless.Apple.World;

internal static class SceneEffectTests
{
    public static int Run(string? root,string? previews=null)
    {
        var checks=0;void Check(bool ok,string why){if(!ok)throw new Exception("Scene effect: "+why);checks++;}
        void Reject(byte[] data,string why)
        {try{EffectCatalog.Parse(data);}catch(Exception error)when(error is InvalidDataException or ArgumentException){checks++;return;}throw new Exception(why);}
        byte[] Number(int value,int width=1)=>EoWire.Number(value,width);
        var table=new List<byte>("EME"u8.ToArray());table.AddRange(Number(0,2));table.AddRange(Number(0,2));table.AddRange(Number(1,2));table.AddRange(new byte[]{1,5,6,5});
        table.AddRange(Number(3,2));table.AddRange(Number(3));table.AddRange(Number(2));table.AddRange(Number(1));
        table.AddRange(Number(29998,2));table.AddRange(Number(30001,2));table.AddRange(Number(7));
        foreach(var (mode,strength) in new[]{(0,0),(0,0),(1,60),(2,140),(3,240)}){table.AddRange(Number(mode));table.AddRange(Number(strength));}
        for(var i=0;i<8;i++)table.AddRange(Number(i+10));table.AddRange(Number(2));
        foreach(var (frame,x,y,mode) in new[]{(2,-10,5,2),(0,3,-7,1)})
        {table.AddRange(Number(frame,2));table.AddRange(Number(x+30000,2));table.AddRange(Number(y+30000,2));table.AddRange(new byte[]{2,1,(byte)(mode+1)});if(mode==2)for(var i=0;i<6;i++)table.AddRange(Number(i));}
        var bytes=table.ToArray();var catalog=EffectCatalog.Parse(bytes);var definition=catalog.Find(1)!;
        Check(catalog.Count==1 && definition is {Graphic:3,SheetFrames:3,Repeats:2,Centered:true,X:-2,Y:1,Sound:7},"current metadata fields and signed offsets");
        Check(definition.Layers.Count==5 && definition.Layers[3]==new EffectLayer(2,140) && definition.Frames.Count==2 && definition.Frames[0] is {GraphicFrame:2,X:-10,Y:5},"layer/frame rows consume extended frame metadata without shifting records");
        Check(definition.AuxiliaryOperands.SequenceEqual(Enumerable.Range(10,8)),"definition auxiliary operands retained in wire order");
        Check(definition.Frames[0] is {AuxiliaryA:1,AuxiliaryB:0,Mode:2} && definition.Frames[0].ExtendedOperands.SequenceEqual(Enumerable.Range(0,6)),"extended frame operands retained in wire order");
        Check(definition.Frames[1] is {AuxiliaryA:1,AuxiliaryB:0,Mode:1} && definition.Frames[1].ExtendedOperands.Count==0,"short frame has no invented extended operands");
        Check(EffectEmission.At(definition,100)==new EffectEmission(10,11,12),"mode one selects definition emission size, intensity and palette");
        var emittedFrame=definition.Frames[0] with {ExtendedOperands=Array.AsReadOnly(new[]{4,20,10,99,88,77})};
        var emittedDefinition=definition with {Frames=Array.AsReadOnly(new[]{emittedFrame})};
        Check(EffectEmission.At(emittedDefinition,0)==new EffectEmission(4,20,10),"extended frames override all three emission values");
        Check(EffectEmission.At(emittedDefinition,emittedDefinition.DurationMilliseconds) is null && EffectEmission.At(definition with {Frames=[definition.Frames[1] with {Mode=0}]},0) is null,"expired and disabled frame emission omitted");
        var emissionImage=new Raster(100,100,Enumerable.Repeat((byte)40,100*100*4).ToArray());
        new EffectEmission(4,40,10).Draw(emissionImage,44,42,1,1000);
        Check(emissionImage.Rgba[(50*100+50)*4+2]>40 && emissionImage.Rgba[0]==40,"independent radial emission uses its palette and bounded footprint");
        Check(definition.AuxiliaryOperands is System.Collections.Generic.IList<int> readOnly && readOnly.IsReadOnly && definition.Frames[0].ExtendedOperands is System.Collections.Generic.IList<int> extendedReadOnly && extendedReadOnly.IsReadOnly,"parsed operand collections cannot be mutated");
        Check(catalog.Find(0) is null && catalog.Find(2) is null,"no invented definition for absent IDs");
        Check(definition.FrameAt(-1) is null && definition.FrameAt(0)==definition.Frames[0] && definition.FrameAt(99)==definition.Frames[0] && definition.FrameAt(100)==definition.Frames[1],"100ms progression, no frame-rate dependent counter");
        Check(definition.FrameAt(200)==definition.Frames[0] && definition.FrameAt(399)==definition.Frames[1] && definition.FrameAt(400) is null && definition.FrameAt(long.MaxValue) is null,"finite metadata repeat count and no overflow");
        Check((definition with {Repeats=0}).FrameAt(0) is null,"zero repeats do not create an endless animation");
        Check(WorldEffectArtwork.Graphic(definition,2)==23 && WorldEffectArtwork.Graphic(definition,3)==24,"original PE resource IDs are adapted once to archive graphics");
        Check(WorldEffectArtwork.BlendChannel(100,200,1,0)==100,"opaque mode preserves original art");
        Check(WorldEffectArtwork.BlendChannel(200,100,2,128)==150 && WorldEffectArtwork.BlendChannel(100,200,2,128)==150,"normal blend has verified256 denominator");
        Check(WorldEffectArtwork.BlendChannel(100,200,3,128)==200 && WorldEffectArtwork.BlendChannel(200,100,3,128)==150,"lighten blend never darkens destination");
        Check(WorldEffectArtwork.BlendChannel(200,100,2,0)==146 && WorldEffectArtwork.BlendChannel(200,100,9,128)==100,"default strength120 and unsupported mode omission");
        for(var length=0;length<bytes.Length;length++)Reject(bytes[..length],"truncated effect table accepted");
        Reject([..bytes,1],"trailing data accepted");var bad=bytes.ToArray();bad[0]=(byte)'X';Reject(bad,"wrong signature");
        bad=bytes.ToArray();bad[11]=7;Reject(bad,"wrong metadata version");bad=bytes.ToArray();bad[7]=3;Reject(bad,"declared count mismatch");
        bad=bytes.ToArray();bad[15]=1;Reject(bad,"zero sheet frame count");bad=bytes.ToArray();Number(3,2).CopyTo(bad,42);Reject(bad,"frame exceeds its sheet");
        WorldCutscene Scene(CutsceneEvent[] events,bool deferred=false)=>new(new(1,events),_=>null,deferred,0,id=>id==3?2:null);
        var scene=Scene([new(20,3,4,5),new(20,3,4,5),new(1,1)]);Check(scene.Snapshot().Effects.Length==0,"effects absent before event");scene.Advance(0,[],null);
        Check(scene.Snapshot().Effects.SequenceEqual(new[]{new WorldSceneEffect(3,4,5,0),new WorldSceneEffect(3,4,5,0)}) && scene.Snapshot().Items.Length==0,"independent visual instances with tile operands and event time");
        Check(scene.TakeEffectSounds().SequenceEqual(new[]{2,2}) && scene.TakeEffectSounds().Length==0 && scene.TakeSounds().Length==0 && scene.TakeClientSounds().Length==0,"effect audio uses its own bank once per instance");
        scene.Advance(400,[],null);Check(scene.Snapshot().Effects.Length==0 && scene.TakeCompletion()==1,"completion clears effects without authorizing a game mutation");
        scene=Scene([new(20,3,4,5),new(1,1)],true);scene.Advance(900,[],null);Check(scene.Snapshot().Effects.Length==0 && scene.TakeEffectSounds().Length==0,"deferred start has no visuals/audio");scene.Ready(900);scene.Advance(900,[],null);Check(scene.Snapshot().Effects.Single().StartedMilliseconds==900,"late readiness starts from current timeline time");scene.Stop();Check(scene.Snapshot().Effects.Length==0 && scene.TakeEffectSounds().Length==0,"stop discards visuals and sounds");
        scene=Scene([new(20,3,4,5),new(1,1)]);
        var listener=new WorldActor(42,"Offline",2,2,0,0,0,1,0,100,100,new int[9]);
        scene.Advance(0,[],listener);var spatial=scene.TakeEffectSoundCues();
        Check(spatial.Length==1 && spatial[0].Id==2 && Math.Abs(spatial[0].Gain-0.31622776f)<0.000001f && scene.TakeEffectSounds().Length==0,"scene effects use the player rather than the presentation camera as listener");
        scene.Stop();Check(scene.TakeEffectSoundCues().Length==0,"scene stop discards spatial cues");
        scene=Scene([new(20,0,4,5),new(20,64009,4,5),new(20,3,-1,5),new(20,3,250,5),new(20,3,4,-1),new(20,3,4,250),new(1,1)]);scene.Advance(0,[],null);Check(scene.Snapshot().Effects.Length==0 && scene.TakeEffectSounds().Length==0,"invalid IDs/coordinates omitted");
        scene=Scene(Enumerable.Repeat(new CutsceneEvent(20,3,4,5),2000).Append(new(1,1)).ToArray());scene.Advance(0,[],null);Check(scene.Snapshot().Effects.Length==64 && scene.TakeEffectSounds().Length==32,"bounded visuals/audio under oversized script");
        Check(WorldSceneSound.RelativePath(2,WorldSoundBank.Effect)=="sfx/effect/efx002.wav","original effect audio path separated from custom/client banks");
        var prop=new WorldGroundItem(70001,2225,1,4,4){AppearedMilliseconds=1000};
        var propDefinition=new ItemAppearance(0,0,33);
        Check(GroundItemPresentation.LocalActive(prop,propDefinition,1000) && GroundItemPresentation.LocalActive(prop,propDefinition,1799)
            && !GroundItemPresentation.LocalActive(prop,propDefinition,1800),"script props use their finite desktop lifetime");
        if(root is null)return checks;
        var mapDirectory=WorldMapDirectory.Load(root);
        Check(mapDirectory.Name(1)=="Import Pad-D3" && mapDirectory.Name(1633)=="V-Cube","published map IDs resolve independently of local terrain files");
        var thresholds=ClassExperienceTables.Load(root);
        Check(thresholds.Display(0,2000,1,false)==(1000,1000) && thresholds.Display(0,2000,0,true)==(0,null),"original EEF class thresholds and zero-cap presentation");
        var art=new WorldArtwork(root);var original=art.Effects;Check(original.Count==62,"complete original EME corpus");
        Check(original.Find(3) is {SheetFrames:8,Repeats:1,Sound:2} warp && warp.Frames.Count==8 && warp.Frames[7]==new EffectFrame(7,0,0),"original warp default frame rows");
        Check(original.Find(21)!.Frames[0].Y==-100 && original.Find(21)!.Frames[1].Y==-80,"original falling visual offsets retained");
        for(var id=1;id<=original.Count;id++)
        {
            var item=original.Find(id)!;
            foreach(var layer in new[]{2,3})if(item.Layers[layer].Mode is >=1 and <=3)
            {
                var sprite=art.Archive(27).OptionalBitmap(WorldEffectArtwork.Graphic(item,layer));
                Check(sprite is not null && sprite.Width>=item.SheetFrames && item.Frames.All(f=>(f.GraphicFrame+1)*(sprite.Width/item.SheetFrames)<=sprite.Width),"original enabled effect crops fit archive27");
            }
            if(item.Sound>0)
            {var sound=File.ReadAllBytes(Path.Combine(root,WorldSceneSound.RelativePath(item.Sound,WorldSoundBank.Effect)!));Check(sound.AsSpan(0,4).SequenceEqual("RIFF"u8) && sound.AsSpan(8,4).SequenceEqual("WAVE"u8),"original metadata sound maps to bounded WAV");}
        }
        var map=new WorldMap("Effect fixture",9,9,0,Enumerable.Range(0,14).Select(_=>(IReadOnlyList<MapTile>)Array.Empty<MapTile>()).ToArray());
        var camera=new WorldCamera(4,4,240,240);var normal=WorldRenderer.Render(map,root,[],camera,art);var emptyScene=new CutscenePresentation(1,"Playing","",null,[],[],null,100,true);
        var devices=new[]{new WorldGroundDevice(GroundDeviceKind.Trap,1,358,0,4,4,0,""),
            new WorldGroundDevice(GroundDeviceKind.Deployment,2,8,0,4,5,0,""),
            new WorldGroundDevice(GroundDeviceKind.Portal,0,1,0,4,4,Environment.TickCount64+9000,"Aeven"),
            new WorldGroundDevice(GroundDeviceKind.Grave,1,0,0,4,4,Environment.TickCount64+9000,"Preview")};
        foreach(var device in devices)
            Check(!WorldRenderer.Render(map,root,[],camera,art,groundDevices:[device]).Rgba.SequenceEqual(normal.Rgba),"original ground sprite rendered for "+device.Kind);
        var darkMap=map with {LightMode=2,BrightLight=220,AmbientLight=80};
        Check(WorldLighting.Range(darkMap,null)==(220,80) && WorldLighting.Range(map,emptyScene with {LightRange=(200,50)})==(255,255),"lighting preserves map mode and explicit ambient range");
        Check(WorldLighting.Range(darkMap with {LightMode=4},null)==(255,255)
            && WorldLighting.Range(darkMap with {LightMode=4,LightPhase=1},null)==(238,168)
            && WorldLighting.Range(darkMap with {LightMode=4,LightPhase=2},null)==(220,80),"outdoor daylight, twilight and night use the original ranges");
        Check(WorldLighting.Range(darkMap with {LightMode=4},emptyScene with {LightRange=(0,0)})==(0,0),"explicit outdoor scene darkness is not replaced by default lighting");
        var outdoor=darkMap with {LightMode=4,LightPhase=1,ServerLight=new(50,150,40)};
        Check(WorldLighting.Range(outdoor,null)==(150,50) &&
            WorldLighting.Range(outdoor with {ServerLight=new(50,150,40,true)},null)==(203,153) &&
            WorldLighting.Range(outdoor,emptyScene with {LightRange=(0,0)})==(0,0),"server bounds apply immediately, then follow phase until explicitly overridden");
        var lamp=new Raster(240,240,Enumerable.Repeat((byte)255,240*240*4).ToArray());
        WorldLighting.Apply(lamp,darkMap,null,[(120,120)],1);
        Check(lamp.Rgba[(120*240+120)*4]==219 && lamp.Rgba[0]==79 && lamp.Rgba[3]==255,"entity light brightens its ellipse above ambient without changing alpha");
        var disabledLamp=new Raster(240,240,Enumerable.Repeat((byte)255,240*240*4).ToArray());
        WorldLighting.Apply(disabledLamp,darkMap,emptyScene with {LightRange=(220,80),Light=0},[(120,120)],1);
        Check(disabledLamp.Rgba[(120*240+120)*4]==79,"scene third operand controls local-light contribution");
        var effect=new WorldSceneEffect(3,4,4,Environment.TickCount64);
        var shown=WorldRenderer.Render(map,root,[],camera,art,cutscene:emptyScene with {Effects=[effect]});
        Check(!shown.Rgba.SequenceEqual(normal.Rgba),"original warp effect draws pixels on its tile");
        Check(WorldRenderer.Render(map,root,[],camera,art,cutscene:emptyScene with {Effects=[effect with {StartedMilliseconds=Environment.TickCount64-900}]}).Rgba.SequenceEqual(normal.Rgba),"effect naturally expires at its own duration");
        Check(WorldRenderer.Render(map,root,[],camera,art,cutscene:emptyScene with {Effects=[effect with {EffectId=999},effect with {X=9}]}).Rgba.SequenceEqual(normal.Rgba),"unknown/out-of-map optional visuals omitted");
        foreach(var path in Directory.GetFiles(Path.Combine(root,"data","scene"),"*.ess"))
            foreach(var e in WorldCutsceneScript.Parse(int.Parse(Path.GetFileNameWithoutExtension(path)[3..]),File.ReadAllBytes(path)).Events.Where(e=>e.Kind==20))
                Check(original.Find(e.A) is not null,"every actual scripted effect has original metadata");
        var bank=WorldMap.Load(File.ReadAllBytes(Path.Combine(root,"data","maps","00021.emf")));
        var bankCamera=new WorldCamera(9,6,390,500);
        var still=WorldRenderer.Render(bank,root,camera:bankCamera,artwork:art,presentationMilliseconds:1200);
        var shake=new SceneScreenShake(4,50,1000);
        var offset=shake.Offset(1200);
        Check(offset!=0,"shake fixture has a visible displacement");
        var shakeScene=emptyScene with {Shake=shake};
        var shaken=WorldRenderer.Render(bank,root,camera:bankCamera,artwork:art,cutscene:shakeScene,presentationMilliseconds:1200);
        var expectedCamera=new WorldCamera(bankCamera.X-offset/64.0,bankCamera.Y+offset/64.0,390,500);
        Check(shaken.Rgba.SequenceEqual(WorldRenderer.Render(bank,root,camera:expectedCamera,artwork:art,presentationMilliseconds:1200).Rgba),"shake uses one horizontal projection for all scene layers");
        Check(!shaken.Rgba.SequenceEqual(still.Rgba),"shake changes world pixels without brightening them");
        Check(WorldRenderer.Render(bank,root,camera:bankCamera,artwork:art,cutscene:shakeScene,presentationMilliseconds:6000).Rgba.SequenceEqual(still.Rgba),"expired shake restores the exact scene");
        var distortedScene=emptyScene with {Distortion=new(4,50,1000)};
        Check(WorldRenderer.Render(map,root,camera:camera,artwork:art,cutscene:distortedScene,presentationMilliseconds:1200).Rgba.SequenceEqual(normal.Rgba),"distortion leaves the terrain pass unchanged");
        var testTile=Enumerable.Range(1,7).SelectMany(x=>Enumerable.Range(1,7).Select(y=>(X:x,Y:y))).First(t=>distortedScene.Distortion!.Offset(t.X,t.Y,14,1200)!=(0,0));
        var testActor=new WorldActor(42,"Offline",testTile.X,testTile.Y,0,0,0,1,0,100,100,new int[9]);
        var shift=distortedScene.Distortion!.Offset(testTile.X,testTile.Y,14,1200);
        var testCamera=new WorldCamera(testTile.X,testTile.Y,240,240);
        var movedCamera=new WorldCamera(testCamera.X-shift.X/64.0-shift.Y/32.0,testCamera.Y+shift.X/64.0-shift.Y/32.0,240,240);
        var warpedTargets=new WorldPicking();var shiftedTargets=new WorldPicking();
        var warpedActor=WorldRenderer.Render(map,root,[testActor],testCamera,art,picking:warpedTargets,cutscene:distortedScene,presentationMilliseconds:1200);
        var shiftedActor=WorldRenderer.Render(map,root,[testActor],movedCamera,art,picking:shiftedTargets,presentationMilliseconds:1200);
        Check(warpedActor.Rgba.SequenceEqual(shiftedActor.Rgba),"distortion displaces the complete actor composition");
        Check(Enumerable.Range(0,240*240).All(p=>warpedTargets.ActorAt(p%240,p/240)==shiftedTargets.ActorAt(p%240,p/240)),"distortion picking follows the rendered actor");
        var distorted=WorldRenderer.Render(bank,root,camera:bankCamera,artwork:art,cutscene:distortedScene,presentationMilliseconds:1200);
        Check(!distorted.Rgba.SequenceEqual(still.Rgba),"distortion displaces original scenery pixels");
        Check(WorldRenderer.Render(bank,root,camera:bankCamera,artwork:art,cutscene:distortedScene,presentationMilliseconds:6000).Rgba.SequenceEqual(still.Rgba),"expired distortion restores the exact scene");
        var player=new WorldActor(42,"Preview",9,8,0,0,0,1,0,100,100,new int[9]);
        var emitter=Enumerable.Range(1,original.Count).SelectMany(id=>original.Find(id)!.Frames.Select((frame,index)=>(Id:id,Frame:index,Definition:original.Find(id)!)))
            .First(e=>EffectEmission.At(e.Definition,e.Frame*100) is not null);
        var emittingPlayer=WorldRenderer.Render(bank,root,[player],bankCamera,art,
            playerEffects:[new(42,emitter.Id,1200-emitter.Frame*100,emitter.Definition.DurationMilliseconds)],presentationMilliseconds:1200);
        Check(!emittingPlayer.Rgba.SequenceEqual(WorldRenderer.Render(bank,root,[player],bankCamera,art,presentationMilliseconds:1200).Rgba),"shipped attached emission contributes to the world composition");
        var foreground=art.Scenery(bank).First(e=>e.Layer==4 && e.Sprite is not null && e.Frames==1 && e.WallStyle==0 && e.Resource is null);
        var foregroundLayers=Enumerable.Range(0,14).Select(_=>(IReadOnlyList<MapTile>)Array.Empty<MapTile>()).ToArray();
        foregroundLayers[4]=[foreground.Tile with {X=4,Y=5}];
        var occlusionMap=new WorldMap("Emission depth",8,8,0,foregroundLayers);
        var occlusionCamera=new WorldCamera(4,4,240,240);var behind=player with {X=4,Y=4};
        var occluded=WorldRenderer.Render(occlusionMap,root,[behind],occlusionCamera,art,
            playerEffects:[new(42,emitter.Id,1200-emitter.Frame*100,emitter.Definition.DurationMilliseconds)],presentationMilliseconds:1200);
        var opaquePixels=0;var origin=occlusionCamera.Project(4,5);var source=foreground.Sprite!;
        for(var y=0;y<source.Height;y++)for(var x=0;x<foreground.Width;x++)
        {
            var px=origin.X+foreground.Left+x;var py=origin.Y+foreground.Top+y;
            if(px<0 || py<0 || px>=240 || py>=240 || source.Rgba[(y*source.Width+x)*4+3]!=255)continue;
            if(!occluded.Rgba.AsSpan((py*240+px)*4,4).SequenceEqual(source.Rgba.AsSpan((y*source.Width+x)*4,4)))
                throw new Exception("Attached glow painted over an opaque foreground object");
            opaquePixels++;
        }
        Check(opaquePixels>0,"foreground occlusion fixture covers original opaque artwork");
        var nativeArt=new WorldArtwork(root){DesktopEnvironmentEffects=true};
        var nativeOccluded=WorldRenderer.Render(occlusionMap,root,[behind],occlusionCamera,nativeArt,
            playerEffects:[new(42,emitter.Id,1200-emitter.Frame*100,emitter.Definition.DurationMilliseconds)],presentationMilliseconds:1200);
        for(var y=0;y<source.Height;y++)for(var x=0;x<foreground.Width;x++)
        {
            var px=origin.X+foreground.Left+x;var py=origin.Y+foreground.Top+y;
            if(px<0 || py<0 || px>=240 || py>=240 || source.Rgba[(y*source.Width+x)*4+3]!=255)continue;
            if(!nativeOccluded.Rgba.AsSpan((py*240+px)*4,4).SequenceEqual(source.Rgba.AsSpan((y*source.Width+x)*4,4)))
                throw new Exception("Native attached glow painted over foreground furniture");
        }
        var nativeEmission=WorldRenderer.Render(bank,root,[player],bankCamera,nativeArt,
            playerEffects:[new(42,emitter.Id,1200-emitter.Frame*100,emitter.Definition.DurationMilliseconds)],presentationMilliseconds:1200);
        Check(!nativeEmission.Rgba.AsSpan().SequenceEqual(WorldRenderer.Render(bank,root,[player],bankCamera,nativeArt,presentationMilliseconds:1200).Rgba),"native original attached glow is visible in the scene");
        if(previews is not null)
        {
            Directory.CreateDirectory(previews);
            File.WriteAllBytes(Path.Combine(previews,"native-attached-emission.png"),WorldRenderer.Png(nativeEmission));
            File.WriteAllBytes(Path.Combine(previews,"native-emission-foreground.png"),WorldRenderer.Png(nativeOccluded));
        }
        if(previews is not null){Directory.CreateDirectory(previews);File.WriteAllBytes(Path.Combine(previews,"emission-foreground.png"),WorldRenderer.Png(occluded));}
        var targets=new WorldPicking();var expectedTargets=new WorldPicking();
        var withActor=WorldRenderer.Render(bank,root,[player],bankCamera,art,picking:targets,cutscene:shakeScene,presentationMilliseconds:1200);
        WorldRenderer.Render(bank,root,[player],expectedCamera,art,picking:expectedTargets,presentationMilliseconds:1200);
        var visibleActorPixels=0;
        for(var y=0;y<500;y++)for(var x=0;x<390;x++)
        {
            if(targets.ActorAt(x,y)==42)visibleActorPixels++;
            if(targets.ActorAt(x,y)!=expectedTargets.ActorAt(x,y))throw new Exception("shake displaced artwork without matching picking");
        }
        Check(visibleActorPixels>0,"shaken actor remains visible and pickable at its rendered pixels");
        Check(player.X==9 && player.Y==8,"screen effects never change authoritative actor coordinates");
        if(previews is not null)
        {
            Directory.CreateDirectory(previews);
            File.WriteAllBytes(Path.Combine(previews,"screen-still.png"),WorldRenderer.Png(still));
            File.WriteAllBytes(Path.Combine(previews,"screen-actor-review.png"),WorldRenderer.Png(withActor));
            File.WriteAllBytes(Path.Combine(previews,"screen-shake.png"),WorldRenderer.Png(shaken));
            File.WriteAllBytes(Path.Combine(previews,"screen-distortion.png"),WorldRenderer.Png(distorted));
            File.WriteAllBytes(Path.Combine(previews,"attached-emission.png"),WorldRenderer.Png(emittingPlayer));
            foreach(var phase in new[]{0,1,2})
                File.WriteAllBytes(Path.Combine(previews,$"day-night-{phase}.png"),WorldRenderer.Png(WorldRenderer.Render(bank with {LightMode=4,LightPhase=phase},root,[player],bankCamera,art,presentationMilliseconds:1200)));
        }
        if(previews is not null)
        {
            Directory.CreateDirectory(previews);
            foreach(var id in new[]{3,5,21,53})for(var frame=0;frame<4;frame++)
            {
                var timed=new WorldSceneEffect(id,4,4,Environment.TickCount64-frame*100-25);
                File.WriteAllBytes(Path.Combine(previews,$"effect-{id}-frame-{frame}.png"),WorldRenderer.Png(WorldRenderer.Render(map,root,[],camera,art,cutscene:emptyScene with {Effects=[timed]})));
            }
        }
        return checks;
    }
}
