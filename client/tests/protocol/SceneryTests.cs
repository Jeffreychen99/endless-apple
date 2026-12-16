using Endless.Apple.World;
using Endless.Apple.Protocol;

internal static class SceneryTests
{
    public static int Run(string root,string? previews=null)
    {
        var checks=0;
        void Check(bool ok,string message){if(!ok)throw new Exception(message);checks++;}
        Raster Header(int width,int kind,int version=8)
        {
            var data=new byte[width*4];data[0]=8;data[1]=8;data[2]=(byte)version;data[3]=255;
            data[4]=(byte)kind;data[5]=8;data[6]=24;data[7]=255;
            return new(width,1,data);
        }
        foreach(var (width,kind,frames,door) in new[]{(128,8,1,false),(64,8,2,true),(128,16,2,false),(256,24,8,false),(128,0,4,false)})
        {
            var source=Header(width,kind);var wall=WallArtwork.Read(source);
            Check(wall.Frames==frames && wall.DoorFrames==door,"embedded wall geometry overrides width heuristics");
            Check(wall.Sprite.Rgba.Take(8).All(b=>b==0) && source.Rgba[0]==8,"metadata pixels removed without mutating the shared archive raster");
        }
        Check(WallArtwork.Read(Header(64,8),objectSheet:true).Frames==1,"objects never inherit door width heuristics");
        Check(WallArtwork.Read(Header(256,24),objectSheet:true).Frames==8,"eight-frame object header");
        var restored=Header(32,8);restored.Rgba[8]=74;restored.Rgba[9]=74;restored.Rgba[10]=74;restored.Rgba[11]=255;
        Check(WallArtwork.Read(restored).Sprite.Rgba.Take(8).SequenceEqual(new byte[]{74,74,74,255,74,74,74,255}),"header pixels restored from desktop replacement color");
        var plain=Header(32,8,7);Check(ReferenceEquals(WallArtwork.Read(plain).Sprite,plain),"ordinary artwork is not cloned or interpreted as metadata");
        var extended=WallArtwork.Read(Header(128,16,16));Check(extended.HeaderVariant==16 && extended.StyleOperand==8 && extended.StrengthOperand==24,"extended operands retained separately from frame geometry");
        Check(WallPresentation.Blend(0,0,0,0)==(0,255),"ordinary walls remain opaque");
        Check(WallPresentation.Blend(1,128,0,0)==(4,128) && WallPresentation.Blend(7,128,0,0)==(5,128),"wall headers select normal and lighten blending");
        Check(WallPresentation.Blend(0,0,54,0)==(4,80) && WallPresentation.Blend(0,0,57,0)==(4,100),"special translucent tile overrides retained");
        Check(WorldEffectArtwork.BlendChannel(200,100,4,0)==100 && WorldEffectArtwork.BlendChannel(200,100,4,128)==150,"wall zero opacity has no effect-layer default strength");
        Check(WorldEffectArtwork.BlendChannel(100,200,5,128)==200,"lighten walls do not darken underlying pixels");
        var artwork=new WorldArtwork(root);
        // Identical DIBs moved in0.4.59: independently SHA-matched old3185→3209,
        // old4149→4175,old2283→2307. Keep the same artwork assertion, not a weaker one.
        var newWalls=File.Exists(Path.Combine(root,"data","pub","dat_itbun001.epf")) &&
            Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(Path.Combine(root,"gfx","gfx009.egf"))))=="0940870F53D706F45B95D0B1627775C7D4AA4FD0E93EEE85DF2E0C22E238E3AA";
        var wallA=newWalls?3209:3185;var wallB=newWalls?4175:4149;var wallC=newWalls?2307:2283;
        var originalWallA=artwork.Archive(9).Bitmap(wallA);var originalWallB=artwork.Archive(9).Bitmap(wallB);
        Check(WallArtwork.Read(originalWallA).Frames==1 && WallArtwork.Read(originalWallB).Frames==2,$"original extended walls: {WallArtwork.Read(originalWallA).Frames}/{WallArtwork.Read(originalWallB).Frames}; header {string.Join(",",originalWallA.Rgba.Take(8))}/{string.Join(",",originalWallB.Rgba.Take(8))}");
        var switchedMap=Directory.GetFiles(Path.Combine(root,"data","maps"),"*.emf")
            .Select(p=>WorldMap.Load(File.ReadAllBytes(p)))
            .First(m=>m.SwitchTiles.Any(s=>!s.Value.VisibleWhenOff && m.Layers[4].Any(t=>(t.X,t.Y)==s.Key && t.Graphic>0)));
        var linked=switchedMap.SwitchTiles.First(s=>!s.Value.VisibleWhenOff && switchedMap.Layers[4].Any(t=>(t.X,t.Y)==s.Key && t.Graphic>0));
        var objectTile=switchedMap.Layers[4].First(t=>(t.X,t.Y)==linked.Key) with {X=3,Y=3};
        var switchLayers=Enumerable.Range(0,14).Select(_=>(IReadOnlyList<MapTile>)Array.Empty<MapTile>()).ToArray();
        switchLayers[4]=[objectTile];
        var controlled=new WorldMap("Switch fixture",7,7,0,switchLayers)
            {SwitchTiles=new Dictionary<(int,int),MapSwitchTile>{{(3,3),linked.Value}}};
        var toggle=new byte[1000];toggle[linked.Value.Id]=1;
        var emptySwitchMap=controlled with {Layers=Enumerable.Range(0,14).Select(_=>(IReadOnlyList<MapTile>)Array.Empty<MapTile>()).ToArray()};
        var cameraSwitch=new WorldCamera(3,3,320,240);
        var off=WorldRenderer.Render(controlled,root,camera:cameraSwitch,artwork:artwork);
        var on=WorldRenderer.Render(controlled with {SwitchValues=toggle},root,camera:cameraSwitch,artwork:artwork);
        Check(off.Rgba.SequenceEqual(WorldRenderer.Render(emptySwitchMap,root,camera:cameraSwitch,artwork:artwork).Rgba),"off switch suppresses actual linked artwork");
        Check(!off.Rgba.SequenceEqual(on.Rgba),"server switch makes actual linked artwork visible");
        if(previews is not null)
        {
            Directory.CreateDirectory(previews);
            var wallLayers=Enumerable.Range(0,14).Select(_=>(IReadOnlyList<MapTile>)Array.Empty<MapTile>()).ToArray();
            wallLayers[8]=new[]{new MapTile(2,2,wallA),new MapTile(4,2,wallB),new MapTile(2,4,wallC)};
            var fixture=new WorldMap("Offline extended walls",7,7,1,wallLayers);
            foreach(var phase in new[]{0,1})
            {
                var image=WorldRenderer.Render(fixture,root,camera:new WorldCamera(3,3,390,300),artwork:artwork,animationFrame:phase,presentationMilliseconds:phase*250);
                File.WriteAllBytes(Path.Combine(previews,$"extended-walls-{phase}.png"),WorldRenderer.Png(image));
            }
        }
        var npcSounds=Enumerable.Range(1,artwork.Npcs.Count).Select(artwork.Npcs.WalkSound).Where(id=>id>0).Distinct().ToArray();
        Check(npcSounds.Order().SequenceEqual(Enumerable.Range(1,7)),"current NPC walk-sound operand resolves seven original groups");
        foreach(var id in npcSounds)Check(File.Exists(Path.Combine(root,WorldSceneSound.RelativePath(id,WorldSoundBank.Walk)!)),"each referenced NPC walk sound exists in its own bank");
        // Geometry comparisons isolate the counter pixels from map lighting.
        var bank=WorldMap.Load(File.ReadAllBytes(Path.Combine(root,"data","maps","00021.emf"))) with {LightMode=0};
        var withoutTops=bank with {Layers=bank.Layers.Select((layer,index)=>index==6
            ?(IReadOnlyList<MapTile>)Array.Empty<MapTile>():layer).ToArray()};
        // Sample the exposed surface above the front walls, and the unchanged
        // wall/floor below it, using real map tiles and original artwork.
        foreach(var tile in bank.Layers[6].Where(t=>(t.X,t.Y) is (9,6) or (10,6) or (11,3)))
        foreach(var size in new[]{(640,480),(390,700)})
        {
            var camera=new WorldCamera(tile.X,tile.Y,size.Item1,size.Item2);
            var scene=WorldRenderer.Render(bank,root,camera:camera,artwork:artwork);
            var baseline=WorldRenderer.Render(withoutTops,root,camera:camera,artwork:artwork);
            var top=artwork.Archive(4).Bitmap(tile.Graphic);
            var (x,y)=camera.Project(tile.X,tile.Y);
            ReadOnlySpan<byte> Pixel(Raster image,int px,int py)=>image.Rgba.AsSpan((py*image.Width+px)*4,4);
            Check(Pixel(scene,x,y-40).SequenceEqual(Pixel(top,32,8)),"Bank counter surface must remain visible above its walls.");
            Check(!Pixel(scene,x,y-40).SequenceEqual(Pixel(baseline,x,y-40)),"Removing counter tops must visibly remove the surface.");
            Check(Pixel(scene,x,y+8).SequenceEqual(Pixel(baseline,x,y+8)),"Counter positioning must preserve the lower wall/floor.");
        }
        foreach(var path in Directory.GetFiles(Path.Combine(root,"data","maps"),"*.emf"))
        {
            var map=WorldMap.Load(File.ReadAllBytes(path));
            if(!map.Name.Contains("bank",StringComparison.OrdinalIgnoreCase))continue;
            var image=WorldRenderer.Render(map,root,camera:new WorldCamera((map.Width-1)/2.0,(map.Height-1)/2.0),artwork:artwork);
            Check(image.Rgba.Length==640*480*4,$"{map.Name} renders with its secondary tile artwork.");
        }
        var overview=WorldRenderer.RenderOverview(bank,root);
        var withoutTopOverview=WorldRenderer.RenderOverview(withoutTops,root);
        Check(!overview.Image.Rgba.SequenceEqual(withoutTopOverview.Image.Rgba),"Textured overview must retain the bank's secondary counter surfaces.");
        // The overview must use real original actor artwork, including current
        // appearances, movement and removal, beneath the separate UIKit markers.
        var plainLayers=Enumerable.Range(0,14).Select(_=>(IReadOnlyList<MapTile>)Array.Empty<MapTile>()).ToArray();
        var floor=bank.Layers[0].First(t=>t.Graphic>0).Graphic;
        var arena=new WorldMap("Overview sprite checks",12,12,floor,plainLayers);
        // Independent ground-contact regression: terrain projection is the diamond
        // center, not its lower tip. The former +16 body offset put the player's
        // feet into the next half-row, beside an NPC on the adjacent lower tile.
        foreach(var zoom in new[]{.5,1.0,2.0})
        foreach(var gender in new[]{0,1})foreach(var direction in Enumerable.Range(0,4))
        {
            var subject=new WorldActor(17,"Anchor fixture",6,6,direction,gender,0,0,0,100,100,new int[9]);
            var contactCamera=new WorldCamera(6,6,320,320);var contactPicking=new WorldPicking();
            var speech=new List<WorldSpeechPlacement>();
            WorldRenderer.Render(arena,root,[subject with {Speech=new WorldSpeech("Anchor",Environment.TickCount64)}],contactCamera,artwork,
                picking:contactPicking,scale:zoom,speechPlacements:speech);
            var lowest=-1;
            for(var py=0;py<320;py++)for(var px=0;px<320;px++)
                if(contactPicking.ActorAt(px,py)==subject.Id)lowest=Math.Max(lowest,py);
            Check(lowest>=160-8*zoom && lowest<=160,"Standing feet must contact their own terrain diamond at every facing, gender and zoom.");
            Check(speech.Single().HeadY==(int)(160-58*zoom),"Player speech must follow the corrected body origin.");
        }
        foreach(var name in new[]{"Rat","Pirate","Sky Fox"})
        {
            var definition=Enumerable.Range(1,artwork.Npcs.Count).First(id=>artwork.Npcs.Name(id)?.Contains(name,StringComparison.OrdinalIgnoreCase)==true);
            foreach(var direction in Enumerable.Range(0,4))
            {
                var pick=new WorldPicking();var speech=new List<WorldSpeechPlacement>();var npc=new WorldNpc(23,definition,6,6,direction){Speech=new WorldSpeech("Anchor",Environment.TickCount64)};
                WorldRenderer.Render(arena,root,camera:new WorldCamera(6,6,320,320),artwork:artwork,npcs:[npc],picking:pick,speechPlacements:speech);
                var lowest=-1;
                for(var py=0;py<320;py++)for(var px=0;px<320;px++)if(pick.NpcAt(px,py)==23)lowest=Math.Max(lowest,py);
                Check(lowest>=148 && lowest<=160,"Rat, pirate and Sky Fox feet use their own original tile placement.");
                var npcGraphic=artwork.Npcs.Graphic(definition);var standing=artwork.Archive(24).OptionalBitmap((npcGraphic-1)*40+1)!;
                var offset=artwork.NpcPlacements.Offset(npcGraphic,direction);
                Check(speech.Single().HeadY==160+offset.Y-standing.Height,"NPC speech shares the corrected body anchor.");
            }
        }
        var empty=WorldRenderer.RenderOverview(arena,root,artwork:artwork).Image;
        var actor=new WorldActor(1,"Offline",4,4,0,0,0,1,0,100,100,new int[9]);
        var goat=Enumerable.Range(1,artwork.Npcs.Count).First(id=>artwork.Npcs.Name(id)=="Goat");
        var merchant=Enumerable.Range(1,artwork.Npcs.Count).First(id=>artwork.Npcs.Name(id)=="Creative Caroline");
        var actorScene=WorldRenderer.RenderOverview(arena,root,[actor],artwork:artwork).Image;
        Check(!actorScene.Rgba.SequenceEqual(empty.Rgba),"Overview must draw a full character sprite.");
        Check(!WorldRenderer.RenderOverview(arena,root,[actor with {Gender=1}],artwork:artwork).Image.Rgba.SequenceEqual(actorScene.Rgba),"Overview must honor character appearance changes.");
        Check(!WorldRenderer.RenderOverview(arena,root,[actor with {Sitting=true}],artwork:artwork).Image.Rgba.SequenceEqual(actorScene.Rgba),"Overview must use the seated character pose.");
        foreach(var definition in new[]{goat,merchant})
            Check(!WorldRenderer.RenderOverview(arena,root,npcs:[new(1,definition,6,6,0)],artwork:artwork).Image.Rgba.SequenceEqual(empty.Rgba),"Overview must draw full monster and friendly NPC sprites.");
        var scaledCamera=new WorldCamera(6,6,320,396);
        var scaledBare=WorldRenderer.Render(arena,root,npcs:[new(1,goat,6,6,0)],camera:scaledCamera,artwork:artwork,scale:.5);
        var scaledHealth=WorldRenderer.Render(arena,root,npcs:[new WorldNpc(1,goat,6,6,0){HealthPercent=50,Hits=[new CombatHit(12,Environment.TickCount64-200,false)]}],camera:scaledCamera,artwork:artwork,scale:.5);
        Check(!scaledBare.Rgba.SequenceEqual(scaledHealth.Rgba),"Zoomed-out gameplay must retain visible NPC health feedback.");
        var scaledView=new WorldView(scaledCamera,.5);var scaledTile=scaledView.Project(9,8);var pickedTile=scaledView.TileAt(scaledTile.X,scaledTile.Y);
        Check(Math.Abs(pickedTile.X-9)<1e-9 && Math.Abs(pickedTile.Y-8)<1e-9,"Zoomed-out ground picking must use the displayed scale.");
        var plainNpc=new WorldNpc(1,goat,6,6,0);
        var npcScene=WorldRenderer.RenderOverview(arena,root,npcs:[plainNpc],artwork:artwork).Image;
        Check(WorldRenderer.RenderOverview(arena,root,npcs:[plainNpc with {HealthPercent=50,Hits=[new(10,Environment.TickCount64,false)]}],artwork:artwork).Image.Rgba.SequenceEqual(npcScene.Rgba),"Scaled overview must omit normal-viewport combat labels while retaining the full NPC sprite.");
        Check(WorldRenderer.RenderOverview(arena,root,npcs:[plainNpc with {DiedMilliseconds=Environment.TickCount64-1000}],artwork:artwork).Image.Rgba.SequenceEqual(empty.Rgba),"Completed NPC death fades must disappear from the overview.");
        var departed=WorldRenderer.RenderOverview(arena,root,actors:[],npcs:[],artwork:artwork).Image;
        Check(departed.Rgba.SequenceEqual(empty.Rgba),"Removing scene entities must leave no stale sprites.");
        var spriteMotion=new WorldMotion();spriteMotion.Update([(false,1,4,4)],0);spriteMotion.Update([(false,1,5,4)],.25);
        var moving=WorldRenderer.RenderOverview(arena,root,[actor with {X=5}],artwork:artwork,motion:spriteMotion,seconds:.375).Image;
        var arrived=WorldRenderer.RenderOverview(arena,root,[actor with {X=5}],artwork:artwork,motion:spriteMotion,seconds:1).Image;
        Check(!moving.Rgba.SequenceEqual(arrived.Rgba),"Overview must render shared walking interpolation and settle at the confirmed tile.");
        // The old bounded gameplay render clipped the distant edges of large maps.
        // A whole-map backdrop must show original terrain at all four corners.
        var layers=Enumerable.Range(0,14).Select(_=>(IReadOnlyList<MapTile>)Array.Empty<MapTile>()).ToArray();
        var corners=new[]{(0,0),(119,0),(0,89),(119,89)};
        var graphic=bank.Layers[0].First(t=>t.Graphic>0).Graphic;
        layers[0]=corners.Select(p=>new MapTile(p.Item1,p.Item2,graphic)).ToArray();
        var large=new WorldMap("Overview bounds",120,90,0,layers);
        var full=WorldRenderer.RenderOverview(large,root);
        Check(full.Image.Width<=2048 && full.Image.Height<=1536,"Whole-map texture must keep bounded memory use.");
        Check(!WorldRenderer.RenderOverview(large,root,[actor with {X=60,Y=44}],artwork:artwork).Image.Rgba.SequenceEqual(full.Image.Rgba),"Large-map downsampling must retain character sprites.");
        Check(!WorldRenderer.RenderOverview(large,root,npcs:[plainNpc with {X=62,Y=44}],artwork:artwork).Image.Rgba.SequenceEqual(full.Image.Rgba),"Large-map downsampling must retain monster sprites.");
        foreach(var (tx,ty) in corners)
        {
            var x=(int)Math.Round(full.Image.Width/2.0+((tx-59.5)-(ty-44.5))*32*full.Scale);
            var y=(int)Math.Round(full.Image.Height/2.0+((tx-59.5)+(ty-44.5))*16*full.Scale);
            var visible=false;
            for(var dy=-1;dy<=1;dy++)for(var dx=-1;dx<=1;dx++)
            {
                var p=((y+dy)*full.Image.Width+x+dx)*4;
                visible|=!full.Image.Rgba.AsSpan(p,3).SequenceEqual(new byte[]{17,25,32});
            }
            Check(visible,$"Whole-map texture must retain the distant terrain tile at {tx},{ty}.");
        }
        // The shared scaled renderer also supports viewport-sized offline exports.
        // Runtime gestures have tighter mobile limits; exports retain distant corners.
        var fitView=new WorldView(new WorldCamera(59.5,44.5,320,396),.04);
        var small=WorldRenderer.Render(large,root,camera:fitView.Camera,artwork:artwork,scale:fitView.Scale);
        Check(small.Width==320 && small.Height==396,"Scaled exports must retain the requested viewport-sized buffer.");
        foreach(var (x,y) in corners)
        {
            var p=fitView.Project(x,y);var visible=false;
            for(var dy=-1;dy<=1;dy++)for(var dx=-1;dx<=1;dx++)
            {
                var offset=(((int)Math.Round(p.Y)+dy)*small.Width+(int)Math.Round(p.X)+dx)*4;
                visible|=!small.Rgba.AsSpan(offset,3).SequenceEqual(new byte[]{17,25,32});
            }
            Check(visible,"Viewport-sized exports must retain all four map corners.");
        }
        var normalView=new WorldView(new WorldCamera(4.25,5.5,320,396));
        var normalPoint=normalView.Project(7,8);var original=normalView.Camera.Project(7,8);
        Check(Math.Abs(normalPoint.X-original.Item1)<1 && Math.Abs(normalPoint.Y-original.Item2)<1,"Opening the overlay must use the normal scene's exact projection.");
        var anchor=normalView.TileAt(70,140);var zoomedView=normalView.ZoomAt(1.7,70,140);var afterZoom=zoomedView.TileAt(70,140);
        Check(Math.Abs(anchor.X-afterZoom.X)<1e-9 && Math.Abs(anchor.Y-afterZoom.Y)<1e-9,"Pinch must preserve its world anchor.");
        var pannedView=zoomedView.Pan(45,-30);var beforePan=zoomedView.Project(7,8);var afterPan=pannedView.Project(7,8);
        Check(Math.Abs(afterPan.X-beforePan.X-45)<1e-9 && Math.Abs(afterPan.Y-beforePan.Y+30)<1e-9,"Map panning must translate the shared projection by the exact drag.");
        Check(normalView.Scale==1 && normalView.Camera.X==4.25 && normalView.Camera.Y==5.5,"Map gestures must leave the original gameplay view unchanged.");
        return checks;
    }
}
