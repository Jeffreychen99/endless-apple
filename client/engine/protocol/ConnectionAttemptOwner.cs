namespace Endless.Apple.Protocol;

/// <summary>Host-context single-owner connection lifetime. Cancellation does not release ownership until cleanup completes.</summary>
public sealed class ConnectionAttemptOwner
{
    public CancellationTokenSource? Current {get;private set;}
    public void Attach(CancellationTokenSource source)
    {
        ArgumentNullException.ThrowIfNull(source);
        if(Current is not null && !ReferenceEquals(Current,source))throw new InvalidOperationException("A connection attempt is still active.");
        Current=source;
    }
    public void Complete(CancellationTokenSource source)
    {if(ReferenceEquals(Current,source))Current=null;}
    public void Cancel()=>Current?.Cancel();
}
