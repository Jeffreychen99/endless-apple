namespace Endless.Apple.Protocol;

/// <summary>Bounded fairness between continuously ready network, input and deadline work.</summary>
internal static class SessionTaskSelection
{
    public static int CompletedIndex(Task[] tasks,ref int next)
    {
        for(var offset=0;offset<tasks.Length;offset++)
        {
            var index=(next+offset)%tasks.Length;
            if(!tasks[index].IsCompleted)continue;
            next=(index+1)%tasks.Length;
            return index;
        }
        throw new InvalidOperationException("No session work is ready.");
    }
}
