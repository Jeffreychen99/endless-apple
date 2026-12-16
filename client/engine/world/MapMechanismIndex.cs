using System.Runtime.CompilerServices;
using Endless.Apple.Protocol;
namespace Endless.Apple.World;

/// <summary>Map-definition lookup shared by state-only map copies; never owns live state.</summary>
internal sealed class MapMechanismIndex
{
    private static readonly ConditionalWeakTable<IReadOnlyList<MapMechanism>,MapMechanismIndex> cache=new();
    internal static MapMechanismIndex For(IReadOnlyList<MapMechanism> definitions)=>cache.GetValue(definitions,static source=>new(source));
    private readonly Dictionary<(int X,int Y),MapMechanism> tiles=[];
    private readonly Dictionary<int,List<MapMechanism>> ids=[];
    private MapMechanismIndex(IReadOnlyList<MapMechanism> definitions)
    {
        foreach(var definition in definitions)
        {
            if(!tiles.TryAdd((definition.X,definition.Y),definition))continue;
            if(!ids.TryGetValue(definition.Id,out var group))ids[definition.Id]=group=[];
            group.Add(definition);
        }
    }
    internal MapMechanism? At(int x,int y)=>tiles.TryGetValue((x,y),out var value)?value:null;
    internal IReadOnlyList<MapMechanism> WithId(int id)=>ids.TryGetValue(id,out var values)?values:Array.Empty<MapMechanism>();
    internal int StandingLift(int x,int y,IReadOnlyDictionary<int,MapMechanismState> states)
    {
        // Current6f31b0 (characters) and410392 (ground items): raw state,
        // independent of the ambient condition's inversion bit.
        if(At(x,y) is not {} mechanism || (mechanism.Behavior&7)==0)return 0;
        return states.GetValueOrDefault(mechanism.Id).Active?3:5;
    }
}
