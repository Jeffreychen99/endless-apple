#if MACCATALYST
using Endless.Apple.Protocol;
using UIKit;

namespace Endless.Apple.iOS;

public sealed partial class ConnectionViewController
{
    private DesktopStartMenu? desktopStart;
    private UIView? desktopLoginActions;
    private UIButton? desktopMenuBack;
    private bool offeredRememberedSignIn;

    private void AttachDesktopStart()
    {
        if(desktopStart is not null)return;
        var profile=ServerProfile.Official;
        desktopStart=new DesktopStartMenu(ClientBundle.WorldAssets,$"{profile.Version} - {profile.Host}",DesktopStartSelected)
            {Frame=View!.Bounds,AutoresizingMask=UIViewAutoresizing.FlexibleWidth|UIViewAutoresizing.FlexibleHeight};
        View.AddSubview(desktopStart);
        if(screenStack is not null)screenStack.AccessibilityElementsHidden=true;
    }
    private void DesktopStartSelected(DesktopStartAction action)
    {
        if(desktopStart is null || desktopStart.Hidden || PresentedViewController is not null || cancellation is not null)return;
        switch(action)
        {
            case DesktopStartAction.Account:
                ShowDesktopEntry(account:true);break;
            case DesktopStartAction.Play:
                ShowDesktopEntry(account:false);
                if(!offeredRememberedSignIn)
                {
                    offeredRememberedSignIn=true;
                    if(RememberedAccount.Read() is {} saved)
                    {
                        SetRemember(true);username.Text=saved.Username;password.Text=saved.Password;
                        TestSignIn(this,EventArgs.Empty);
                    }
                }
                break;
            case DesktopStartAction.Credits:
                ShowDesktopCredits();break;
            case DesktopStartAction.Exit:
                if(View?.Window?.WindowScene?.Session is {} scene)
                    UIApplication.SharedApplication.RequestSceneSessionDestruction(scene,null,null);
                break;
        }
    }
    private void ShowDesktopCredits()
    {
        if(PresentedViewController is not null)return;
        var panel=new DesktopCredits(()=>desktopStart?.SetNeedsLayout())
            {ModalPresentationStyle=UIModalPresentationStyle.OverFullScreen,ModalInPresentation=true};
        PresentViewController(panel,false,null);
    }
    private void ShowDesktopEntry(bool account)
    {
        desktopStart!.Hidden=true;
        screenStack!.AccessibilityElementsHidden=false;
        username.Hidden=password.Hidden=desktopLoginActions!.Hidden=account;
        createAccount.Hidden=recoveryButton.Hidden=!account;
        credits.Hidden=true;
        status.Hidden=detail.Hidden=true;
        if(!account)username.BecomeFirstResponder();
    }
    private void ReturnToDesktopStart()
    {
        if(cancellation is not null || desktopStart is null)return;
        View?.EndEditing(true);password.Text=string.Empty;
        screenStack!.AccessibilityElementsHidden=true;
        desktopStart.Hidden=false;
        View!.BringSubviewToFront(desktopStart);
    }
#if DEBUG
    private async void VerifyDesktopStart()
    {
        AttachDesktopStart();
        offeredRememberedSignIn=true; // Offline fixture: never read the keychain.
        var menu=desktopStart!;
        await Task.Delay(180);CaptureDesktopStart("menu",View!);
        menu.Activate(DesktopStartAction.Credits);await Task.Delay(180);
        if(PresentedViewController is not DesktopCredits panel)throw new InvalidOperationException("Credits did not open locally.");
        CaptureDesktopStart("credits",panel.View!);
        var dismissed=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        DismissViewController(false,()=>dismissed.TrySetResult());
        await dismissed.Task.WaitAsync(TimeSpan.FromSeconds(3));
        await Task.Yield();
        menu.Activate(DesktopStartAction.Account);
        if(!menu.Hidden || !username.Hidden || createAccount.Hidden || recoveryButton.Hidden)throw new InvalidOperationException("Account navigation failed.");
        await Task.Delay(100);CaptureDesktopStart("account",View!);
        ReturnToDesktopStart();menu.Activate(DesktopStartAction.Play);
        if(!menu.Hidden || username.Hidden || !createAccount.Hidden || cancellation is not null)throw new InvalidOperationException("Play navigation failed.");
        View!.EndEditing(true);CaptureDesktopStart("play",View!);
        Console.WriteLine("PASS: desktop start navigation and local credits, with no credentials or socket.");
    }
    private static void CaptureDesktopStart(string name,UIView view)
    {
        view.LayoutIfNeeded();
        using var renderer=new UIGraphicsImageRenderer(view.Bounds.Size);
        using var image=renderer.CreateImage(ctx=>view.Layer.RenderInContext(ctx.CGContext));
        using var png=image.AsPNG();File.WriteAllBytes($"/tmp/mac-desktop-start-{name}.png",png!.ToArray());
    }
#endif
}
#endif
