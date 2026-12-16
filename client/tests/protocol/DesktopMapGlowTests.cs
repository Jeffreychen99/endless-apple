using Endless.Apple.World;
internal static class DesktopMapGlowTests
{
    internal static int Run(string root,string? previews)
    {
        var checks=0;void Check(bool value,string why){if(!value)throw new Exception(why);checks++;}
        var effect=new MapAmbientEffect(10,10,10,0,10,37,1,4,0,0,0,0,0,0,0,0,0);
        Check(DesktopMapEffects.PhaseMatches(effect,2,true,true),"lit native phases decrement nonzero bounds");
        Check(!DesktopMapEffects.PhaseMatches(effect,0,false,false),"unlit native phase keeps original lower bound");
        Check(!DesktopMapEffects.PhaseMatches(effect,3,true,true) && DesktopMapEffects.PhaseMatches(effect,3,true,false),"end phase uses the shared random mask");
        Check(!DesktopMapEffects.PhaseMatches(effect with{FirstPhase=4},2,true,false),"random mask cannot bypass the lower phase bound");
        var original=WorldMap.Load(File.ReadAllBytes(Path.Combine(root,"data/maps/00021.emf")));
        var map=original with{LightMode=2,BrightLight=220,AmbientLight=80,AmbientEffects=[effect]};
        var camera=new WorldCamera(10,10,240,180);
        var bare=map with{AmbientEffects=[]};
        var baseline=SceneCompositor.Render(bare,root,camera:camera,artwork:new(root){DesktopEnvironmentEffects=true},presentationMilliseconds:0);
        var actual=SceneCompositor.Render(map,root,camera:camera,artwork:new(root){DesktopEnvironmentEffects=true},presentationMilliseconds:0);
        var expected=new Raster(240,180,(byte[])baseline.Rgba.Clone());
        DesktopGlowMask.Get(100,30).Blend(expected,66,38,255,255,255);
        Check(actual.Rgba.AsSpan().SequenceEqual(expected.Rgba) && !actual.Rgba.AsSpan().SequenceEqual(baseline.Rgba),"basic map glow uses original anchor and draws after lighting");
        foreach(var kind in new[]{11,12,13,14,19,20,21})
        {
            var scene=SceneCompositor.Render(map with{AmbientEffects=[effect with{Kind=kind}]},root,camera:camera,
                artwork:new(root){DesktopEnvironmentEffects=true},presentationMilliseconds:0);
            var reference=new Raster(240,180,(byte[])baseline.Rgba.Clone());var random=new DesktopEffectRandom(0);
            var noise=(int)(random.Next()%2);var diameter=DesktopMapGlowPresentation.Diameter(kind,10,true);
            var strength=DesktopMapGlowPresentation.Strength(kind,37,noise,true,1,random.Next());
            var mask=DesktopGlowMask.Get(diameter,strength);var alpha=mask.Alpha.ToArray();
            if(DesktopGlowParticles.Required(kind))new DesktopGlowParticles(kind,10,0).Apply(diameter,alpha,0,true,ref random);
            else DesktopMapGlowAccents.Apply(kind,diameter,alpha,ref random);
            mask.BlendWithAlpha(reference,116-diameter/2,88-diameter/2,255,255,255,alpha);
            Check(scene.Rgba.AsSpan().SequenceEqual(reference.Rgba),"native accent/star mask reaches the correct post-lighting composition stage");
            if(previews is not null){Directory.CreateDirectory(previews);File.WriteAllBytes(Path.Combine(previews,$"map-glow-variant-{kind}.png"),WorldRenderer.Png(scene));}
        }
        var persistentMap=map with{AmbientEffects=[effect with{Kind=20}]};
        var persistent=new WorldArtwork(root){DesktopEnvironmentEffects=true};
        var firstParticleFrame=SceneCompositor.Render(persistentMap,root,camera:camera,artwork:persistent,presentationMilliseconds:0);
        var repeatedParticleFrame=SceneCompositor.Render(persistentMap,root,camera:camera,artwork:persistent,presentationMilliseconds:16);
        Check(firstParticleFrame.Rgba.AsSpan().SequenceEqual(repeatedParticleFrame.Rgba),"native high-rate movement redraws preserve particle state within the environment tick");
        var revisitMap=map with{Layers=map.Layers.ToArray(),AmbientEffects=[]};
        SceneCompositor.Render(revisitMap,root,camera:camera,artwork:persistent,presentationMilliseconds:100);
        var reentered=SceneCompositor.Render(persistentMap,root,camera:camera,artwork:persistent,presentationMilliseconds:0);
        Check(firstParticleFrame.Rgba.AsSpan().SequenceEqual(reentered.Rgba),"cached map definitions reset their particle state on map re-entry");
        var accented=new DesktopMapEffects();var accentMap=map with{AmbientEffects=[effect with{Kind=11,Strength=0}]};
        var accentFrame=new Raster(240,180,new byte[240*180*4]);accented.Draw(accentFrame,accentMap,camera,2,true,1,0,false);
        Check(accentFrame.Rgba.Any(static b=>b!=0),"zero radial strength still renders native scanline accents");
        var accentAllocated=GC.GetAllocatedBytesForCurrentThread();
        for(var i=0;i<1000;i++)accented.Draw(accentFrame,accentMap,camera,2,true,1,0,false);
        var accentBytes=GC.GetAllocatedBytesForCurrentThread()-accentAllocated;
        Check(accentBytes==0,$"accented map-glow frames reuse one bounded mutation buffer ({accentBytes} bytes allocated)");
        var layer=new DesktopMapEffects();var target=new Raster(240,180,new byte[240*180*4]);
        var sample=map with{AmbientEffects=[effect with{Condition=5,ConditionValue=7}]};
        layer.Draw(target,sample,camera,2,true,1,0,false);
        Check(target.Rgba.All(static b=>b==0),"script-gated map glow starts disabled");
        sample=sample with{EnabledAmbientGroups=new HashSet<int>{7}};
        layer.Draw(target,sample,camera,2,true,1,0,false);
        Check(target.Rgba.Any(static b=>b!=0),"script activation reaches native map rendering without new geometry");
        Check(!new DesktopMapEffects().HasEffects(map with{AmbientEffects=[effect with{Kind=0,SecondaryKind=10}]}),"zero primary kind suppresses the secondary");
        var rowMap=map with{AmbientEffects=[effect with{Placement=4}]};
        Check(layer.HasPass(rowMap,2) && !layer.HasPass(rowMap,0),"row glows are available only in the recovered row pass");
        var secondary=effect with{Kind=40,Placement=8,SecondaryKind=10,SecondarySize=10,SecondaryStrength=37};
        Check(new DesktopMapEffects().HasEffects(map with{AmbientEffects=[secondary]}),"secondary basic glow belongs to pass0 independently of its primary pass");
        var nearby=new Endless.Apple.Protocol.WorldActor(2,"Synthetic",10,10,0,0,0,1,0,100,100,new int[9]);
        var proximityMap=map with{AmbientEffects=[effect with{Condition=3,ConditionRange=0}]};
        var proximity=new DesktopMapEffects();proximity.PreparePlayers(proximityMap,[nearby],null,0,0);
        var proximityFrame=new Raster(240,180,new byte[240*180*4]);proximity.Draw(proximityFrame,proximityMap,camera,2,true,1,0,false);
        Check(proximityFrame.Rgba.Any(static b=>b!=0),"stored-player proximity reaches native map glows");
        proximity.PreparePlayers(proximityMap,[],null,.1,100);Array.Clear(proximityFrame.Rgba);
        proximity.Draw(proximityFrame,proximityMap,camera,2,true,1,100,false);
        Check(proximityFrame.Rgba.All(static b=>b==0),"departed players no longer trigger a proximity emitter");
        var cadence=new WorldArtwork(root){DesktopEnvironmentEffects=true};
        Check(cadence.AnimationInterval(map)<=100,"settled map glows retain default viewport cadence");
        var hot=new DesktopMapEffects();hot.Draw(target,map,camera,2,true,.75,0,false);
        var allocated=GC.GetAllocatedBytesForCurrentThread();
        for(var i=0;i<1000;i++)hot.Draw(target,map,camera,2,true,.75,0,false);
        var glowBytes=GC.GetAllocatedBytesForCurrentThread()-allocated;
        Check(glowBytes==0,$"prepared map glow frames allocate nothing ({glowBytes} bytes allocated)");
        foreach(var kind in new[]{1,2,4,5})foreach(var scale in new[]{1.0,.75})
        {
            var lit=map with{AmbientEffects=[effect with{Kind=kind,OffsetX=100,OffsetY=100}]};
            var image=SceneCompositor.Render(lit,root,camera:camera,artwork:new(root){DesktopEnvironmentEffects=true},scale:scale,presentationMilliseconds:0);
            var unlit=SceneCompositor.Render(bare with{LightMode=0},root,camera:camera,artwork:new(root){DesktopEnvironmentEffects=true},scale:scale,presentationMilliseconds:0);
            var field=Enumerable.Repeat((byte)80,240*180).ToArray();
            // Literal native first viewport: alternate=true, pulse counter1.
            if(kind!=5)DesktopAmbientLightField.Apply(field,240,180,120,100,kind==2?95:100,kind==4?27:37,220,80,true,scale);
            for(var i=0;i<field.Length;i++)for(var channel=0;channel<3;channel++)unlit.Rgba[i*4+channel]=(byte)(unlit.Rgba[i*4+channel]*field[i]>>8);
            Check(image.Rgba.AsSpan().SequenceEqual(unlit.Rgba),"map light joins the original field before RGB shading, with native blink/pulse/anchor and no graphic offsets");
            if(previews is not null && kind==1 && scale==1){Directory.CreateDirectory(previews);File.WriteAllBytes(Path.Combine(previews,"map-light-field.png"),WorldRenderer.Png(image));}
        }
        var stageOne=SceneCompositor.Render(map with{AmbientEffects=[effect with{Placement=2}]},root,camera:camera,
            artwork:new(root){DesktopEnvironmentEffects=true},presentationMilliseconds:0);
        var stageExpected=SceneCompositor.Render(bare with{LightMode=0},root,camera:camera,
            artwork:new(root){DesktopEnvironmentEffects=true},presentationMilliseconds:0);
        DesktopGlowMask.Get(100,30).Blend(stageExpected,66,38,255,255,255);
        for(var i=0;i<stageExpected.Rgba.Length;i+=4)for(var channel=0;channel<3;channel++)stageExpected.Rgba[i+channel]=(byte)(stageExpected.Rgba[i+channel]*80>>8);
        Check(stageOne.Rgba.AsSpan().SequenceEqual(stageExpected.Rgba),"pass1 basic glows precede RGB lighting");
        var foreground=new WorldArtwork(root).Scenery(original).First(e=>e.Layer==4 && e.Sprite is not null && e.Frames==1 && e.WallStyle==0 && e.Resource is null);
        var layers=Enumerable.Range(0,14).Select(_=>(IReadOnlyList<MapTile>)Array.Empty<MapTile>()).ToArray();
        layers[4]=[foreground.Tile with{X=10,Y=11}];
        var depthMap=new WorldMap("Map glow depth",16,16,0,layers){AmbientEffects=[effect with{Placement=6,FirstPhase=0}]};
        var behind=SceneCompositor.Render(depthMap,root,camera:camera,artwork:new(root){DesktopEnvironmentEffects=true},presentationMilliseconds:0);
        var plain=SceneCompositor.Render(depthMap with{AmbientEffects=[]},root,camera:camera,artwork:new(root){DesktopEnvironmentEffects=true},presentationMilliseconds:0);
        var opaque=0;var position=camera.Project(10,11);var sprite=foreground.Sprite!;
        for(var y=0;y<sprite.Height;y++)for(var x=0;x<foreground.Width;x++)
        {
            var px=position.X+foreground.Left+x;var py=position.Y+foreground.Top+y;
            if(px<0 || py<0 || px>=240 || py>=180 || sprite.Rgba[(y*sprite.Width+x)*4+3]!=255)continue;
            Check(behind.Rgba.AsSpan((py*240+px)*4,4).SequenceEqual(sprite.Rgba.AsSpan((y*sprite.Width+x)*4,4)),"pass3 glow stays behind opaque native furniture");opaque++;
        }
        Check(opaque>0 && !behind.Rgba.AsSpan().SequenceEqual(plain.Rgba),"pass3 fixture contains both visible glow and original opaque furniture");
        if(previews is not null){Directory.CreateDirectory(previews);File.WriteAllBytes(Path.Combine(previews,"map-glow-before-lighting.png"),WorldRenderer.Png(stageOne));File.WriteAllBytes(Path.Combine(previews,"map-glow-behind-furniture.png"),WorldRenderer.Png(behind));}
        var rowLayers=layers.ToArray();var nextTile=foreground.Tile with{X=11,Y=12};rowLayers[4]=[layers[4][0],nextTile];
        var rowEffect=effect with{Placement=4,FirstPhase=0,LastPhase=16};
        var rowDepth=depthMap with{Layers=rowLayers,AmbientEffects=[rowEffect]};
        var rowFrame=SceneCompositor.Render(rowDepth,root,camera:camera,artwork:new(root){DesktopEnvironmentEffects=true},presentationMilliseconds:0);
        var rowExpected=SceneCompositor.Render(depthMap with{AmbientEffects=[rowEffect with{Placement=2}]},root,
            camera:camera,artwork:new(root){DesktopEnvironmentEffects=true},presentationMilliseconds:0);
        var nextPoint=camera.Project(nextTile.X,nextTile.Y);
        RasterBlitter.Blit(rowExpected.Rgba,240,180,sprite,nextPoint.X+foreground.Left,nextPoint.Y+foreground.Top,foreground.Width,sprite.Height);
        Check(rowFrame.Rgba.AsSpan().SequenceEqual(rowExpected.Rgba),"pass2 paints after Y+1 and before later map rows");
        foreach(var misplaced in new[]{2,6})
        {
            var wrong=SceneCompositor.Render(rowDepth with{AmbientEffects=[rowEffect with{Placement=misplaced}]},root,
                camera:camera,artwork:new(root){DesktopEnvironmentEffects=true},presentationMilliseconds:0);
            Check(!rowFrame.Rgba.AsSpan().SequenceEqual(wrong.Rgba),"row effects are neither a blanket underlay nor overlay");
        }
        var emptyRows=Enumerable.Range(0,14).Select(_=>(IReadOnlyList<MapTile>)Array.Empty<MapTile>()).ToArray();
        var emptyMap=depthMap with{Layers=emptyRows,AmbientEffects=[rowEffect]};
        var emptyFrame=SceneCompositor.Render(emptyMap,root,camera:camera,artwork:new(root){DesktopEnvironmentEffects=true},presentationMilliseconds:0);
        var emptyPlain=SceneCompositor.Render(emptyMap with{AmbientEffects=[]},root,camera:camera,artwork:new(root){DesktopEnvironmentEffects=true},presentationMilliseconds:0);
        Check(!emptyFrame.Rgba.AsSpan().SequenceEqual(emptyPlain.Rgba),"empty map rows still receive their row effect");
        Check(DesktopSceneOrder.CompareScenery((9,new MapTile(11,12,1)),(4,new MapTile(11,12,1)))<0,
            "wall9 is already painted during its preceding map row");
        var finalMap=emptyMap with{Height=11};
        Check(!new DesktopMapEffects().HasEffects(finalMap),"unvisited final-row effects do not wake the viewport");
        var finalFrame=SceneCompositor.Render(finalMap,root,camera:camera,artwork:new(root){DesktopEnvironmentEffects=true},presentationMilliseconds:0);
        Check(finalFrame.Rgba.AsSpan().SequenceEqual(emptyPlain.Rgba),"no native Y+1 pass follows the final map row");
        if(previews is not null){Directory.CreateDirectory(previews);File.WriteAllBytes(Path.Combine(previews,"map-glow-between-rows.png"),WorldRenderer.Png(rowFrame));}
        var upperLayers=Enumerable.Range(0,14).Select(_=>(IReadOnlyList<MapTile>)Array.Empty<MapTile>()).ToArray();upperLayers[13]=layers[4];
        var upperMap=depthMap with{Layers=upperLayers,AmbientEffects=[effect with{Placement=2,FirstPhase=0}]};
        var upper=SceneCompositor.Render(upperMap,root,camera:camera,artwork:new(root){DesktopEnvironmentEffects=true},presentationMilliseconds:0);
        for(var y=0;y<sprite.Height;y++)for(var x=0;x<foreground.Width;x++)
        {
            var px=position.X+foreground.Left+x;var py=position.Y+foreground.Top+y;
            if(px<0 || py<0 || px>=240 || py>=180 || sprite.Rgba[(y*sprite.Width+x)*4+3]!=255)continue;
            Check(upper.Rgba.AsSpan((py*240+px)*4,4).SequenceEqual(sprite.Rgba.AsSpan((y*sprite.Width+x)*4,4)),"pass1 glow precedes the final foreground loop");
        }
        if(previews is not null){Directory.CreateDirectory(previews);File.WriteAllBytes(Path.Combine(previews,"map-glow-below-final-foreground.png"),WorldRenderer.Png(upper));}
        var floor=original.Layers[0].First(t=>t.Graphic>0).Graphic;
        var groundLayers=Enumerable.Range(0,14).Select(_=>(IReadOnlyList<MapTile>)Array.Empty<MapTile>()).ToArray();groundLayers[0]=[new(10,10,floor)];
        var groundMap=new WorldMap("Glow beneath ground",16,16,0,groundLayers){AmbientEffects=[effect with{Placement=8,FirstPhase=0}]};
        var below=SceneCompositor.Render(groundMap,root,camera:camera,artwork:new(root){DesktopEnvironmentEffects=true},presentationMilliseconds:0);
        var belowExpected=new Raster(240,180,new byte[240*180*4]);
        for(var i=0;i<belowExpected.Rgba.Length;i+=4){belowExpected.Rgba[i]=17;belowExpected.Rgba[i+1]=25;belowExpected.Rgba[i+2]=32;belowExpected.Rgba[i+3]=255;}
        DesktopGlowMask.Get(100,30).Blend(belowExpected,66,38,255,255,255);
        var groundArt=new WorldArtwork(root);var tile=groundArt.Archive(4).Bitmap(floor);
        for(var y=0;y<32;y++)for(var x=0;x<64;x++)if(tile.Rgba[(y*tile.Width+x)*4+3]!=0)
            tile.Rgba.AsSpan((y*tile.Width+x)*4,4).CopyTo(belowExpected.Rgba.AsSpan(((y+74)*240+x+88)*4,4));
        Check(below.Rgba.AsSpan().SequenceEqual(belowExpected.Rgba),"pass4 glow is behind original opaque ground and visible through its transparent diamond corners");
        var cachedGround=new TerrainFrameCache();var chunks=new TerrainChunkCache();
        foreach(var alpha in new[]{false,true,true,false,false,true})foreach(var center in new[]{10.0,10.125,11.5})
        {
            var view=new WorldCamera(center,10,240,180);
            var cachedImage=TerrainRenderer.Render(original,groundArt.Archive(4),view,0,1,cache:cachedGround,chunks:chunks,transparentBackground:alpha);
            var direct=TerrainRenderer.Render(original,groundArt.Archive(4),view,0,1,transparentBackground:alpha);
            Check(cachedImage.Rgba.AsSpan().SequenceEqual(direct.Rgba),"transparent terrain retains canonical chunk boundaries and never reuses an opaque cache entry");
        }
        if(previews is not null){Directory.CreateDirectory(previews);File.WriteAllBytes(Path.Combine(previews,"map-glow-below-terrain.png"),WorldRenderer.Png(below));}
        var sourceMap=map with{AmbientEffects=[effect with{Kind=1}]};
        var reusable=new byte[240*180];hot.ApplyLights(reusable,240,180,sourceMap,camera,2,220,80,.75,0,false);
        allocated=GC.GetAllocatedBytesForCurrentThread();
        for(var i=0;i<1000;i++)hot.ApplyLights(reusable,240,180,sourceMap,camera,2,220,80,.75,0,false);
        Check(GC.GetAllocatedBytesForCurrentThread()==allocated,"prepared map-light frames allocate nothing");
        if(previews is not null){Directory.CreateDirectory(previews);File.WriteAllBytes(Path.Combine(previews,"map-glow-after-lighting.png"),WorldRenderer.Png(actual));File.WriteAllBytes(Path.Combine(previews,"map-glow-without.png"),WorldRenderer.Png(baseline));}
        return checks;
    }
}
