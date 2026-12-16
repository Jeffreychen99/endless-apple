using CoreAnimation;
using Foundation;
using UIKit;
namespace Endless.Apple.iOS;

/// <summary>V-sync-aligned world cadence, separate from input and packet processing.</summary>
internal sealed class WorldDisplayFramePulse:IWorldFramePulse,IDisposable
{
    private readonly CADisplayLink link;
    private readonly NSObject suspended,resumed;
    private bool requested,foreground,disposed;
    public event Action? Tick;
    internal WorldDisplayFramePulse(int framesPerSecond=30)
    {
        foreground=UIApplication.SharedApplication.ApplicationState==UIApplicationState.Active;
        link=CADisplayLink.Create(()=>Tick?.Invoke());
#if MACCATALYST
        link.PreferredFrameRateRange=new CAFrameRateRange{Minimum=framesPerSecond,Maximum=framesPerSecond,Preferred=framesPerSecond};
#else
        link.PreferredFramesPerSecond=framesPerSecond;
#endif
        link.Paused=true;
        link.AddToRunLoop(NSRunLoop.Main,NSRunLoopMode.Common);
        suspended=UIApplication.Notifications.ObserveWillResignActive((_,_)=>{foreground=false;Update();});
        resumed=UIApplication.Notifications.ObserveDidBecomeActive((_,_)=>{foreground=true;Update();});
    }
    public bool Active {set{requested=value;Update();}}
    private void Update(){if(!disposed)link.Paused=!requested || !foreground;}
    public void Dispose()
    {
        if(disposed)return;disposed=true;link.Invalidate();link.Dispose();suspended.Dispose();resumed.Dispose();Tick=null;
    }
}
