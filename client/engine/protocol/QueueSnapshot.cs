namespace Endless.Apple.Protocol;

/// <summary>Consume queued presentation events once, preserving order and the empty fast path.</summary>
internal static class QueueSnapshot
{
    public static T[] Drain<T>(Queue<T> queue)
    {
        if(queue.Count==0)return [];
        var result=queue.ToArray();queue.Clear();return result;
    }
}
