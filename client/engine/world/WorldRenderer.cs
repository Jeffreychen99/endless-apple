using Endless.Apple.Protocol;
namespace Endless.Apple.World;

/// <summary>Shared rendering facade; worker-owned composition lives behind these stable entry points.</summary>
public static class WorldRenderer
{
    public static (WorldMap Map, Raster Image) LoadPreview(RechargedWelcome welcome, string assetRoot)
    {
        var map = WorldMapCache.Load(assetRoot,welcome.MapId,welcome.MapRevisionLow,
            welcome.MapRevisionHigh,welcome.MapFileSize);
        return (map,Render(map,assetRoot));
    }

    public static Raster Render(WorldMap map, string assetRoot, IReadOnlyCollection<WorldActor>? actors = null, WorldCamera? camera = null, WorldArtwork? artwork = null, IReadOnlyCollection<WorldNpc>? npcs = null, int animationFrame = 0, WorldMotion? motion = null, double seconds = 0, IReadOnlyCollection<WorldGroundItem>? groundItems = null, IReadOnlySet<(int X,int Y)>? openDoors = null, WorldPicking? picking = null, CutscenePresentation? cutscene = null,double scale=1,ICollection<WorldSpeechPlacement>? speechPlacements=null,IReadOnlyCollection<WorldSceneEffect>? effects=null,IReadOnlyCollection<WorldPlayerEffect>? playerEffects=null,IReadOnlyCollection<WorldNpcEffect>? npcEffects=null,Raster? target=null,WorldRenderMetrics? metrics=null,IReadOnlyDictionary<int,int>? resourceAmounts=null,IReadOnlyCollection<WorldRangedTrace>? rangedTraces=null,IReadOnlySet<int>? questNpcDefinitions=null,long? presentationMilliseconds=null,WorldEntityDrawRange? entityRange=null,IReadOnlyList<WorldGroundDevice>? groundDevices=null,int? localPlayerId=null,ICollection<WorldSoundCue>? ambientSounds=null,IReadOnlyList<WorldArenaBoundary>? arenaBoundaries=null,bool showMapShadows=true,int viewerAdministrativeRank=0)
        =>SceneCompositor.Render(map,assetRoot,actors,camera,artwork,npcs,animationFrame,motion,seconds,groundItems,openDoors,picking,cutscene,scale,renderFeedback:true,speechPlacements:speechPlacements,effects:effects,playerEffects:playerEffects,npcEffects:npcEffects,target:target,metrics:metrics,resourceAmounts:resourceAmounts,rangedTraces:rangedTraces,questNpcDefinitions:questNpcDefinitions,presentationMilliseconds:presentationMilliseconds,entityRange:entityRange,groundDevices:groundDevices,localPlayerId:localPlayerId,ambientSounds:ambientSounds,arenaBoundaries:arenaBoundaries,showMapShadows:showMapShadows,viewerAdministrativeRank:viewerAdministrativeRank);

    /// <summary>Bounded whole-map scene with gameplay's actor poses, scenery order and sprite placement.</summary>
    public static (Raster Image,double Scale) RenderOverview(WorldMap map,string assetRoot,
        IReadOnlyCollection<WorldActor>? actors=null,IReadOnlyCollection<WorldNpc>? npcs=null,
        WorldArtwork? artwork=null,WorldMotion? motion=null,double seconds=0,int animationFrame=0,IReadOnlyDictionary<int,int>? resourceAmounts=null,IReadOnlyCollection<WorldRangedTrace>? rangedTraces=null,IReadOnlySet<int>? questNpcDefinitions=null,long? presentationMilliseconds=null)
    {
        const int width=2048,height=1536;
        var scale=Math.Min(1,Math.Min((width-32.0)/((map.Width+map.Height)*32+64),(height-32.0)/((map.Width+map.Height)*16+320)));
        var camera=new WorldCamera((map.Width-1)/2.0,(map.Height-1)/2.0,width,height);
        return (SceneCompositor.Render(map,assetRoot,actors,camera,artwork,npcs,animationFrame,motion,seconds,scale:scale,renderFeedback:false,resourceAmounts:resourceAmounts,rangedTraces:rangedTraces,questNpcDefinitions:questNpcDefinitions,presentationMilliseconds:presentationMilliseconds),scale);
    }

    public static int WallFrameCount(int width)=>PreparedScenery.WallFrameCount(width);
    public static Raster RenderTerrain(WorldMap map,EgfArchive terrain,WorldCamera? camera=null,int animationFrame=0)
        =>TerrainRenderer.Render(map,terrain,camera,animationFrame,1);
    public static Raster Portrait(WorldActor actor,WorldArtwork artwork,CharacterPose pose=CharacterPose.Standing,int frame=0)
        =>CharacterPortrait.Render(actor,artwork,pose,frame);
    // Each hair preview has a back and front sprite. Some styles put all
    // their visible pixels in the front sprite.
    public static Raster? HairSample(WorldArtwork art,int gender,int style,int color)
    {
        int id=CharacterSpriteRules.HairGraphic(style,color);
        if(id==0)return null;
        var archive=art.Archive(gender==1?12:13);
        var back=archive.OptionalBitmap(id);var front=archive.OptionalBitmap(id+1);
        int width=Math.Max(back?.Width??0,front?.Width??0),height=Math.Max(back?.Height??0,front?.Height??0);
        if(width==0 || height==0)return null;
        var pixels=new byte[width*height*4];
        int left=width,right=0,top=height,bottom=0;
        void Layer(Raster? layer)
        {
            if(layer is null)return;
            for(int y=0;y<layer.Height;y++)
            for(int x=0;x<layer.Width;x++)
            {
                int source=(y*layer.Width+x)*4;
                if(layer.Rgba[source+3]==0)continue;
                layer.Rgba.AsSpan(source,4).CopyTo(pixels.AsSpan((y*width+x)*4,4));
                left=Math.Min(left,x);right=Math.Max(right,x+1);top=Math.Min(top,y);bottom=Math.Max(bottom,y+1);
            }
        }
        Layer(back);Layer(front);
        if(right<=left)return null;
        int sampleWidth=right-left,sampleHeight=bottom-top;
        var sample=new byte[sampleWidth*sampleHeight*4];
        for(int y=0;y<sampleHeight;y++)
            pixels.AsSpan(((y+top)*width+left)*4,sampleWidth*4).CopyTo(sample.AsSpan(y*sampleWidth*4));
        return new(sampleWidth,sampleHeight,sample);
    }

    public static byte[] Png(Raster raster)=>RasterPng.Encode(raster);
}
