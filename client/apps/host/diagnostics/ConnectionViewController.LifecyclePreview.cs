#if DEBUG
using Endless.Apple.Protocol;
using Endless.Apple.Testing;
using UIKit;

namespace Endless.Apple.iOS;

public sealed partial class ConnectionViewController
{
    // Actual session reader/keepalive loop, with a synthetic in-memory peer.
    // This fixture never opens a socket, reads saved accounts, or authenticates.
    private async Task RunLifecyclePreviewAsync()
    {
        using var lifetime=new CancellationTokenSource();cancellation=lifetime;
        using var peer=new OfflineSessionPeer();
        var state=new RechargedWorldState(42);
        var session=OfflineSessionFixture.Session(RechargedWireVersion.Legacy0457);
        var identity=Guid.NewGuid().ToString("N")[..8];
        var label=new UILabel{Frame=new CoreGraphics.CGRect(20,90,350,42),Font=UIFont.SystemFontOfSize(12)!,Lines=2,
            TextColor=UIColor.White,BackgroundColor=UIColor.Black,AccessibilityIdentifier="lifecycle-session"};
        hud!.AddSubview(label);
        // Original fixture used raw coordinate byte5, which encodes coordinate4.
        peer.Send(OfflineSessionFixture.PlayerPacket(4,4));
        peer.Send(OfflineSessionFixture.EntryPacket());
        stopWorldIntent=()=>{state.CancelMovementIntent();state.Harvest.Cancel();};
        void Describe()
        {
            var text=$"Session {identity} · {(state.Entered?"connected":"entering")} · grants {backgroundSessionGrants} · expired {backgroundSessionExpirations} · replies {peer.Replies}";
            if(sceneActive && label.Text!=text)label.Text=text;
        }
        var pulses=Pulse();
        try
        {
            await state.RunAsync(peer,session,new RechargedWelcome(1,1,1,2,100){SessionId=42},_=>Describe(),lifetime.Token,tick:_=>Describe());
        }
        catch(OperationCanceledException) when(lifetime.IsCancellationRequested){}
        finally
        {
            lifetime.Cancel();await pulses;
            EndBackgroundSessionAllowance();stopWorldIntent=null;cancellation=null;
            hud?.RemoveFromSuperview();hud?.Dispose();hud=null;
            status.Hidden=detail.Hidden=false;status.Text="Disconnected";
            detail.Text="Offline session ended by Leave world.";
        }
        async Task Pulse()
        {
            try
            {
                using var timer=new PeriodicTimer(TimeSpan.FromSeconds(1));
                while(await timer.WaitForNextTickAsync(lifetime.Token))
                    if(state.Entered)peer.Send([21,1,6,113,254,254,254,4],20);
            }
            catch(OperationCanceledException) when(lifetime.IsCancellationRequested){}
        }
    }


}
#endif
