using Foundation;
using UIKit;

namespace Endless.Apple.iOS;

[Register("SceneDelegate")]
public sealed class SceneDelegate : UIWindowSceneDelegate
{
    public override UIWindow? Window { get; set; }
    private ConnectionViewController? controller;

    public override void WillConnect(UIScene scene, UISceneSession session, UISceneConnectionOptions connectionOptions)
    {
        if (scene is not UIWindowScene windowScene) return;
#if MACCATALYST
        if (windowScene.SizeRestrictions is {} limits)
            limits.MinimumSize = new CoreGraphics.CGSize(800, 600);
        windowScene.Title = "Endless Online";
#endif
        // This single-window app retains its session for the process lifetime.
        controller = ((AppDelegate)UIApplication.SharedApplication.Delegate).SessionController;
        Window = new UIWindow(windowScene)
        {
            RootViewController = controller
        };
        Window.MakeKeyAndVisible();
    }

    // Keep the socket and single reader; suspend only input and presentation.
    public override void WillResignActive(UIScene scene) => controller?.SuspendPresentation();
    public override void DidEnterBackground(UIScene scene) => controller?.SuspendPresentation();
    public override void DidBecomeActive(UIScene scene) => controller?.ResumePresentation();

    public override void DidDisconnect(UIScene scene)
    {
        controller?.SuspendPresentation();
        if(Window is not null)Window.RootViewController=null;
        Window?.Dispose();
        Window = null;
        controller = null;
    }
}
