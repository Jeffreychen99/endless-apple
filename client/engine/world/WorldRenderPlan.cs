using System.Runtime.CompilerServices;
namespace Endless.Apple.World;

/// <summary>Immutable map work shared across frames; weak keys release discarded geometry.</summary>
internal sealed class WorldRenderPlan
{
    // State-only record copies retain these immutable geometry collections.
    // Key both: resource records can add scenery absent from the layer arrays.
    private static readonly ConditionalWeakTable<IReadOnlyList<MapTile>[],ConditionalWeakTable<IReadOnlyList<MapResource>,WorldRenderPlan>> plans=new();
    public static WorldRenderPlan For(WorldMap map)
    {
        var resourcePlans=plans.GetValue(map.Layers,static _=>new());
        if(resourcePlans.TryGetValue(map.Resources,out var plan))return plan;
        return CreatePlan(resourcePlans,map);
    }
    private static WorldRenderPlan CreatePlan(ConditionalWeakTable<IReadOnlyList<MapResource>,WorldRenderPlan> plans,WorldMap map)
        =>plans.GetValue(map.Resources,_=>new(map));
    public (int Layer,MapTile Tile)[] Scenery {get;}
    private (int Layer,MapTile Tile)[]? desktopScenery;
    internal (int Layer,MapTile Tile)[] OrderedScenery(bool desktop)
    {
        if(!desktop)return Scenery;
        if(desktopScenery is {} cached)return cached;
        var ordered=Scenery.ToArray();Array.Sort(ordered,DesktopSceneOrder.CompareScenery);
        return desktopScenery=ordered;
    }
    public Dictionary<(int,int),int> Elevations {get;}
    public Dictionary<(int,int),int> Terrain {get;}
    private WorldRenderPlan(WorldMap map)
    {
        var entries=Enumerable.Range(1,13).SelectMany(l=>map.Layers[l].Select(t=>(Layer:l,Tile:t))).ToList();
        var present=entries.Select(e=>(e.Layer,e.Tile.X,e.Tile.Y)).ToHashSet();
        foreach(var resource in map.Resources)
            foreach(var (layer,graphic) in new[]{(1,resource.ActiveShadowGraphic),(2,resource.ActiveOverlayGraphic),(4,resource.ActiveObjectGraphic)})
                if(graphic>0 && present.Add((layer,resource.X,resource.Y)))entries.Add((layer,new(resource.X,resource.Y,0)));
        Scenery=entries
            .OrderBy(e=>e.Layer is 1 or 2?0:e.Layer is 11 or 12 or 13?2:1)
            .ThenBy(e=>e.Tile.X+e.Tile.Y).ThenBy(e=>e.Tile.X).ThenBy(e=>e.Layer).ToArray();
        Elevations=map.Layers[3].ToDictionary(t=>(t.X,t.Y),t=>t.Height);
        Terrain=map.Layers[0].ToDictionary(t=>(t.X,t.Y),t=>t.Graphic);
    }
}
