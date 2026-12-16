using System.Collections.ObjectModel;
namespace Endless.Apple.World;

/// <summary>Immutable worker input, copied only when a session-owned dictionary changes.</summary>
public sealed class DictionarySnapshotCache<TKey,TValue> where TKey:notnull
{
    private IReadOnlyDictionary<TKey,TValue> snapshot=new ReadOnlyDictionary<TKey,TValue>(new Dictionary<TKey,TValue>());
    public IReadOnlyDictionary<TKey,TValue> Capture(IReadOnlyDictionary<TKey,TValue> source)
    {
        if(source.Count==snapshot.Count)
        {
            var unchanged=true;
            foreach(var pair in source)
                if(!snapshot.TryGetValue(pair.Key,out var value) || !EqualityComparer<TValue>.Default.Equals(pair.Value,value)){unchanged=false;break;}
            if(unchanged)return snapshot;
        }
        return snapshot=new ReadOnlyDictionary<TKey,TValue>(source.ToDictionary(p=>p.Key,p=>p.Value));
    }
}
