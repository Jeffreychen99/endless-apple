namespace Endless.Apple.World;

/// <summary>Copy a session-thread collection only when its immutable record identities change.</summary>
public sealed class SceneSnapshotCache<T> where T:class
{
    private T[] snapshot=[];
    public T[] Capture(IReadOnlyCollection<T> values)
    {
        if(values.Count==snapshot.Length)
        {
            var i=0;var same=true;
            foreach(var value in values)if(!ReferenceEquals(value,snapshot[i++])){same=false;break;}
            if(same)return snapshot;
        }
        return snapshot=values.ToArray();
    }
}
