using System.Runtime.CompilerServices;
using Endless.Apple.Protocol;
namespace Endless.Apple.World;

/// <summary>Official staged radial glows, scanline flares and map-light emitters.</summary>
internal sealed class DesktopMapEffects(string? root=null,Func<Raster?>? loadSpriteAtlas=null)
{
    private readonly record struct Entry(MapAmbientEffect Effect,int Selector,int Identity,IDesktopEmitterState? State);
    private sealed record Prepared(Entry[][] Passes,Entry[] Lights,bool NeedsPlayers,bool NeedsLocalPlayer,
        Dictionary<int,Entry[]> RowEntries,int[] Rows,bool HasNonRowGraphics,int FirstRow);
    private readonly ConditionalWeakTable<IReadOnlyList<MapAmbientEffect>,Prepared> prepared=new();
    private readonly DesktopPlayerTiles players=new();
    private static bool Radial(int kind)=>kind is >=10 and <=21 or 24;
    private static bool Graphical(int kind)=>Radial(kind) || DesktopMapSprite.Supports(kind) || DesktopColumnTextures.Supports(kind) || DesktopWaterParticles.Supports(kind) || kind is 22 or 40 or 41 || kind is >=60 and <=62;
    private static bool NeedsLocalPlayer(int kind)=>kind is 22 or 40 or 41 || DesktopColumnTextures.Supports(kind) || DesktopWaterParticles.Supports(kind);
    private static bool Light(int kind)=>kind is >=1 and <=9;
    private int pulseFrame,viewportFrames;
    private DesktopNoiseTexture? noiseTexture;
    private bool noiseLoaded;
    private DesktopBeamTexture? beamTexture;
    private bool beamLoaded;
    private DesktopColumnTextures? columnTextures;
    private bool columnsLoaded;
    private Raster? spriteAtlas;
    private bool spriteAtlasLoaded;
    private byte[]? mutableMask;
    private DesktopGlowMask? recentMask;
    private byte recentMaskStrength;
    private byte[]? flareSpan;
    private (int X,int Y)? localPlayer;
    private ICollection<WorldSoundCue>? soundSink;
    internal void ClearAudioSink()=>soundSink=null;
    internal void Advance(){pulseFrame=(pulseFrame+1)%9;viewportFrames++;}
    private Prepared? active;
    private IReadOnlyList<MapAmbientEffect>? activeEffects;
    private IReadOnlyList<MapTile>[]? activeLayers;
    private Prepared Definitions(WorldMap map)
    {
        // Five passes and the cadence query share one set of emitter definitions.
        if(active is {} current && ReferenceEquals(activeEffects,map.AmbientEffects) &&
            ReferenceEquals(activeLayers,map.Layers))return current;
        var candidate=prepared.GetValue(map.AmbientEffects,Build);
        if(!ReferenceEquals(active,candidate) || !ReferenceEquals(activeLayers,map.Layers))
        {
            foreach(var pass in candidate.Passes)
                foreach(var entry in pass)entry.State?.Reset();
            players.Reset();active=candidate;activeEffects=map.AmbientEffects;activeLayers=map.Layers;
        }
        return candidate;
    }
    internal ReadOnlySpan<int> Rows(WorldMap map)=>Definitions(map).Rows;
    internal void PreparePlayers(WorldMap map,IReadOnlyCollection<Endless.Apple.Protocol.WorldActor>? actors,WorldMotion? motion,double seconds,long now,int? localPlayerId=null,ICollection<WorldSoundCue>? sounds=null)
    {
        var definitions=Definitions(map);
        localPlayer=null;soundSink=sounds;
        if(definitions.NeedsLocalPlayer && localPlayerId is {} id && actors is not null)
        {
            if(actors is IReadOnlyList<Endless.Apple.Protocol.WorldActor> list)
            {
                for(var i=0;i<list.Count;i++)if(list[i].Id==id){localPlayer=(list[i].X,list[i].Y);break;}
            }
            else foreach(var actor in actors)if(actor.Id==id){localPlayer=(actor.X,actor.Y);break;}
        }
        if(definitions.NeedsPlayers)players.Update(map,actors,motion,seconds,now);
    }
    internal bool HasEffects(WorldMap map)
    {
        var definitions=Definitions(map);
        return definitions.HasNonRowGraphics || definitions.FirstRow<map.Height-1 ||
            definitions.Lights.Length>0 && WorldLighting.Range(map,null).Ambient!=255;
    }
    internal bool HasPass(WorldMap map,int pass)=>(uint)pass<5 && Definitions(map).Passes[pass].Length>0;
    private static Prepared Build(IReadOnlyList<MapAmbientEffect> definitions)
    {
        var result=new List<Entry>();
        foreach(var source in definitions)
        {
            if(source.Kind==0)continue;
            var selector=Random.Shared.Next(2);
            if(Graphical(source.SecondaryKind) || Light(source.SecondaryKind))Add(source with{Kind=source.SecondaryKind,Parameter=0,
                Size=source.SecondarySize,Strength=source.SecondaryStrength,OffsetX=0,OffsetY=0,Placement=0},false);
            if(Graphical(source.Kind) || source.DrawPass==0 && Light(source.Kind))Add(source with{Size=Math.Max(1,source.Size)},true);
            void Add(MapAmbientEffect effect,bool initialize)
            {
                var id=result.Count;var seed=((ulong)(uint)id<<32)|(uint)id;
                IDesktopEmitterState? state=effect.Kind switch
                {
                    >=60 and <=62=>new DesktopNoiseState(effect.Kind,seed),
                    45 or >=50 and <=53=>new DesktopColumnClock(seed,effect.Kind),
                    55 or 59=>new DesktopWaterParticles(effect.Kind),
                    _ when DesktopMapSprite.Supports(effect.Kind)=>new DesktopMapSprite(effect.Kind,seed),
                    _ when DesktopGlowParticles.Required(effect.Kind)=>new DesktopGlowParticles(effect.Kind,effect.Size,seed,initialize),
                    _=>null
                };
                result.Add(new(effect,selector,id,state));
            }
        }
        var buckets=new List<Entry>?[5];
        var lights=new List<Entry>();
        var hasNonRowGraphics=false;
        foreach(var entry in result)
        {
            if(Light(entry.Effect.Kind)){lights.Add(entry);continue;}
            var pass=entry.Effect.DrawPass;
            if((uint)pass>=5)continue;
            (buckets[pass]??=[]).Add(entry);hasNonRowGraphics|=pass!=2;
        }
        var passes=Array.ConvertAll(buckets,static list=>list?.ToArray()??Array.Empty<Entry>());
        var rows=passes[2].GroupBy(static e=>e.Effect.Y).ToDictionary(static g=>g.Key,static g=>g.ToArray());
        var rowKeys=rows.Keys.ToArray();
        return new(passes,lights.ToArray(),result.Any(static e=>e.Effect.Condition==3),
            result.Any(static e=>NeedsLocalPlayer(e.Effect.Kind)),rows,rowKeys,hasNonRowGraphics,
            rowKeys.Length==0?int.MaxValue:rowKeys.Min());
    }
    internal static bool PhaseMatches(MapAmbientEffect effect,int phase,bool lighting,bool randomMask)
    {
        var first=effect.FirstPhase;var last=effect.LastPhase;
        if(lighting){if(first!=0)first--;if(last!=0)last--;}
        return first<=phase && (phase<last || !randomMask);
    }
    internal void Draw(Raster target,WorldMap map,WorldCamera camera,int phase,bool lighting,
        double scale,long now,bool alternate,int pass=0,int row=-1)
    {
        // Native movement may redraw faster than the default100ms viewport.
        // Stable frame samples retain visual noise without tying it to input FPS.
        var frame=unchecked((uint)(now/100));
        var definitions=Definitions(map);
        if((uint)pass>=5)return;
        var entries=pass==2?definitions.RowEntries.GetValueOrDefault(row):definitions.Passes[pass];
        if(entries is not {Length:>0})return;
        var maskFrame=pass==2?unchecked(frame^(uint)(row+1)*0x9e3779b9u):frame;
        var first=Sample(maskFrame,0x68bc21ebu)%3!=0;var second=Sample(maskFrame,0x02e5be93u)%3!=0;
        foreach(var entry in entries)
        {
            var effect=entry.Effect;
            if(effect.Kind==16 && alternate || !effect.ConditionMatches(map,players.Positions) ||
                !PhaseMatches(effect,phase,lighting,entry.Selector==0?first:second))continue;
            var point=camera.Project(effect.X,effect.Y);
            if(entry.State is DesktopMapSprite sprite)
            {
                var span=DesktopEffectEmission.UnclampedDiameter(effect.Size);
                var spriteLeft=point.X+(effect.Kind==23?116:-16)-span/2+effect.OffsetX;
                var x0=target.Width/2.0+(spriteLeft-target.Width/2.0)*scale;
                // Native sprite emitters advance while horizontally near the
                // viewport even when their current sprite is above the screen.
                if(x0+span*scale<0 || x0-span*scale>=target.Width)continue;
                var spriteRandom=new DesktopEffectRandom(((ulong)frame<<32)|Sample(frame,(uint)entry.Identity));
                if(sprite.Prepare(unchecked((byte)effect.Strength),now,ref spriteRandom) is not {Opacity:>0} spriteFrame)continue;
                if(SpriteAtlas() is {} sheet)
                    DesktopMapSprite.Draw(target,sheet,effect.Kind,spriteLeft,point.Y-308-effect.OffsetY,spriteFrame,scale);
                continue;
            }
            if(entry.State is DesktopWaterParticles water)
            {
                var waterRandom=new DesktopEffectRandom(((ulong)frame<<32)|Sample(frame,(uint)entry.Identity));
                water.Advance(now,effect.X,effect.Y,localPlayer,soundSink,ref waterRandom);
                if(SpriteAtlas() is {} atlas)water.Draw(target,atlas,point.X-20+effect.OffsetX,point.Y-166-effect.OffsetY,scale);
                continue;
            }
            if(DesktopColumnTextures.Supports(effect.Kind))
            {
                if(localPlayer is not {} player)continue;
                var distance=Math.Abs((long)player.X-effect.X)+Math.Abs((long)player.Y-effect.Y);
                if(distance>=21)continue;
                if(!columnsLoaded){columnTextures=DesktopColumnTextures.Load(root);columnsLoaded=true;}
                if(columnTextures is null)continue;
                var texture=columnTextures.For(effect.Kind);
                var origin=DesktopColumnTextures.Origin(effect.Kind,texture.Width,texture.Height);
                var columnLeft=point.X+origin.Left+effect.OffsetX;var columnTop=point.Y+origin.Top-effect.OffsetY;
                var clock=entry.State as DesktopColumnClock;
                var splash=clock?.Splash;
                var visible=DesktopEffectPlane.Visible(target,columnLeft,columnTop,texture.Width,texture.Height,scale);
                if(!visible && (splash is null || !DesktopEffectPlane.Visible(target,columnLeft-8,columnTop,texture.Width+32,160,scale)))continue;
                var columnRandom=new DesktopEffectRandom(((ulong)frame<<32)|Sample(frame,(uint)entry.Identity));
                var columnStrength=DesktopEffectEmission.DistanceStrength(effect.Strength,(int)distance,alternate,columnRandom.Next());
                var scroll=clock?.Advance(now,texture.Height)??0;
                var alpha=MutablePlane(texture.Width*texture.Height);
                DesktopColumnTextures.Prepare(texture,alpha,effect.Kind,columnStrength,scroll,Math.Abs(pulseFrame-4)*.25,ref columnRandom);
                var tint=EffectEmission.DesktopColor(effect.Parameter);
                if(visible)DesktopEffectPlane.Blend(target,columnLeft,columnTop,texture.Width,texture.Height,alpha,tint.R,tint.G,tint.B,scale);
                if(splash is not null)
                {
                    splash.Advance(texture.Width,texture.Height,now,ref columnRandom);
                    if(SpriteAtlas() is {} atlas)splash.Draw(target,atlas,columnLeft,columnTop,scale);
                }
                continue;
            }
            if(effect.Kind is 40 or 41)
            {
                if(localPlayer is not {} player)continue;
                var distance=Math.Abs((long)player.X-effect.X)+Math.Abs((long)player.Y-effect.Y);
                if(distance>=21)continue;
                if(!beamLoaded){beamTexture=DesktopBeamTexture.Load(root);beamLoaded=true;}
                if(beamTexture is null)continue;
                var rotated=effect.Kind==41;var (width,height)=DesktopBeamTexture.Size(rotated);
                // 5c3bb0 uses393/186; 5c61b4 uses312/236 and subtracts
                // the full cropped width rather than its half for the rotated beam.
                var beamLeft=point.X+(rotated?-8-width:73-width/2)+effect.OffsetX;
                var beamTop=point.Y+(rotated?76:26)-height-effect.OffsetY;
                if(!DesktopEffectPlane.Visible(target,beamLeft,beamTop,width,height,scale))continue;
                var alpha=MutablePlane(width*height);
                var beamRandom=new DesktopEffectRandom(((ulong)frame<<32)|Sample(frame,(uint)entry.Identity));
                var beamStrength=DesktopEffectEmission.DistanceStrength(effect.Strength,(int)distance,alternate,beamRandom.Next());
                beamTexture.Prepare(alpha,beamStrength,rotated,ref beamRandom);
                var tint=EffectEmission.DesktopColor(effect.Parameter);
                DesktopEffectPlane.Blend(target,beamLeft,beamTop,width,height,alpha,tint.R,tint.G,tint.B,scale);
                continue;
            }
            if(entry.State is DesktopNoiseState noiseState)
            {
                if(!noiseLoaded){noiseTexture=DesktopNoiseTexture.Load(root);noiseLoaded=true;}
                if(noiseTexture is null)continue;
                var vertical=effect.Kind!=60;
                var width=vertical?DesktopNoiseTexture.Height:DesktopNoiseTexture.Width;
                var height=vertical?DesktopNoiseTexture.Width:DesktopNoiseTexture.Height;
                var noiseLeft=point.X-4-width/2+effect.OffsetX;var noiseTop=point.Y-2-height-effect.OffsetY;
                if(!DesktopEffectPlane.Visible(target,noiseLeft,noiseTop,width,height,scale))continue;
                var alpha=MutablePlane(width*height);
                var noiseRandom=new DesktopEffectRandom(((ulong)frame<<32)|Sample(frame,(uint)entry.Identity));
                var speed=viewportFrames>20?1+(int)(Sample(frame,0x52d6fcu)%2):1;
                noiseState.Prepare(noiseTexture,alpha,effect.Strength,now,speed,ref noiseRandom);
                var tint=EffectEmission.DesktopColor(effect.Parameter);
                DesktopEffectPlane.Blend(target,noiseLeft,noiseTop,width,height,alpha,tint.R,tint.G,tint.B,scale);
                continue;
            }
            if(effect.Kind==22)
            {
                if(localPlayer is not {} player)continue;
                var distance=Math.Abs((long)player.X-effect.X)+Math.Abs((long)player.Y-effect.Y);
                if(distance>=21)continue;
                var width=DesktopEffectEmission.UnclampedDiameter(effect.Size);
                var flareLeft=point.X-4-width/2+effect.OffsetX;var flareTop=point.Y+1-effect.OffsetY;
                if(!DesktopEffectPlane.Visible(target,flareLeft,flareTop,width,1,scale))continue;
                flareSpan??=new byte[DesktopFlareSpan.MaximumWidth];
                var span=flareSpan.AsSpan(0,width);
                var flareRandom=new DesktopEffectRandom(((ulong)frame<<32)|Sample(frame,(uint)entry.Identity));
                DesktopFlareSpan.Prepare(span,DesktopFlareSpan.Strength(effect.Strength,(int)distance),ref flareRandom);
                var tint=EffectEmission.DesktopColor(effect.Parameter);
                DesktopFlareSpan.Blend(target,flareLeft,flareTop,span,tint.R,tint.G,tint.B,scale);
                continue;
            }
            var diameter=DesktopMapGlowPresentation.Diameter(effect.Kind,effect.Size,alternate);
            // Native5c023c uses316/158, relative to the320/160 tile center.
            var left=point.X-4-diameter/2+effect.OffsetX;
            var top=point.Y-2-diameter/2-effect.OffsetY;
            if(!DesktopEffectPlane.Visible(target,left,top,diameter,diameter,scale))continue;
            var random=new DesktopEffectRandom(((ulong)frame<<32)|Sample(frame,(uint)entry.Identity));
            var noise=(int)(random.Next()%2);
            var strength=DesktopMapGlowPresentation.Strength(effect.Kind,effect.Strength,noise,alternate,pulseFrame,random.Next());
            if(diameter==0 || strength==0 && effect.Kind is not (11 or 12) && entry.State is not DesktopGlowParticles)continue;
            var color=EffectEmission.DesktopColor(effect.Parameter);
            var mask=recentMask;
            if(mask?.Diameter!=diameter || recentMaskStrength!=strength)
            {
                mask=DesktopGlowMask.Get(diameter,strength);
                recentMask=mask;recentMaskStrength=strength;
            }
            if(DesktopMapGlowAccents.Required(effect.Kind))
            {
                var alpha=MutablePlane(diameter*diameter);mask.Alpha.Span.CopyTo(alpha);
                if(entry.State is DesktopGlowParticles particles)particles.Apply(diameter,alpha,now,alternate,ref random);
                else DesktopMapGlowAccents.Apply(effect.Kind,diameter,alpha,ref random);
                mask.BlendWithAlpha(target,left,top,color.R,color.G,color.B,alpha,scale);
            }
            else mask.Blend(target,left,top,color.R,color.G,color.B,scale);
        }
    }
    private Raster? SpriteAtlas()
    {
        if(!spriteAtlasLoaded){spriteAtlas=loadSpriteAtlas?.Invoke();spriteAtlasLoaded=true;}
        return spriteAtlas is {Width:221,Height:460}?spriteAtlas:null;
    }
    private Span<byte> MutablePlane(int length)
    {
        if(mutableMask is null || mutableMask.Length<length)mutableMask=new byte[length];
        return mutableMask.AsSpan(0,length);
    }
    internal void ApplyLights(Span<byte> field,int width,int height,WorldMap map,WorldCamera camera,
        int phase,int bright,int ambient,double scale,long now,bool alternate)
    {
        if(ambient==255)return;
        var lights=Definitions(map).Lights;
        if(lights.Length==0)return;
        var frame=unchecked((uint)(now/100));
        var first=Sample(frame,0x68bc21ebu)%3!=0;var second=Sample(frame,0x02e5be93u)%3!=0;
        foreach(var entry in lights)
        {
            var effect=entry.Effect;
            if(!effect.ConditionMatches(map,players.Positions) ||
                !PhaseMatches(effect,phase,true,entry.Selector==0?first:second))continue;
            if(effect.Kind==3 && (alternate || Sample(frame,(uint)entry.Identity)%3==0) || effect.Kind==5 && alternate)continue;
            var radius=unchecked((byte)(effect.Size*10));
            if(effect.Kind==2 && alternate)radius=unchecked((byte)(radius-5));
            var strength=effect.Strength;
            if(effect.Kind==4)strength=(int)(strength*(Math.Abs(pulseFrame-4)*.25f));
            var point=camera.Project(effect.X,effect.Y);
            // The native620×300 light field is copied at viewport10,10. Its
            // 310/160 emitter origin therefore resolves to tile center+0,+10.
            var x=width/2.0+(point.X-width/2.0)*scale;
            var y=height/2.0+(point.Y+10-height/2.0)*scale;
            var reach=(Math.Min((int)radius,250)+(alternate?1:0))*scale;
            if(x+reach<0 || x-reach>=width || y+reach/2+7*scale<0 || y-reach/2>=height)continue;
            DesktopAmbientLightField.Apply(field,width,height,point.X,point.Y+10,radius,strength,bright,ambient,alternate,scale);
        }
    }
    private static uint Sample(uint frame,uint identity)
    {
        var value=unchecked(frame*0x9e3779b9u^identity*0x85ebca6bu);return value^(value>>16);
    }
}
