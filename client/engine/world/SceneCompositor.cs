using Endless.Apple.Protocol;
using System.Runtime.InteropServices;
namespace Endless.Apple.World;
using static RasterBlitter;

/// <summary>Depth-ordered dynamic scene composition, including lighting and feedback.</summary>
internal static class SceneCompositor
{
    internal readonly record struct SceneEntity(int X,int Y,int Kind,int Order,int Sequence,WorldActor? Actor=null,WorldNpc? Npc=null,WorldGroundItem? Item=null,WorldSceneEffect? Effect=null,WorldRangedTrace? Trace=null,CharacterLayer? Trail=null,WorldGroundDevice? Device=null);
    internal sealed class SceneScratch
    {
        internal readonly List<SceneEntity> Entities=[];
        internal readonly List<PreparedScenery> VisibleScenery=[];
        internal readonly List<(int X,int Y)> Lights=[];
        internal readonly HashSet<(int X,int Y)> Emitted=[];
        internal readonly CachedEffectGroups<WorldPlayerEffect> Players=new(e=>e.PlayerId);
        internal readonly CachedEffectGroups<WorldNpcEffect> Npcs=new(e=>e.NpcId);
        private Dictionary<(int X,int Y),int>? pressureFrames;
        internal Dictionary<(int X,int Y),int> PressureFrames=>pressureFrames??=new();
        private Raster? underlayTerrain;
        internal Raster? UnderlayTerrain(int width,int height)
        {
            if((long)width*height*4>TerrainFrameCache.MaximumBytes)return null;
            if(underlayTerrain is not {} image || image.Width!=width || image.Height!=height)
                underlayTerrain=new(width,height,new byte[checked(width*height*4)]);
            return underlayTerrain;
        }
        internal void Release()
        {
            Entities.Clear();Lights.Clear();Emitted.Clear();VisibleScenery.Clear();
            pressureFrames?.Clear();
            if(VisibleScenery.Capacity>8192)VisibleScenery.TrimExcess();
            if(Entities.Capacity>8192)Entities.TrimExcess();
            if(Lights.Capacity>8192)Lights.TrimExcess();
            if(Emitted.EnsureCapacity(0)>8192)Emitted.TrimExcess();
        }
    }
    private static readonly Comparison<SceneEntity> DepthOrder=(a,b)=>
    {
        var order=(a.X+a.Y).CompareTo(b.X+b.Y);if(order!=0)return order;
        order=a.X.CompareTo(b.X);if(order!=0)return order;
        order=a.Kind.CompareTo(b.Kind);if(order!=0)return order;
        order=a.Order.CompareTo(b.Order);return order!=0?order:a.Sequence.CompareTo(b.Sequence);
    };
    private static readonly Comparison<SceneEntity> DesktopDepthOrder=DesktopSceneOrder.CompareEntities;
    internal static Raster Render(WorldMap map, string assetRoot, IReadOnlyCollection<WorldActor>? actors = null, WorldCamera? camera = null, WorldArtwork? artwork = null, IReadOnlyCollection<WorldNpc>? npcs = null, int animationFrame = 0, WorldMotion? motion = null, double seconds = 0, IReadOnlyCollection<WorldGroundItem>? groundItems = null, IReadOnlySet<(int X,int Y)>? openDoors = null, WorldPicking? picking = null, CutscenePresentation? cutscene = null,double scale=1,bool renderFeedback=true,ICollection<WorldSpeechPlacement>? speechPlacements=null,IReadOnlyCollection<WorldSceneEffect>? effects=null,IReadOnlyCollection<WorldPlayerEffect>? playerEffects=null,IReadOnlyCollection<WorldNpcEffect>? npcEffects=null,Raster? target=null,WorldRenderMetrics? metrics=null,IReadOnlyDictionary<int,int>? resourceAmounts=null,IReadOnlyCollection<WorldRangedTrace>? rangedTraces=null,IReadOnlySet<int>? questNpcDefinitions=null,long? presentationMilliseconds=null,WorldEntityDrawRange? entityRange=null,IReadOnlyList<WorldGroundDevice>? groundDevices=null,int? localPlayerId=null,ICollection<WorldSoundCue>? ambientSounds=null,IReadOnlyList<WorldArenaBoundary>? arenaBoundaries=null,bool showMapShadows=true,int viewerAdministrativeRank=0)
    {
        metrics?.Begin();
        artwork ??= new WorldArtwork(assetRoot);
        var scratch=artwork.Scratch;
        try
        {
        var now=presentationMilliseconds??Environment.TickCount64;
        var lightRange=artwork.DesktopEnvironmentEffects?artwork.LightClock.Update(map,cutscene,now):WorldLighting.Range(map,cutscene);
        var lightingActive=lightRange.Ambient!=255;
        var lightFlicker=artwork.DesktopEnvironmentEffects &&
            (renderFeedback?artwork.LightFlicker.Update(map,now,ambientSounds):map.LightMode==3);
        var desktop=artwork.DesktopEnvironmentEffects;
        if(artwork.DesktopEnvironmentEffects)artwork.MapEffects.PreparePlayers(map,actors,motion,seconds,now,localPlayerId,ambientSounds);
        if(renderFeedback && (artwork.DesktopEnvironmentEffects || artwork.DesktopLifeEffects))artwork.AdvanceDesktopViewport(now);
        if(artwork.DesktopLifeEffects && renderFeedback)artwork.CastClock.BeginFrame(map,actors);
        artwork.FishingClock.BeginFrame(map,actors);
        int downedOpacity=artwork.DesktopLifeEffects?artwork.DownedBodyOpacity:255;
        bool ActorVisibleToViewer(WorldActor actor)=>!artwork.DesktopLifeEffects || actor.VisibleTo(localPlayerId,viewerAdministrativeRank);
        int ActorOpacity(WorldActor actor)=>artwork.DesktopLifeEffects
            ?actor.Downed?downedOpacity:actor.Invisible || actor.Faded || actor.VisibilityChanging?100:255
            :CharacterLifePresentation.Opacity(actor,now);
        var attached=scratch.Players.Update(playerEffects);
        var npcAttached=scratch.Npcs.Update(npcEffects);
        if(cutscene is not null)npcs=WorldCutscene.PresentNpcs(npcs??[],cutscene);
        else npcs??=[];
        artwork.NpcIdle.UpdateRendered(map,npcs,artwork,now,motion,seconds);
        if(cutscene is not null && camera is not null)
        {
            var focus=cutscene.SpeakerDefinition is {} speaker ? npcs.FirstOrDefault(n=>n.DefinitionId==speaker):null;
            if(cutscene.Camera is {} center)camera=new WorldCamera(center.X,center.Y,camera.Width,camera.Height);
            else if(focus is not null)camera=new WorldCamera(focus.X,focus.Y,camera.Width,camera.Height);
            else if(cutscene.Npcs.Length>0)camera=new WorldCamera(cutscene.Npcs.Average(n=>n.X),cutscene.Npcs.Average(n=>n.Y),camera.Width,camera.Height);
        }
        // Original45980c/4596a8 shifts the viewport horizontally at100ms ticks.
        // Moving the render camera keeps scenery, actors, effects and picking together.
        if(cutscene?.Shake is {} shake && shake.Offset(now) is var shakeX && shakeX!=0)
        {
            var view=camera??new WorldCamera((map.Width-1)/2.0,(map.Height-1)/2.0,
                Math.Min(2048,(map.Width+map.Height)*32+64),Math.Min(1536,(map.Width+map.Height)*16+320));
            camera=new WorldCamera(view.X-shakeX/64.0,view.Y+shakeX/64.0,view.Width,view.Height);
        }
        ScenePosition Position(bool npc,int id,int x,int y) => motion?.Position(npc,id,seconds) ?? new ScenePosition(x,y);
        metrics?.Mark(WorldRenderStage.SceneSetup);
        var underTerrain=artwork.DesktopEnvironmentEffects && artwork.MapEffects.HasPass(map,4);
        var sceneCamera=camera??new WorldCamera((map.Width-1)/2.0,(map.Height-1)/2.0,
            Math.Min(2048,(map.Width+map.Height)*32+64),Math.Min(1536,(map.Width+map.Height)*16+320));
        var pressureTerrain=map.HasPressureTerrain;
        Dictionary<(int X,int Y),int>? pressureFrames=null;
        if(pressureTerrain && effects is not null)
            foreach(var effect in effects)
                if(effect.TerrainPress?.FrameAt(now) is >0 and var frame)
                    (pressureFrames??=scratch.PressureFrames)[(effect.X,effect.Y)]=frame;
        var terrain=TerrainRenderer.Render(map,artwork.Archive(4),camera,animationFrame,scale,
            underTerrain?scratch.UnderlayTerrain(sceneCamera.Width,sceneCamera.Height):target,
            pressureFrames is null && artwork.TerrainCacheEnabled && cutscene?.Distortion is null?artwork.TerrainCache:null,
            pressureFrames is null && artwork.TerrainCacheEnabled && cutscene?.Distortion is null?artwork.TerrainChunks:null,transparentBackground:underTerrain,
            pressureTerrain:pressureTerrain,pressureFrames:pressureFrames,desktopPhase:desktop?artwork.DesktopTerrainPhase(map,now):null);
        var result=terrain;
        if(underTerrain)
        {
            result=target??new Raster(terrain.Width,terrain.Height,new byte[terrain.Rgba.Length]);
            if(result.Width!=terrain.Width || result.Height!=terrain.Height || result.Rgba.Length!=terrain.Rgba.Length)
                throw new ArgumentException("Frame buffer dimensions do not match the viewport.",nameof(target));
            MemoryMarshal.Cast<byte,uint>(result.Rgba).Fill(BitConverter.IsLittleEndian?0xff201911u:0x111920ffu);
            artwork.MapEffects.Draw(result,map,sceneCamera,artwork.LightClock.EmitterPhase,
                lightingActive,scale,now,artwork.SceneryBlendClock.Alternate,pass:4);
            Blit(result.Rgba,result.Width,result.Height,terrain,0,0,terrain.Width,terrain.Height);
        }
        metrics?.Mark(WorldRenderStage.Terrain);
        picking?.Reset(result.Width,result.Height);
        (int X,int Y) ScenePoint(double x,double y,int tileX,int tileY,int pass=14)
        {
            var point=sceneCamera.Project(x,y);
            var offset=cutscene?.Distortion?.Offset(tileX,tileY,pass,now)??default;
            return (point.X+offset.X,point.Y+offset.Y);
        }
        if(desktop && arenaBoundaries is {Count:>0} && artwork.Archive(3).OptionalBitmap(38) is {} arenaSheet)
            ArenaBoundaryArtwork.Draw(result,arenaSheet,sceneCamera,arenaBoundaries,map,now,scale);
        if(effects is {Count:>0})
        {
            Raster? footprintSheet=null;
            foreach(var effect in effects)
            {
                if(effect.FootprintDirection is not int direction || direction is <0 or >3 ||
                    (uint)effect.X>=(uint)map.Width || (uint)effect.Y>=(uint)map.Height)continue;
                var opacity=effect.FootprintOpacity(now);
                if(opacity==0)continue;
                var point=ScenePoint(effect.X,effect.Y,effect.X,effect.Y,0);
                footprintSheet??=artwork.Archive(3).OptionalBitmap(13);
                if(footprintSheet is null)continue;
                // GFX003/13 has two 4x13 boot strips and, from 0.4.61,
                // two 4x21 animal strips. Exclude the one-pixel separators.
                var animal=effect.TrackStyle is 1 or 2 && footprintSheet.Width>=169 && footprintSheet.Height>=46;
                var width=animal?21:13;
                var strip=animal?(effect.TrackStyle-1)*85:(effect.FootprintKind-1)*53;
                Blit(result.Rgba,result.Width,result.Height,footprintSheet,point.X-width/2,point.Y-9,width,animal?17:18,
                    strip+direction*width,animal?29:10,opacity:opacity,scale:scale,effectBlend:2);
            }
        }
        // Current map order follows 0x462eee..0x4656b0, not the classic nine-layer order.
        // Archive IDs are verified at each official renderer's 0x6e9464 call.
        var plan=WorldRenderPlan.For(map);
        var scenery=artwork.Scenery(map);
        var elevations=plan.Elevations;
        int Elevation(int x,int y) => elevations.GetValueOrDefault((x,y));
        var mechanisms=MapMechanismIndex.For(map.Mechanisms);
        int MechanismLift(int x,int y)=>mechanisms.StandingLift(x,y,map.MechanismStates);
        int ActorLift(WorldActor actor)=>Elevation(actor.X,actor.Y)+MechanismLift(actor.X,actor.Y)+CharacterHop.Height(map,motion,actor,seconds,now,desktop:artwork.DesktopEnvironmentEffects);
        int HeadOffset(WorldActor actor)=>!actor.Sitting?0:actor.ChairSitting
            ?(actor.Direction is 1 or 2?11:9)+actor.Gender:(actor.Direction is 1 or 2?21:18)+2*actor.Gender;
        var capacity=(groundItems?.Count??0)+(cutscene?.Items.Length??0)+(cutscene?.Effects.Length??0)+(effects?.Count??0)+(actors?.Count??0)+(npcs?.Count??0);
        var entities=scratch.Entities;entities.Clear();
        entities.EnsureCapacity(artwork.SceneCullingEnabled?Math.Min(capacity,artwork.SceneEntityCapacity):capacity);
        var considered=0;
        bool Keep(bool visible){considered++;return visible;}

        bool Visible(int left,int top,int width,int height)
        {
            if(!artwork.SceneCullingEnabled)return true;
            var x=result.Width/2.0+(left-result.Width/2.0)*scale;
            var y=result.Height/2.0+(top-result.Height/2.0)*scale;
            return Math.Floor(x)<result.Width && Math.Ceiling(x+width*scale)>0
                && Math.Floor(y)<result.Height && Math.Ceiling(y+height*scale)>0;
        }
        bool Nearby(double x,double y)=>entityRange?.Contains(x,y)!=false;
        WorldActor? npcViewer=null;
        if(desktop && actors is not null)
            foreach(var actor in actors)
                if(localPlayerId is null || actor.Id==localPlayerId)
                {npcViewer=actor;break;}
        int NpcOpacity(WorldNpc npc)=>npcViewer is null?npc.DeathOpacity(now):
            WorldNpcVisibility.Opacity(npc,artwork.Npcs.VisibilityMode(npc.DefinitionId),npcViewer,now);
        bool ItemVisible(WorldGroundItem item)
        {
            if(!Nearby(item.X,item.Y))return false;
            if(!artwork.SceneCullingEnabled)return true;
            var definition=artwork.Items.Find(item.ItemId);
            if(definition is null || definition.InventoryGraphic<=0)return false;
            if(artwork.Archive(26).BitmapSize(definition.GroundGraphic(item.Amount)) is not {} size)return true;
            var point=ScenePoint(item.X,item.Y,item.X,item.Y,15);
            return Visible(point.X-size.Width/2,point.Y-size.Height/2-Elevation(item.X,item.Y)-MechanismLift(item.X,item.Y),size.Width,size.Height);
        }
        (int X,int Y) NpcOffset(WorldNpc npc)
        {
            return artwork.NpcPlacements.Offset(artwork.Npcs.Graphic(npc.DefinitionId),npc.Direction,npc.AttackPhase(now)==1);
        }
        bool NpcVisible(WorldNpc npc)
        {
            var proximity=Position(true,npc.Id,npc.X,npc.Y);
            if(!Nearby(proximity.X,proximity.Y) || NpcOpacity(npc)==0)return false;
            // Attached effects can extend far beyond body bounds; keep their owner.
            if(!artwork.SceneCullingEnabled || npcAttached?[npc.Id].Any()==true)return true;
            var point=ScenePoint(proximity.X,proximity.Y,npc.X,npc.Y);
            if(Visible(point.X,point.Y-Elevation(npc.X,npc.Y),1,1))return true;
            var graphic=artwork.Npcs.Graphic(npc.DefinitionId);
            if(graphic is <=0 or >1600)return true;
            var size=artwork.NpcBounds(graphic);
            var offset=NpcOffset(npc);point=(point.X+offset.X,point.Y+offset.Y);
            var height=Math.Max(size.Height+15,88); // Quest and sleeping markers.
            return Visible(point.X-Math.Max(size.Width/2,12),point.Y-height-Elevation(npc.X,npc.Y),Math.Max(size.Width,24),height);
        }
        WorldActor PresentedActor(WorldActor actor) =>
            !actor.Dead && motion?.MovingDirection(false,actor.Id,seconds) is {} facing && actor.Direction!=facing
                ?actor with {Direction=facing}:actor;
        IReadOnlyList<CharacterLayer> ActorLayers(WorldActor actor,long attackAge,bool casting,int hop) =>
            actor.Dead?artwork.Poses.Get(actor,CharacterPose.Standing):actor.Sitting
                ?artwork.Poses.Get(actor,actor.ChairSitting?CharacterPose.ChairSitting:CharacterPose.Sitting)
                :casting?artwork.Poses.Get(actor,CharacterPose.Casting):attackAge is >=0 and <400
                ?artwork.Poses.Get(actor,CharacterPose.Attacking,(int)(attackAge/200))
                :motion?.WalkingFrame(false,actor.Id,seconds) is {} frame
                    ?artwork.Poses.Get(actor,CharacterPose.Walking,hop>0?0:frame):artwork.Poses.Get(actor,CharacterPose.Standing);
        bool ActorVisible(WorldActor source)
        {
            if(!ActorVisibleToViewer(source))return false;
            var proximity=Position(false,source.Id,source.X,source.Y);
            if(!Nearby(proximity.X,proximity.Y))return false;
            // Mounted art has separate rider offsets; retain it and attached effects.
            if(!artwork.SceneCullingEnabled || source.Mounted || attached?[source.Id].Any()==true)return true;
            var actor=PresentedActor(source);
            var point=ScenePoint(proximity.X,proximity.Y,actor.X,actor.Y);
            if(Visible(point.X,point.Y-Elevation(actor.X,actor.Y),1,1))return true;
            var age=!actor.Dead && actor.AttackStartedMilliseconds is {} started?now-started:-1;
            var casting=artwork.DesktopLifeEffects && renderFeedback?artwork.CastClock.Visible(actor,now,false):CharacterCastPresentation.Visible(actor,now);
            var hop=CharacterHop.Height(map,motion,actor,seconds,now,desktop:artwork.DesktopEnvironmentEffects);
            var top=WorldSpriteAnchor.Top(point.Y,WorldSpriteAnchor.PlayerHeight,Elevation(actor.X,actor.Y)+MechanismLift(actor.X,actor.Y)+hop);
            bool LayerVisible(CharacterLayer layer)
            {
                if(artwork.Archive(layer.Archive).BitmapSize(layer.Graphic) is not {} size)return true;
                var width=layer.Width??size.Width;var height=layer.Height??size.Height;
                return Visible(point.X+(layer.Flip?-layer.Left-width:layer.Left),top+layer.Top,width,height);
            }
            // Rod/float and lifted catch artwork extend beyond the sitting body.
            if(actor.Sitting && !actor.Dead && actor.Fishing is not null && Visible(point.X-80,top-30,160,150))return true;
            foreach(var layer in ActorLayers(actor,age,casting,hop))
            {
                if(LayerVisible(layer))return true;
                if(!actor.Dead && !casting && (age<0 || age>=400) && layer.Archive==11
                    && CharacterEmoteFace.Layer(actor,layer,now,motion?.WalkingFrame(false,actor.Id,seconds) is not null) is {} face && LayerVisible(face))return true;
            }
            return !casting && age is >=200 and <400 && WeaponSlash.Layer(actor,artwork.Items) is {} slash && LayerVisible(slash);
        }
        bool EffectVisible(WorldSceneEffect effect)
        {
            if(!Nearby(effect.X,effect.Y))return false;
            if(!artwork.SceneCullingEnabled)return true;
            var definition=artwork.Effects.Find(effect.EffectId);
            var frame=definition?.FrameAt(now-effect.StartedMilliseconds);
            if(definition is null || frame is null)return false;
            var point=ScenePoint(effect.X,effect.Y,effect.X,effect.Y);
            var x=point.X-2+definition.X+frame.X;
            var y=point.Y+15-Elevation(effect.X,effect.Y)+definition.Y+frame.Y-(definition.Centered?30:0);
            for(var layer=2;layer<=3;layer++)
                if(definition.Layers[layer].Mode is >=1 and <=3)
                {
                    if(artwork.Archive(27).BitmapSize(WorldEffectArtwork.Graphic(definition,layer)) is not {} size)return true;
                    var width=size.Width/definition.SheetFrames;
                    if(Visible(x-width/2,y-size.Height,width,size.Height))return true;
                }
            return false;
        }
        if(groundDevices is not null)foreach(var device in groundDevices)
            if(Nearby(device.X,device.Y))
            {
                var point=ScenePoint(device.X,device.Y,device.X,device.Y);
                if(Keep(Visible(point.X-36,point.Y-76,72,100)))
                    entities.Add(new(device.X,device.Y,-1,device.Id,entities.Count,Device:device));
            }
        foreach(var item in groundItems??[])if(Keep(ItemVisible(item)))entities.Add(new(item.X,item.Y,0,item.Id,entities.Count,Item:item));
        if(cutscene is not null)foreach(var item in cutscene.Items)
            if(item.X>=0 && item.Y>=0 && item.X<map.Width && item.Y<map.Height && Keep(ItemVisible(item)))
                entities.Add(new(item.X,item.Y,0,item.Id,entities.Count,Item:item));
        foreach(var actor in actors??[])
        {
            if(!Nearby(actor.X,actor.Y) || !ActorVisibleToViewer(actor))continue;
            if(Keep(ActorVisible(actor)))entities.Add(new(actor.X,actor.Y,1,entities.Count,entities.Count,Actor:actor));
            if(DashTrailPresentation.TryGet(actor,now,out var direction,out var distance))
            {
                var dash=actor.DashPresentation!;
                var dx=Math.Sign(dash.ToX-dash.FromX);var dy=Math.Sign(dash.ToY-dash.FromY);
                for(var i=0;i<=distance;i++)
                {
                    if(!DashTrailPresentation.HasReached(actor,i,Position(false,actor.Id,actor.X,actor.Y)))continue;
                    var x=dash.FromX+dx*i;var y=dash.FromY+dy*i;
                    if(x<0 || y<0 || x>=map.Width || y>=map.Height)continue;
                    var point=ScenePoint(x,y,x,y);
                    var layer=DashTrailPresentation.Layer(direction,DashTrailPresentation.Part(direction,i,distance));
                    if(Nearby(x,y) && Keep(Visible(point.X+layer.Left,point.Y+layer.Top-Elevation(x,y),32,74)))
                        entities.Add(new(x,y,3,entities.Count,entities.Count,Trail:layer));
                }
            }
        }
        foreach(var npc in npcs??[])if(Keep(NpcVisible(npc)))entities.Add(new(npc.X,npc.Y,2,entities.Count,entities.Count,Npc:npc));
        if(cutscene is not null)foreach(var effect in cutscene.Effects)
            if(effect.X>=0 && effect.Y>=0 && effect.X<map.Width && effect.Y<map.Height && Keep(EffectVisible(effect)))
                entities.Add(new(effect.X,effect.Y,3,entities.Count,entities.Count,Effect:effect));
        foreach(var effect in effects??[])
            if(effect.FootprintDirection is null && effect.TerrainPress is null && effect.X>=0 && effect.Y>=0 && effect.X<map.Width && effect.Y<map.Height && Keep(EffectVisible(effect)))
                entities.Add(new(effect.X,effect.Y,3,entities.Count,entities.Count,Effect:effect));
        foreach(var trace in rangedTraces??[])
            if(trace.Active(now))foreach(var tile in RangedTracePresentation.Tiles(map,trace,openDoors))
                {
                    var point=ScenePoint(tile.X,tile.Y,tile.X,tile.Y);
                    if(Nearby(tile.X,tile.Y) && Keep(Visible(point.X,point.Y-32-(trace.Direction is 1 or 2?10:19)-Elevation(tile.X,tile.Y),32,18)))
                        entities.Add(new(tile.X,tile.Y,3,entities.Count,entities.Count,Trace:trace));
                }
        if(metrics is not null)
        {
            metrics.SceneEntities=entities.Count;
            metrics.CulledEntities=considered-entities.Count;
        }
        artwork.SceneEntityCapacity=entities.Count;
        if(desktop)
        {
            // 412663 draws emitters for Y-1 only after completing every X
            // on the current row. The marker participates in the same merge
            // even when the row has no visible scenery or actors.
            foreach(var row in artwork.MapEffects.Rows(map))
                if(row+1<map.Height)entities.Add(new(int.MaxValue,row+1,DesktopSceneOrder.AmbientRowKind,0,entities.Count));
        }
        entities.Sort(desktop?DesktopDepthOrder:DepthOrder);
        metrics?.Mark(WorldRenderStage.ScenePreparation);
        void DrawEntity(SceneEntity entity)
        {
            if(entity.Kind==DesktopSceneOrder.AmbientRowKind)
            {
                artwork.MapEffects.Draw(result,map,sceneCamera,artwork.LightClock.EmitterPhase,
                    lightingActive,scale,now,artwork.SceneryBlendClock.Alternate,pass:2,row:entity.Y-1);
                return;
            }
            if(entity.Actor is {} actor)DrawActor(actor);
            else if(entity.Npc is {} npc)DrawNpc(npc);
            else if(entity.Device is {} device)
            {
                var tile=ScenePoint(device.X,device.Y,device.X,device.Y);
                var sheet=artwork.Archive(3).OptionalBitmap(device.Kind==GroundDeviceKind.Portal?46:45);
                var crop=GroundDeviceArtwork.Region(device,artwork,now);
                if(crop is {} area && sheet is not null && area.X+area.Width<=sheet.Width && area.Y+area.Height<=sheet.Height)
                    {
                    int opacity=device.Kind is GroundDeviceKind.Portal or GroundDeviceKind.Grave
                        ?(int)Math.Clamp((device.Expires-now)*255/1000,0,255):255;
                    Blit(result.Rgba,result.Width,result.Height,sheet,tile.X+area.Left,tile.Y+area.Top,area.Width,area.Height,area.X,area.Y,opacity:opacity,scale:scale);
                }
            }
            else if(entity.Item is {} item)DrawGroundItem(item);
            else if(entity.Effect is {} effect)DrawEffect(effect);
            else if(entity.Trail is {} trail)
            {
                var sprite=artwork.Archive(trail.Archive).OptionalBitmap(trail.Graphic);if(sprite is null)return;
                var point=ScenePoint(entity.X,entity.Y,entity.X,entity.Y);
                // Decorative pixels never alter picking or authoritative coordinates.
                Blit(result.Rgba,result.Width,result.Height,sprite,point.X+trail.Left,point.Y+trail.Top-Elevation(entity.X,entity.Y),
                    trail.Width!.Value,trail.Height!.Value,trail.SourceX,trail.SourceY,colorKeyPixel:sprite.Width-1,opacity:trail.Opacity,scale:scale,effectBlend:2);
            }
            else if(entity.Trace is {} trace)
            {
                var layer=RangedTracePresentation.Layer(trace);var sprite=artwork.Archive(3).OptionalBitmap(13);
                if(sprite is null)return;
                var point=ScenePoint(entity.X,entity.Y,entity.X,entity.Y);
                Blit(result.Rgba,result.Width,result.Height,sprite,point.X,point.Y-32-(trace.Direction is 1 or 2?10:19)-Elevation(entity.X,entity.Y),
                    32,18,layer.SourceX,layer.SourceY,colorKeyPixel:sprite.Width-1,opacity:240,scale:scale,effectBlend:2);
            }
        }
        void DrawEffect(WorldSceneEffect effect)
        {
            var (x,y)=ScenePoint(effect.X,effect.Y,effect.X,effect.Y);
            DrawEffectLayers(effect.EffectId,effect.StartedMilliseconds,x-2,y+15-Elevation(effect.X,effect.Y),2,3);
        }
        void DrawEffectLayers(int id,long started,int x,int y,int first,int last,int centerHeight=60)
        {
            var definition=artwork.Effects.Find(id);
            var frame=definition?.FrameAt(now-started);
            if(definition is null || frame is null)return;
            x+=definition.X+frame.X;y+=definition.Y+frame.Y-(definition.Centered?centerHeight/2:0);
            for(var layer=first;layer<=last;layer++)
            {
                var appearance=definition.Layers[layer];
                if(appearance.Mode is <1 or >3)continue;
                var sprite=artwork.Archive(27).OptionalBitmap(WorldEffectArtwork.Graphic(definition,layer));
                if(sprite is null)continue;
                var width=sprite.Width/definition.SheetFrames;
                if(width<=0 || frame.GraphicFrame*width+width>sprite.Width)continue;
                Blit(result.Rgba,result.Width,result.Height,sprite,x-width/2,y-sprite.Height,width,sprite.Height,
                    sourceX:frame.GraphicFrame*width,opacity:appearance.Strength,scale:scale,effectBlend:appearance.Mode);
            }
        }
        void DrawGroundItem(WorldGroundItem item)
        {
            var definition = artwork.Items.Find(item.ItemId);
            if (definition == null || definition.InventoryGraphic <= 0) return;
            if(item.Id==70001 && !GroundItemPresentation.LocalActive(item,definition,now))return;
            // Desktop MapItemGraphicProvider: odd resources are ground sprites,
            // even resources are bag sprites. Current assets use archive 26.
            var sprite = artwork.Archive(26).OptionalBitmap(definition.GroundGraphic(item.Amount));
            if (sprite == null) return;
            var (x,y) = ScenePoint(item.X,item.Y,item.X,item.Y,15);
            Blit(result.Rgba,result.Width,result.Height,sprite,x-sprite.Width/2,
                y-sprite.Height/2-Elevation(item.X,item.Y)-MechanismLift(item.X,item.Y),sprite.Width,sprite.Height,picking:picking,scale:scale);
        }
        void DrawNpc(WorldNpc npc)
        {
            var age = npc.DiedMilliseconds is {} died ? now-died : -1;
            var opacity=NpcOpacity(npc);
            if(opacity==0)return;
            var graphic = artwork.Npcs.Graphic(npc.DefinitionId);
            if (graphic is <= 0 or > 1600 || npc.Direction is < 0 or > 3) return;
            var back = npc.Direction is 1 or 2;
            var baseGraphic = (graphic-1)*40+1;
            var walking = motion?.WalkingFrame(true,npc.Id,seconds);
            var attackPhase=npc.AttackPhase(now);
            // Original desktop attack frames: front +12/+13, rear +14/+15.
            // The current material loader retains these original resources.
            var attack=attackPhase>=0?(back?14:12)+attackPhase:(int?)null;
            var special=age<0 && attack is null && npc.ScenePose?.Active(now)==true;
            var sleeping=age<0 && npc.StatusMode==4;
            var sleepGraphic=NpcStatusArtwork.SleepingBodyGraphic(graphic,npc.Direction);
            var sleepBody=sleeping && artwork.Npcs.HasSleepingPose(npc.DefinitionId) && !special && attack is null && walking is null && artwork.Archive(24).HasVisibleBitmap(sleepGraphic)
                ?artwork.Archive(24).OptionalBitmap(sleepGraphic):null;
            // Current63619d..63624c: the retained counter pauses during actions;
            // phases2..4 select alternate art(base+1/front,+3/rear).
            var idle=artwork.NpcIdle.AlternateFrame(npc) && age<0 && !sleeping
                && artwork.Archive(24).HasVisibleBitmap(baseGraphic+(back?3:1))?1:0;
            // Original four walking frames: front +4 and rear +8.
            var specialGraphic=baseGraphic+(back?17:16);
            var specialBody=special && artwork.Archive(24).HasVisibleBitmap(specialGraphic)?artwork.Archive(24).OptionalBitmap(specialGraphic):null;
            var bodyGraphic=baseGraphic+(attack ?? (walking is {} frame ? (back ? 8 : 4)+frame : (back ? 2 : 0)+idle));
            var visibleGraphic=NpcBodyArtwork.VisibleGraphic(baseGraphic,back,bodyGraphic,artwork.Archive(24).HasVisibleBitmap);
            var sprite = specialBody ?? sleepBody ?? (visibleGraphic is {} body?artwork.Archive(24).OptionalBitmap(body):null);
            if (sprite == null) return;
            var position = Position(true,npc.Id,npc.X,npc.Y);
            var (x,y) = ScenePoint(position.X,position.Y,npc.X,npc.Y);
            var offset=NpcOffset(npc);x+=offset.X;y+=offset.Y;
            // Current6efaf3/6efce2: share the NPC body foot and loaded frame height,
            // with layer1 behind and layers2/3 above; effect pixels are not pickable.
            void AttachedEffects(int first,int last)
            {
                if(npcAttached is null)return;
                foreach(var effect in npcAttached[npc.Id])
                    if(effect.DefinitionId==npc.DefinitionId && now-effect.StartedMilliseconds>=0 && now-effect.StartedMilliseconds<effect.DurationMilliseconds)
                        DrawEffectLayers(effect.EffectId,effect.StartedMilliseconds,x,y-Elevation(npc.X,npc.Y),first,last,sprite.Height);
            }
            AttachedEffects(1,1);
            Blit(result.Rgba,result.Width,result.Height,sprite,x-sprite.Width/2,WorldSpriteAnchor.Top(y,sprite.Height,Elevation(npc.X,npc.Y)),
                sprite.Width,sprite.Height,flip:npc.Direction is 2 or 3,opacity:opacity,picking:picking,actorId:age<0?WorldPicking.NpcTarget(npc.Id):0,scale:scale);
            AttachedEffects(2,3);
            // Current6f0234: mode4 uses four original Z frames, each three
            //100ms ticks, anchored(−12,−64) from the same sprite foot.
            if(cutscene is null && age<0 && questNpcDefinitions?.Contains(npc.DefinitionId)==true && artwork.NpcStatus.AvailableQuest is {} questMarker)
                Blit(result.Rgba,result.Width,result.Height,questMarker,x-4,WorldSpriteAnchor.Top(y,sprite.Height,Elevation(npc.X,npc.Y))-15,9,12,scale:scale);
            if(desktop && renderFeedback && age<0 && npc.Alert?.FrameAt(now) is {} alertFrame)
            {
                if(npc.Speech?.Active(now)!=true &&
                    !npc.Hits.Any(hit=>now-hit.StartedMilliseconds is >=0 and <1200) && artwork.NpcStatus.Sheet is {} alertSheet)
                    Blit(result.Rgba,result.Width,result.Height,alertSheet,x-12,y-64-Elevation(npc.X,npc.Y),24,24,
                        1+25*(alertFrame%8),15+25*(alertFrame/8),scale:scale);
            }
            else if(sleeping && artwork.NpcStatus.SleepingFrame(NpcStatusArtwork.FrameAt(now-npc.StatusStartedMilliseconds)) is {} indicator)
                Blit(result.Rgba,result.Width,result.Height,indicator,x-12,y-64-Elevation(npc.X,npc.Y),24,24,scale:scale);
        }
        void DrawActor(WorldActor actor)
        {
            actor=PresentedActor(actor);
            if (actor.X < 0 || actor.Y < 0 || actor.X > 249 || actor.Y > 249) return;
            var position = Position(false,actor.Id,actor.X,actor.Y);
            // Projection is the floor diamond center. The desktop body origin is
            // 58 pixels above it; adding the floor half-height again drops players
            // half a tile below terrain and NPCs (including every equipment layer).
            var (x,y) = ScenePoint(position.X,position.Y,actor.X,actor.Y);
            var attackAge=!actor.Dead && actor.AttackStartedMilliseconds is {} started ? now-started : -1;
            var casting=artwork.DesktopLifeEffects && renderFeedback?artwork.CastClock.Visible(actor,now,true):CharacterCastPresentation.Visible(actor,now);
            var hop=CharacterHop.Height(map,motion,actor,seconds,now,desktop:artwork.DesktopEnvironmentEffects);
            var lift=Elevation(actor.X,actor.Y)+MechanismLift(actor.X,actor.Y)+hop;
            var layers=ActorLayers(actor,attackAge,casting,hop);
            // Current6eda33 draws attached layer1 behind the body;6ee203
            // draws layers2/3 above it. Both use the same60px effect height.
            void AttachedEffects(int first,int last)
            {
                if(attached is null)return;
                foreach(var effect in attached[actor.Id])
                    if(now-effect.StartedMilliseconds>=0 && now-effect.StartedMilliseconds<effect.DurationMilliseconds)
                        DrawEffectLayers(effect.EffectId,effect.StartedMilliseconds,x-2,y-1-lift,first,last);
            }
            int opacity=ActorOpacity(actor);
            if(renderFeedback && artwork.DesktopLifeEffects && actor.Speech?.Active(now)!=true)
            {
                var recovery=CharacterLifePresentation.RecoveryTicks(actor.RecoveryStartedMilliseconds,now);
                var downed=actor.Downed && actor.DeathStartedMilliseconds is not null;
                if((downed || recovery>0) && artwork.LifeMarkers is {} markers)
                {
                    // The Windows viewport shares the same anchor and atlas for both markers.
                    var phase=downed?CharacterLifePresentation.SkullFrame(actor.DeathStartedMilliseconds!.Value,now):recovery%4;
                    var sourceX=downed?139:164;
                    var alpha=150+phase*(downed?20:25);
                    // 4b75a0 blends toward the skull color; 4b73d8 only lightens for recovery.
                    Blit(result.Rgba,result.Width,result.Height,markers,x-12,y-86-lift+phase/2,24,24,sourceX,1,
                        opacity:alpha,scale:scale,effectBlend:downed?4:5);
                }
            }
            var mountItem=actor.Mounted?artwork.Items.Find(actor.Equipment.ElementAtOrDefault(7)):null;
            if(mountItem?.Graphic is >0 and <=362 && artwork.Mount(mountItem.Graphic) is {} placement)
            {
                var back=actor.Direction is 1 or 2;var flip=actor.Direction is 2 or 3;
                var sheet=artwork.Archive(28).OptionalBitmap((mountItem.Graphic-1)*40+1+(back?1:0));
                if(sheet is not null && sheet.Width>=16 && sheet.Width%8==0)
                {
                    var width=sheet.Width/8-1;var mountFrame=motion?.WalkingFrame(false,actor.Id,seconds) is {} stepping?4+stepping:0;
                    Blit(result.Rgba,result.Width,result.Height,sheet,x-width/2+(flip?-placement.X:placement.X),y-sheet.Height+8-placement.Y-lift,
                        width,sheet.Height,mountFrame*(width+1),0,flip,opacity:opacity,picking:picking,actorId:actor.Dead?0:actor.Id,scale:scale);
                    lift+=Math.Max(0,placement.RiderHeight);
                }
            }
            AttachedEffects(1,1);
            void DrawLayer(CharacterLayer layer,int offsetX=0,int offsetY=0)
            {
                var sprite = artwork.Archive(layer.Archive).OptionalBitmap(layer.Graphic);
                if (sprite == null) return;
                var width = layer.Width ?? sprite.Width;
                var height = layer.Height ?? sprite.Height;
                var left = layer.Flip ? -layer.Left-width : layer.Left;
                Blit(result.Rgba,result.Width,result.Height,sprite,x+left+offsetX,WorldSpriteAnchor.Top(y,WorldSpriteAnchor.PlayerHeight,lift)+layer.Top+offsetY,
                    width,height,layer.SourceX,layer.SourceY,layer.Flip,layer.Archive is 18 or 19 ? 32*sprite.Width+1 : null,layer.Opacity*opacity/255,picking,actor.Dead?0:actor.Id,scale);
            }
            foreach(var layer in layers)
            {
                DrawLayer(layer);
                if(!actor.Dead && !casting && (attackAge<0 || attackAge>=400) && layer.Archive==11 && CharacterEmoteFace.Layer(actor,layer,now,motion?.WalkingFrame(false,actor.Id,seconds) is not null) is {} face)DrawLayer(face);
            }
            if(!actor.Dead && actor.Sitting && actor.Fishing is {} fishing)
            {
                var (offsetX,offsetY)=artwork.DesktopLifeEffects?FishingPresentation.DesktopAdjustment:default;
                var (rodX,rodY)=artwork.DesktopLifeEffects?FishingPresentation.DesktopRodAdjustment(actor.Direction):default;
                DrawLayer(FishingPresentation.Rod(actor.Direction),rodX,rodY);
                var fishingPose=artwork.FishingClock.Get(actor,now);
                DrawLayer(FishingPresentation.Float(actor.Direction,fishingPose.Frame),offsetX,offsetY);
                if(FishingPresentation.Ripple(actor.Direction,fishingPose) is {} ripple)DrawLayer(ripple,offsetX,offsetY);
                if(FishingPresentation.Catch(actor.Direction,fishing,now) is {} catchPosition &&
                    artwork.Items.Find(fishing.ItemId)?.InventoryGraphic is >0 and var fishGraphic &&
                    artwork.Archive(26).OptionalBitmap(fishGraphic*2) is {} fish)
                    Blit(result.Rgba,result.Width,result.Height,fish,x+catchPosition.X+offsetX-fish.Width/2,
                        WorldSpriteAnchor.Top(y,WorldSpriteAnchor.PlayerHeight,lift)+catchPosition.Y+offsetY-fish.Height/2,
                        fish.Width,fish.Height,opacity:opacity,scale:scale);
            }
            if(!casting && attackAge is >=200 and <400 && WeaponSlash.Layer(actor,artwork.Items) is {} slash)DrawLayer(slash);
            AttachedEffects(2,3);
        }
        // Official0.4.59 viewport40e035 calls5c14c8 after lower layers,
        // before actors/foreground objects and the final lighting field.
        void DrawAttachedEmissions()
        {
            if(artwork.DesktopEnvironmentEffects)
                artwork.MapEffects.Draw(result,map,sceneCamera,artwork.LightClock.EmitterPhase,
                    lightingActive,scale,now,artwork.SceneryBlendClock.Alternate,pass:3);
            if(attached is null && npcAttached is null)return;
            var emitted=scratch.Emitted;emitted.Clear();
            foreach(var actor in actors??[])
            {
                if(!Nearby(actor.X,actor.Y) || !ActorVisibleToViewer(actor))continue;
                EffectEmission? emission=null;
                if(attached is not null)foreach(var effect in attached[actor.Id])
                    if(artwork.Effects.Find(effect.EffectId) is {} definition && EffectEmission.At(definition,now-effect.StartedMilliseconds) is {} value)emission=value;
                if(emission is not {} glow || !emitted.Add((actor.X,actor.Y)))continue;
                var position=Position(false,actor.Id,actor.X,actor.Y);var point=ScenePoint(position.X,position.Y,actor.X,actor.Y);
                if(artwork.DesktopEnvironmentEffects)glow.DrawDesktop(result,point.X,point.Y-ActorLift(actor),scale,now,actor.Id,artwork.SceneryBlendClock.Alternate);
                else glow.Draw(result,point.X,point.Y-ActorLift(actor),scale,now);
            }
            foreach(var npc in npcs??[])
            {
                if(!Nearby(npc.X,npc.Y) || NpcOpacity(npc)==0)continue;
                EffectEmission? emission=null;
                if(npcAttached is not null)foreach(var effect in npcAttached[npc.Id])
                    if(effect.DefinitionId==npc.DefinitionId && artwork.Effects.Find(effect.EffectId) is {} definition && EffectEmission.At(definition,now-effect.StartedMilliseconds) is {} value)emission=value;
                if(emission is not {} glow || !emitted.Add((npc.X,npc.Y)))continue;
                var position=Position(true,npc.Id,npc.X,npc.Y);var point=ScenePoint(position.X,position.Y,npc.X,npc.Y);
                if(artwork.DesktopEnvironmentEffects)glow.DrawDesktop(result,point.X,point.Y-Elevation(npc.X,npc.Y),scale,now,~npc.Id,artwork.SceneryBlendClock.Alternate);
                else glow.Draw(result,point.X,point.Y-Elevation(npc.X,npc.Y),scale,now);
            }
        }
        var emissionsDrawn=false;var upperGlowsDrawn=false;
        var entityIndex=0;
        IReadOnlyList<PreparedScenery> visibleScenery=scenery;
        if(artwork.SceneryIndexEnabled && artwork.SceneCullingEnabled && cutscene?.Distortion is null)
        {
            artwork.VisibleScenery(scenery,sceneCamera,scale,scratch.VisibleScenery);
            visibleScenery=scratch.VisibleScenery;
        }
        for(var sceneryIndex=0;sceneryIndex<visibleScenery.Count;sceneryIndex++)
        
        {
            var entry=visibleScenery[sceneryIndex];
            // 40d6b3 gates the map shadow pass before drawing; actor poses,
            // lighting and map geometry keep their normal paths.
            if(!showMapShadows && entry.Layer==1)continue;
            var e=entry.Resource is {} resource && resourceAmounts?.GetValueOrDefault(resource.Id)>0?resource.Active:entry;
            var foreground=desktop?DesktopSceneOrder.Foreground(e.Layer):e.Layer is 11 or 12 or 13;
            // Official412996 precedes the final foreground loops412a07/412d2f.
            if(desktop && !upperGlowsDrawn && foreground)
            {
                if(!emissionsDrawn){DrawAttachedEmissions();emissionsDrawn=true;}
                while(entityIndex<entities.Count)DrawEntity(entities[entityIndex++]);
                artwork.MapEffects.Draw(result,map,sceneCamera,artwork.LightClock.EmitterPhase,
                    lightingActive,scale,now,artwork.SceneryBlendClock.Alternate,pass:1);
                upperGlowsDrawn=true;
            }
            if (e.Layer is not (1 or 2))
            {
                if(!emissionsDrawn){DrawAttachedEmissions();emissionsDrawn=true;}
                while (entityIndex < entities.Count && (foreground || (desktop?DesktopSceneOrder.Before(entities[entityIndex],e)
                    :entities[entityIndex].X+entities[entityIndex].Y < e.Tile.X+e.Tile.Y)))
                { DrawEntity(entities[entityIndex++]); }
            }
            if(entry.Trap is {} trap && !trap.Visible(map.AmbientVariant,map.TrapPulse,
                trap.Mode!=0 && MapTrap.PlayerPresent(actors??[],trap.X,trap.Y),map.TrapPhaseReceived,map.HeldTrapTiles.Contains((trap.X,trap.Y))))continue;
            int? switchFrame=null;
            if(entry.Switch is {} linked)
            {
                int value=map.SwitchValues.Length>linked.Id?map.SwitchValues.Span[linked.Id]:0;
                if(value==0 && !linked.VisibleWhenOff)continue;
                switchFrame=Math.Clamp(value-1,0,e.Frames-1);
            }
            if(e.Sprite is not {} sprite)continue;
            var (x,y) = sceneCamera.Project(e.Tile.X,e.Tile.Y);
            if(cutscene?.Distortion is null && !Visible(x+e.Left,y+e.Top,e.Width,sprite.Height))continue;
            var jitter=cutscene?.Distortion?.Offset(e.Tile.X,e.Tile.Y,e.Layer,now)??default;
            x+=jitter.X;y+=jitter.Y;
            if(switchFrame is null && entry.Mechanism is {} mechanism)
            {
                // Official618f30 caps the requested frame at the sheet's last frame.
                var state=map.MechanismStates.GetValueOrDefault(mechanism.Id);
                var selected=e.Layer is 2 or 10 ? (state.Active!=mechanism.InvertActivation?1:0)
                    : mechanism.Kind==2?state.Dial:state.Active?1:0;
                switchFrame=Math.Clamp(selected,0,e.Frames-1);
            }
            if(switchFrame is null && e.StockResourceId is int stockId)
                switchFrame=resourceAmounts?.TryGetValue(stockId,out var stock)==true && stock==0?1:0;
            var frame=switchFrame??(e.WallVariant==16 && e.Frames==2?1:e.DoorFrames
                ?openDoors?.Contains((e.Tile.X,e.Tile.Y))==true?1:0
                :e.AnimationFrame(animationFrame,now,desktop));
            var blend=e.Layer is 2 or 4 or 7 or 8 or 9 or 13?WallPresentation.Blend(e.WallStyle,e.WallStrength,e.Layer is 2 or 4 or 7 or 13?0:map.TileTypes.GetValueOrDefault((e.Tile.X,e.Tile.Y)),now,artwork.DesktopEnvironmentEffects?artwork.SceneryBlendClock:null):(0,255);
            Blit(result.Rgba,result.Width,result.Height,sprite,x+e.Left,y+e.Top,e.Width,sprite.Height,
                sourceX:frame*e.Width,opacity:e.Layer==1?128:blend.Item2,picking:picking,actorId:e.Target,scale:scale,effectBlend:blend.Item1);
        }
        if(!emissionsDrawn)DrawAttachedEmissions();
        while (entityIndex < entities.Count) DrawEntity(entities[entityIndex++]);
        if(artwork.DesktopEnvironmentEffects && !upperGlowsDrawn)
            artwork.MapEffects.Draw(result,map,sceneCamera,artwork.LightClock.EmitterPhase,
                lightingActive,scale,now,artwork.SceneryBlendClock.Alternate,pass:1);
        metrics?.Mark(WorldRenderStage.World);
        if(lightingActive)
        {
            var lights=scratch.Lights;lights.Clear();
            foreach(var actor in actors??[])
            {
                if(!Nearby(actor.X,actor.Y) || !ActorVisibleToViewer(actor))continue;
                if(actor.Dead)continue;
                var pos=Position(false,actor.Id,actor.X,actor.Y);
                var point=ScenePoint(pos.X,pos.Y,actor.X,actor.Y);
                lights.Add((point.X,point.Y-14-ActorLift(actor)));
            }
            foreach(var npc in npcs??[])
            {
                if(!Nearby(npc.X,npc.Y) || NpcOpacity(npc)==0)continue;
                if(npc.DiedMilliseconds is not null)continue;
                var pos=Position(true,npc.Id,npc.X,npc.Y);
                var point=ScenePoint(pos.X,pos.Y,npc.X,npc.Y);
                lights.Add((point.X,point.Y-14-Elevation(npc.X,npc.Y)));
            }
            if(artwork.DesktopEnvironmentEffects)
                WorldLighting.ApplyDesktop(result,map,cutscene,lights,scale,lightRange,
                    artwork.MapEffects,sceneCamera,artwork.LightClock.EmitterPhase,now,artwork.SceneryBlendClock.Alternate,lightFlicker);
            else WorldLighting.Apply(result,map,cutscene,lights,scale,lightRange);
        }
        if(artwork.DesktopEnvironmentEffects)
            artwork.MapEffects.Draw(result,map,sceneCamera,artwork.LightClock.EmitterPhase,
                lightingActive,scale,now,artwork.SceneryBlendClock.Alternate);
        if(desktop && map.AuthoredWeather.Kind==DesktopWaterLight.WeatherKind)
            artwork.WaterLight?.Apply(result,sceneCamera,scale,now);
        metrics?.Mark(WorldRenderStage.Lighting);
        (int X,int Y) FeedbackPoint(int x,int y)=>((int)(result.Width/2.0+(x-result.Width/2.0)*scale),
            (int)(result.Height/2.0+(y-result.Height/2.0)*scale));
        // Keep feedback legible while its anchor follows the scaled body.
        // Feedback belongs above world scenery, while actor bodies still participate in depth sorting.
        if(renderFeedback && cutscene is null)foreach(var actor in actors??[])
        {
            if(!Nearby(actor.X,actor.Y) || !ActorVisibleToViewer(actor))continue;
            if(actor.Speech is not { } speech || !speech.Active(now) || actor.MaxHp>0 && actor.Hp<=0)continue;
            var position=Position(false,actor.Id,actor.X,actor.Y);
            var (x,y)=ScenePoint(position.X,position.Y,actor.X,actor.Y);
            var head=FeedbackPoint(x,WorldSpriteAnchor.PlayerHead(y,HeadOffset(actor),ActorLift(actor)));
            var gap=actor.Hits.Any(h=>now-h.StartedMilliseconds is >=0 and <1200)?48:12;
            if(speechPlacements is not null)speechPlacements.Add(new(actor.Id,speech,head.X,head.Y,gap,result.Width,result.Height,SpeakerName:actor.Name));
            else artwork.Speech.Draw(result,speech,head.X,head.Y-(int)Math.Round(gap*result.Width/320.0));
        }
        if(renderFeedback)foreach(var npc in npcs ?? [])
        {
            if(!Nearby(npc.X,npc.Y) || NpcOpacity(npc)==0)continue;
            var npcSpeech=cutscene is {SpeakerDefinition:{} sceneSpeaker,Speech:{} sceneSpeech} && npc.DefinitionId==sceneSpeaker
                ?sceneSpeech:cutscene is null?npc.Speech:null;
            var hasSpeech=npc.DiedMilliseconds is null && npcSpeech is {} activeSpeech && activeSpeech.Active(now);
            if(npc.HealthPercent==null && npc.Hits.Count==0 && !hasSpeech)continue;
            var graphic=artwork.Npcs.Graphic(npc.DefinitionId);
            if(graphic<=0)continue;
            var sprite=artwork.Archive(24).OptionalBitmap((graphic-1)*40+1);
            if(sprite==null)continue;
            var position=Position(true,npc.Id,npc.X,npc.Y);
            var (x,y)=ScenePoint(position.X,position.Y,npc.X,npc.Y);
            var offset=NpcOffset(npc);x+=offset.X;y+=offset.Y;
            var head=FeedbackPoint(x,WorldSpriteAnchor.Top(y,sprite.Height,Elevation(npc.X,npc.Y)));
            if(hasSpeech && npcSpeech is {} speech)
            {
                var gap=npc.Hits.Any(h=>now-h.StartedMilliseconds is >=0 and <1200)?48:12;
                if(speechPlacements is not null)speechPlacements.Add(new(npc.Id,speech,head.X,head.Y,gap,result.Width,result.Height,true,artwork.Npcs.Name(npc.DefinitionId)));
                else artwork.Speech.Draw(result,speech,head.X,head.Y-(int)Math.Round(gap*result.Width/320.0));
            }
            CombatOverlay.Draw(result,npc,head.X,head.Y,now,artwork.CombatSprites);
        }
        if(renderFeedback)foreach(var actor in actors ?? [])
        {
            if(actor.Emote is {} emote && emote.FrameAt(now) is {} frame && WorldEmote.Row(emote.Kind) is >=0 and var row
                && !actor.Dead && artwork.EmoteSheet is {} sheet)
            {
                var pos=Position(false,actor.Id,actor.X,actor.Y);var point=ScenePoint(pos.X,pos.Y,actor.X,actor.Y);
                Blit(result.Rgba,result.Width,result.Height,sheet,point.X-25,WorldSpriteAnchor.PlayerHead(point.Y,HeadOffset(actor),ActorLift(actor))-50,50,50,
                    sourceX:frame*50,sourceY:row*50,opacity:192,scale:scale);
            }
            if(actor.Hits.Count==0)continue;
            var position=Position(false,actor.Id,actor.X,actor.Y);
            var (x,y)=ScenePoint(position.X,position.Y,actor.X,actor.Y);
            var head=FeedbackPoint(x,WorldSpriteAnchor.PlayerHead(y,HeadOffset(actor),ActorLift(actor)));
            CombatOverlay.Draw(result,actor,head.X,head.Y,now,artwork.CombatSprites);
        }
        metrics?.Mark(WorldRenderStage.Feedback);
        return result;
        }
        finally{if(artwork.DesktopEnvironmentEffects)artwork.MapEffects.ClearAudioSink();scratch.Release();}
    }
}
