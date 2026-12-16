namespace Endless.Apple.World;

/// <summary>Worker-owned grouping; equal newly captured snapshots need no regrouping.</summary>
internal sealed class CachedEffectGroups<T>(Func<T,int> owner) where T:notnull
{
    private readonly List<T> previous=[];
    private ILookup<int,T>? groups;
    internal int Rebuilds {get;private set;}
    public ILookup<int,T>? Update(IReadOnlyCollection<T>? values)
    {
        if(values is null || values.Count==0){previous.Clear();groups=null;return null;}
        if(values.Count==previous.Count && values.SequenceEqual(previous))return groups;
        previous.Clear();previous.AddRange(values);groups=previous.ToLookup(owner);Rebuilds++;return groups;
    }
}
