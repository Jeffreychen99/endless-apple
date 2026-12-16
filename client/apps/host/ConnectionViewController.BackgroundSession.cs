using UIKit;
#if DEBUG
using Foundation;
#endif
namespace Endless.Apple.iOS;

public sealed partial class ConnectionViewController
{
    private nint backgroundSessionTask=UIApplication.BackgroundTaskInvalid;
    private bool backgroundSessionAllowanceRequested;
    private int backgroundSessionGeneration;
#if DEBUG
    private int backgroundSessionGrants,backgroundSessionExpirations;
#endif
    // Called on the UI thread, before presentation/audio suspension. One finite
    // allowance per inactive period; expiration never disconnects or renews it.
    private void BeginBackgroundSessionAllowance()
    {
        if(cancellation is null || cancellation.IsCancellationRequested || backgroundSessionAllowanceRequested)return;
        backgroundSessionAllowanceRequested=true;
        var generation=++backgroundSessionGeneration;
        backgroundSessionTask=UIApplication.SharedApplication.BeginBackgroundTask("Preserve game connection",()=>ExpireBackgroundSessionAllowance(generation));
#if DEBUG
        if(backgroundSessionTask!=UIApplication.BackgroundTaskInvalid)backgroundSessionGrants++;
        if(NSProcessInfo.ProcessInfo.Arguments.Contains("--background-expiry-preview"))
            NSTimer.CreateScheduledTimer(TimeSpan.FromSeconds(1),_=>ExpireBackgroundSessionAllowance(generation));
#endif
    }
    private void ExpireBackgroundSessionAllowance(int generation)
    {
        if(generation!=backgroundSessionGeneration || backgroundSessionTask==UIApplication.BackgroundTaskInvalid)return;
#if DEBUG
        backgroundSessionExpirations++;
#endif
        // iOS may suspend the process now. Keep the session/socket owned by its
        // existing lifetime; only a real connection failure or logout ends it.
        EndBackgroundSessionAllowance();
    }
    private void EndBackgroundSessionAllowance()
    {
        var task=backgroundSessionTask;
        backgroundSessionTask=UIApplication.BackgroundTaskInvalid;
        backgroundSessionGeneration++;
        if(task!=UIApplication.BackgroundTaskInvalid)UIApplication.SharedApplication.EndBackgroundTask(task);
    }
}
