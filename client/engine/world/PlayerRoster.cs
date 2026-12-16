using Endless.Apple.Protocol;

namespace Endless.Apple.World;

public readonly record struct PlayerRosterEntry(int Id,string Name);

/// <summary>Latest actors for selection, with a stable name-ordered list until membership/names change.</summary>
public sealed class PlayerRoster
{
    private readonly Dictionary<int,WorldActor> actors=[];
    private readonly HashSet<int> present=[];
    private readonly List<int> removed=[];
    public IReadOnlyList<PlayerRosterEntry> Ordered {get;private set;}=[];
    public bool TryGet(int id,out WorldActor? actor)=>actors.TryGetValue(id,out actor);

    public bool Update(IEnumerable<WorldActor> snapshot,int? ownId)
    {
        var changed=false;present.Clear();
        foreach(var actor in snapshot)
        {
            if(actor.Id==ownId)continue;
            present.Add(actor.Id);
            if(!actors.TryGetValue(actor.Id,out var previous) || previous.Name!=actor.Name)changed=true;
            actors[actor.Id]=actor;
        }
        removed.Clear();foreach(var id in actors.Keys)if(!present.Contains(id))removed.Add(id);
        foreach(var id in removed){actors.Remove(id);changed=true;}
        if(changed)Ordered=Array.AsReadOnly(actors.Values.OrderBy(a=>a.Name,StringComparer.OrdinalIgnoreCase).ThenBy(a=>a.Id)
            .Select(a=>new PlayerRosterEntry(a.Id,a.Name)).ToArray());
        return changed;
    }
}
