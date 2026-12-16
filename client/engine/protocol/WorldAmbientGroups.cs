using System.Collections.Frozen;

namespace Endless.Apple.Protocol;

/// <summary>Map-local scene-script switches for condition5 ambient emitters.</summary>
public sealed class WorldAmbientGroups
{
    public IReadOnlySet<int> Enabled {get;private set;}=FrozenSet<int>.Empty;
    public void Set(int id,bool enabled)
    {
        // Map records store one byte; script operands are wider. Unmatched IDs
        // must not create unbounded state or alias a valid map group.
        if(id is <0 or >255 || Enabled.Contains(id)==enabled)return;
        var next=new HashSet<int>(Enabled);
        if(enabled)next.Add(id);else next.Remove(id);
        Enabled=next.ToFrozenSet();
    }
    public void Clear()=>Enabled=FrozenSet<int>.Empty;
}
