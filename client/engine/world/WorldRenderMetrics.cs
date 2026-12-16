using System.Diagnostics;

namespace Endless.Apple.World;

/// <summary>CPU elapsed stages, not GPU completion, display latency or process memory.</summary>
public readonly record struct WorldRenderTimings(double FrameSetupMilliseconds,double SceneSetupMilliseconds,
    double TerrainMilliseconds,double ScenePreparationMilliseconds,double WorldMilliseconds,
    double FeedbackMilliseconds,double LightingMilliseconds);

/// <summary>Optional worker-owned collector. Reused per frame; absent on the normal rendering path.</summary>
public sealed class WorldRenderMetrics
{
    public int SceneEntities {get;internal set;}
    public int CulledEntities {get;internal set;}
    private long checkpoint;
    public WorldRenderTimings Timings {get;private set;}
    internal void Begin(){SceneEntities=CulledEntities=0;Timings=default;checkpoint=Stopwatch.GetTimestamp();}
    internal void Mark(WorldRenderStage stage)
    {
        var now=Stopwatch.GetTimestamp();var milliseconds=Stopwatch.GetElapsedTime(checkpoint,now).TotalMilliseconds;
        checkpoint=now;
        Timings=stage switch
        {
            WorldRenderStage.SceneSetup=>Timings with {SceneSetupMilliseconds=milliseconds},
            WorldRenderStage.Terrain=>Timings with {TerrainMilliseconds=milliseconds},
            WorldRenderStage.ScenePreparation=>Timings with {ScenePreparationMilliseconds=milliseconds},
            WorldRenderStage.World=>Timings with {WorldMilliseconds=milliseconds},
            WorldRenderStage.Feedback=>Timings with {FeedbackMilliseconds=milliseconds},
            _=>Timings with {LightingMilliseconds=milliseconds}
        };
    }
}

internal enum WorldRenderStage { SceneSetup,Terrain,ScenePreparation,World,Feedback,Lighting }
