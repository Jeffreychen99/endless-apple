using CoreAnimation;
using Foundation;
using UIKit;
namespace Endless.Apple.iOS;

/// <summary>Main-thread, session-owned display opportunity for durable panels. Idle links stay paused.</summary>
internal sealed class WorldDisplayRefresh:IDisposable
{
    private readonly DisplayRefreshQueue queue;
    private readonly CADisplayLink display;
    private readonly NSObject suspended,resumed;
    private bool active=true,disposed;
    internal WorldDisplayRefresh(Action refresh)
    {
        queue=new(refresh);
        display=CADisplayLink.Create(Flush);display.Paused=true;
        display.AddToRunLoop(NSRunLoop.Main,NSRunLoopMode.Common);
        suspended=UIApplication.Notifications.ObserveWillResignActive((_,_)=>SetActive(false));
        resumed=UIApplication.Notifications.ObserveDidBecomeActive((_,_)=>SetActive(true));
        active=UIApplication.SharedApplication.ApplicationState==UIApplicationState.Active;
    }
    internal void Request(){if(disposed)return;queue.Request();display.Paused=!active;}
    private void SetActive(bool value){active=value;display.Paused=!active || !queue.Pending;}
    private void Flush(){if(!active || disposed)return;queue.Flush();display.Paused=!queue.Pending;}
    public void Dispose()
    {
        if(disposed)return;disposed=true;queue.Dispose();display.Invalidate();display.Dispose();
        suspended.Dispose();resumed.Dispose();
    }
}
