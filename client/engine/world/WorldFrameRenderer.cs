using Endless.Apple.Protocol;

namespace Endless.Apple.World;

/// <summary>Immutable session-thread inputs for one render; no live state or UIKit crosses workers.</summary>
public sealed record WorldFrameInput(WorldMap Map,int SceneRevision,long ViewRevision,int Width,int Height,double Scale,
    WorldActor[] Actors,WorldNpc[] Npcs,WorldGroundItem[] Items,IReadOnlySet<(int X,int Y)> Doors,
    CutscenePresentation? Cutscene,IReadOnlyCollection<WorldSceneEffect> Effects,IReadOnlyCollection<WorldPlayerEffect> PlayerEffects,
    IReadOnlyCollection<WorldNpcEffect> NpcEffects,int? PlayerId,bool MovementHeld,(int X,int Y)? Destination,
    (double X,double Y)? Inspection,WorldView? MapView,bool MapFollowsPlayer,int AnimationFrame)
{
    public WorldEntityCoverage? EntityCoverage {get;init;}
    public long? AnimationClockMilliseconds {get;init;}
    public long? PresentationMilliseconds {get;init;}
    public WorldSpellHighlight? SpellHighlight {get;init;}
    public double? SpellTargetViewportY {get;init;}
    public long? SnapshotDeadlineMilliseconds {get;init;}
    public long PipelineTimingId {get;init;}
    public long MovementLatencyId {get;init;}
    public long AttackLatencyId {get;init;}
    public bool LocalPrediction {get;init;}
    public long? LocalStepStartedMilliseconds {get;init;}
    public (int X,int Y)? MovementVia {get;init;}
    public int? MovementDirection {get;init;}
    public int MovementCorrectionRevision {get;init;}
    public IReadOnlyList<WorldGroundDevice>? GroundDevices {get;init;}
    public IReadOnlyList<WorldArenaBoundary>? ArenaBoundaries {get;init;}
    public IReadOnlyCollection<WorldRangedTrace>? RangedTraces {get;init;}
    public int ViewerAdministrativeRank {get;init;}
    public long NpcImpactUntil {get;init;}
    public bool ShowMapShadows {get;init;}=true;
    public IReadOnlySet<int>? QuestNpcDefinitions {get;init;}
    public IReadOnlyDictionary<int,int>? Resources {get;init;}
}

public sealed record WorldFrameOutput(WorldCamera Camera,IReadOnlyList<WorldSpeechPlacement> Speech,double RenderMilliseconds,long AllocatedBytes)
{
    public bool DistantEntitiesMayBeHidden {get;init;}
    public int AnimationIntervalMilliseconds {get;init;}=250;
    public WorldRenderTimings? Timings {get;init;}
    public ScenePosition? PlayerPosition {get;init;}
    public ScenePosition? SpellTargetPosition {get;init;}
    public IReadOnlyList<WorldSoundCue> AmbientSounds {get;init;}=Array.Empty<WorldSoundCue>();
}

/// <summary>One worker owns artwork, interpolation and scratch storage for a session.</summary>
public sealed class WorldFrameRenderer(string root,WorldArtwork artwork)
{
    public bool DesktopLifeEffects=>artwork.DesktopLifeEffects;
    public bool CastAnimating(long now)=>artwork.CastClock.Animating(now);
    private WorldMotion motion=new();
    private List<WorldSoundCue>? ambientSounds;
    private WorldRenderMetrics? metrics;
    private int? scene;
    private int localCorrection;
    private readonly List<WorldSpeechPlacement> speech=[];
    private IReadOnlyList<WorldSpeechPlacement> publishedSpeech=Array.Empty<WorldSpeechPlacement>();
    private readonly List<(bool Npc,int Id,int X,int Y)> motionEntities=[];
    private IReadOnlyList<WorldSpeechPlacement> PublishSpeech()
    {
        var same=speech.Count==publishedSpeech.Count;
        for(var i=0;same && i<speech.Count;i++)same=speech[i]==publishedSpeech[i];
        if(!same)publishedSpeech=speech.Count==0?Array.Empty<WorldSpeechPlacement>():Array.AsReadOnly(speech.ToArray());
        return publishedSpeech;
    }
    private readonly PresentedActors presented=new();
    public WorldFrameOutput Render(WorldFrameInput input,Raster target,WorldPicking picking,double seconds,bool measureStages=false)
    {
        try
        {
        var started=System.Diagnostics.Stopwatch.GetTimestamp();var allocated=GC.GetAllocatedBytesForCurrentThread();
        if(scene!=input.SceneRevision){scene=input.SceneRevision;motion=new();}
        if(localCorrection!=input.MovementCorrectionRevision)
        {localCorrection=input.MovementCorrectionRevision;if(input.PlayerId is {} corrected)motion.ResetPlayer(corrected);}
        motion.SetLocalIntent(input.PlayerId,input.MovementHeld,seconds);
        WorldActor? player = null;
        if (input.PlayerId is int id)
            foreach (var actor in input.Actors)
                if (actor.Id == id) { player = actor; break; }

        IReadOnlyList<WorldActor> movementActors=input.Actors;
        if(input.LocalPrediction && input.Destination is {} predicted)
        {
            presented.Set(input.Actors,input.PlayerId,predicted,input.MovementDirection??player?.Direction);
            movementActors=presented;
        }
        motionEntities.Clear();
        for(var i=0;i<movementActors.Count;i++)
        {
            var actor=movementActors[i];
            if(actor.PositionRevision!=0)motion.ApplyPositionCorrection(actor);
            motionEntities.Add((false,actor.Id,actor.X,actor.Y));
        }
        var motionNpcs=input.Cutscene is null?input.Npcs:WorldCutscene.PresentNpcs(input.Npcs,input.Cutscene);
        foreach(var npc in motionNpcs)motionEntities.Add((true,npc.Id,npc.X,npc.Y));
        var presentationNow=input.PresentationMilliseconds??Environment.TickCount64;
        var localStarted=input.LocalPrediction && input.LocalStepStartedMilliseconds is {} sentAt
            ?seconds-(presentationNow-sentAt)/1000.0:(double?)null;
        motion.PrepareDashes(movementActors,seconds,presentationNow);
        motion.Update(motionEntities,seconds,input.LocalPrediction?null:input.Destination,input.MovementVia,input.LocalPrediction,localStarted);
        motion.PresentDashes(movementActors,seconds,presentationNow);
        var position=player is null?new ScenePosition((input.Map.Width-1)/2.0,(input.Map.Height-1)/2.0):motion.Position(false,player.Id,seconds);
        ScenePosition? targetPosition=null;
        if(input.SpellHighlight is {} highlight)
        {
            if (highlight.Npc)
            {
                foreach (var npc in input.Npcs)
                    if (npc.Id == highlight.Id && npc.DefinitionId == highlight.DefinitionId && npc.DiedMilliseconds is null)
                    {
                        targetPosition=motion.Position(true,highlight.Id,seconds);
                        break;
                    }
            }
            else
            {
                for (int i=0;i<movementActors.Count;i++)
                {
                    var actor=movementActors[i];
                    if (actor.Id != highlight.Id || actor.Name != highlight.Name || actor.Dead ||
                        artwork.DesktopLifeEffects && !actor.VisibleTo(input.PlayerId,input.ViewerAdministrativeRank))continue;
                    targetPosition=motion.Position(false,highlight.Id,seconds);
                    break;
                }
            }
        }
        var center=input.Inspection??(position.X,position.Y);
        var camera=new WorldCamera(center.Item1,center.Item2,input.Width,input.Height);
        if(input.MapView is null && input.SpellTargetViewportY is {} focusY && targetPosition is {} focused)
            camera=WorldTargetFraming.Frame(camera,focused,input.Scale,focusY);
        if(input.MapView is {} overview && !input.MapFollowsPlayer)
            camera=new WorldCamera(overview.Camera.X,overview.Camera.Y,input.Width,input.Height);
        if(presentationNow<input.NpcImpactUntil && input.MapView is null)
            camera=new WorldCamera(camera.X-5/32.0,camera.Y-5/32.0,camera.Width,camera.Height);
        // Presentation destination controls depth/elevation; authoritative snapshots are unchanged.
        IReadOnlyList<WorldActor> actors=movementActors;
        if(!input.LocalPrediction && input.Destination is {} destination)
        {presented.Set(input.Actors,input.PlayerId,destination);actors=presented;}
        speech.Clear();
        var setup=measureStages?System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds:0;
        var collector=measureStages?(metrics??=new()):null;
        WorldEntityDrawRange? range=input.Cutscene is null && player is not null && input.EntityCoverage is not null
            ?new(position.X,position.Y,WorldEntityDrawRange.DefaultRadius):null;
        var sounds=artwork.DesktopEnvironmentEffects?(ambientSounds??=new()):null;sounds?.Clear();
        WorldRenderer.Render(input.Map,root,actors,camera,artwork,input.Npcs,input.AnimationFrame,motion,seconds,input.Items,
            input.Doors,picking,input.Cutscene,scale:input.Scale,speechPlacements:speech,effects:input.Effects,
            playerEffects:input.PlayerEffects,npcEffects:input.NpcEffects,target:target,metrics:collector,resourceAmounts:input.Resources,rangedTraces:input.RangedTraces,questNpcDefinitions:input.QuestNpcDefinitions,presentationMilliseconds:input.PresentationMilliseconds,entityRange:range,groundDevices:input.GroundDevices,localPlayerId:input.PlayerId,ambientSounds:sounds,arenaBoundaries:input.ArenaBoundaries,showMapShadows:input.ShowMapShadows,viewerAdministrativeRank:input.ViewerAdministrativeRank);
        var distant=range?.ExtendsBeyond(camera,input.Scale)==true;
        var animationInterval=artwork.AnimationInterval(input.Map);
        return new(camera,PublishSpeech(),System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds,GC.GetAllocatedBytesForCurrentThread()-allocated)
        {AmbientSounds=sounds is {Count:>0}?Array.AsReadOnly(sounds.ToArray()):Array.Empty<WorldSoundCue>(),DistantEntitiesMayBeHidden=distant,PlayerPosition=player is null?null:position,SpellTargetPosition=targetPosition,Timings=collector is null?null:collector.Timings with {FrameSetupMilliseconds=setup},AnimationIntervalMilliseconds=animationInterval};
        }
        finally{presented.Clear();}
    }
}
