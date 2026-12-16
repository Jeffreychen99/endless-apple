namespace Endless.Apple.iOS;

/// <summary>Single-owner dirty latch. Coalesces presentation, never state changes or commands.</summary>
internal sealed class DisplayRefreshQueue(Action refresh):IDisposable
{
    private bool pending,disposed;
    internal long Requests {get;private set;}
    internal long Refreshes {get;private set;}
    internal bool Pending=>pending && !disposed;
    internal void Request(){if(disposed)return;Requests++;pending=true;}
    internal void Flush()
    {
        if(!Pending)return;
        // Clear before calling out: a refresh can request another display opportunity.
        pending=false;Refreshes++;refresh();
    }
    public void Dispose(){disposed=true;pending=false;}
}
