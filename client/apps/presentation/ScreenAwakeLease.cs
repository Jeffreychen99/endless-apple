using UIKit;
namespace Endless.Apple.iOS;

/// <summary>Temporarily prevents auto-lock while the foreground gameplay/diagnostic owner exists.</summary>
internal sealed class ScreenAwakeLease:IDisposable
{
    private readonly bool previous=UIApplication.SharedApplication.IdleTimerDisabled;
    private bool disposed;
    internal ScreenAwakeLease()=>UIApplication.SharedApplication.IdleTimerDisabled=true;
    public void Dispose(){if(disposed)return;disposed=true;UIApplication.SharedApplication.IdleTimerDisabled=previous;}
}
