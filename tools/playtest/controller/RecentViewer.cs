namespace Endless.Apple.Playtest;

/// <summary>Monotonic viewer lease; observing never owns or changes the game session.</summary>
public sealed class RecentViewer(long timeoutMilliseconds=5000)
{
    private const long ViewportWindowMilliseconds=1500;
    private readonly object viewportLock=new();
    private long until,windowStart=-ViewportWindowMilliseconds*2;
    private (int Width,int Height) current,previous;
    private (int Width,int Height) viewport=(800,600);

    public void RequestViewport(long now,int width,int height)
    {
        lock(viewportLock)
        {
            var elapsed=now-windowStart;
            if(elapsed>=ViewportWindowMilliseconds)
            {
                // Keep one recent window so several viewers can share a single render.
                previous=elapsed<ViewportWindowMilliseconds*2?current:default;
                current=default;
                windowStart=now;
            }
            current=(Math.Max(current.Width,width),Math.Max(current.Height,height));
            viewport=(Math.Max(current.Width,previous.Width),Math.Max(current.Height,previous.Height));
        }
        Touch(now);
    }

    public (int Width,int Height) Viewport
    {
        get {lock(viewportLock)return viewport;}
    }

    public void Touch(long now)=>Interlocked.Exchange(ref until,checked(now+timeoutMilliseconds));
    public bool Active(long now)=>now<Interlocked.Read(ref until);
}
