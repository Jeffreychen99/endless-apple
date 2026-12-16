using Endless.Apple.Protocol;
namespace Endless.Apple.World;

/// <summary>One immutable session-thread capture shared by frames, HUD and map overview.</summary>
public sealed record WorldSceneSnapshot(WorldMap Map,int Scene,WorldActor[] Actors,WorldNpc[] Npcs,WorldGroundItem[] Items,
    IReadOnlySet<(int X,int Y)> Doors,CutscenePresentation? Cutscene,WorldSceneEffect[] Effects,WorldPlayerEffect[] PlayerEffects,
    WorldNpcEffect[] NpcEffects,IReadOnlyDictionary<int,int> Resources,IReadOnlyCollection<WorldRangedTrace> Traces,long? NextChangeMilliseconds);

public sealed class WorldSceneSnapshots
{
    private readonly SceneSnapshotCache<WorldActor> actors=new();
    private readonly SceneSnapshotCache<WorldNpc> npcs=new();
    private readonly SceneSnapshotCache<WorldGroundItem> items=new();
    private readonly SceneSnapshotCache<WorldSceneEffect> effects=new();
    private readonly SceneSnapshotCache<WorldPlayerEffect> players=new();
    private readonly SceneSnapshotCache<WorldNpcEffect> npcEffects=new();
    private readonly DictionarySnapshotCache<int,int> resources=new();
    private WorldSceneSnapshot? previous;
    private WorldActor[]? dashSource,dashActors;private WorldActor? dashPlayer;
    public WorldSceneSnapshot Capture(RechargedWorldState state,WorldMap map)
    {
        var a=actors.Capture(state.Actors);
        if(state.PredictedDashPlayer is {} visual)
        {
            if(!ReferenceEquals(dashSource,a) || !ReferenceEquals(dashPlayer,visual))
            {dashSource=a;dashPlayer=visual;dashActors=a.Select(actor=>actor.Id==visual.Id?visual:actor).ToArray();}
            a=dashActors!;
        }
        else {dashSource=dashActors=null;dashPlayer=null;}
        var n=npcs.Capture(state.Npcs);var i=items.Capture(state.GroundItems);
        var e=effects.Capture(state.WorldEffects);var p=players.Capture(state.PlayerEffects);var ne=npcEffects.Capture(state.NpcEffects);
        var r=resources.Capture(state.ResourceAmounts);var t=state.RangedTraces;var d=state.Doors.Snapshot();var c=state.Cutscene;
        var deadline=state.Doors.NextVisualChangeMilliseconds;
        if(state.NextTerrainMarkChangeMilliseconds is {} footprint && (deadline is null || footprint<deadline))deadline=footprint;
        if(previous is {} old && ReferenceEquals(old.Map,map) && old.Scene==state.SceneRevision
            && ReferenceEquals(old.Actors,a) && ReferenceEquals(old.Npcs,n) && ReferenceEquals(old.Items,i) && ReferenceEquals(old.Effects,e)
            && ReferenceEquals(old.PlayerEffects,p) && ReferenceEquals(old.NpcEffects,ne) && ReferenceEquals(old.Resources,r)
            && ReferenceEquals(old.Traces,t) && ReferenceEquals(old.Doors,d) && Equals(old.Cutscene,c) && old.NextChangeMilliseconds==deadline)return old;
        return previous=new(map,state.SceneRevision,a,n,i,d,c,e,p,ne,r,t,deadline);
    }
}
