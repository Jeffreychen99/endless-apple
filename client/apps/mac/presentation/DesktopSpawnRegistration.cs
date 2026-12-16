#if MACCATALYST
using CoreGraphics;
using Endless.Apple.Protocol;
using Endless.Apple.World;
using Foundation;
using UIKit;

namespace Endless.Apple.iOS;

internal sealed class DesktopSpawnRegistration(string root,DialogCatalog? labels,WorldSpawnRegistration offer,
    Func<bool> canRegister,Func<bool> register,Action closed):DesktopBitmapPanel(root,60,new CGRect(185,53,272,202))
{
    protected override UIImage Background()=>new DesktopHudArt(AssetRoot).CropCurrent(60,0,0,272,202);
    internal WorldSpawnRegistration Offer=>offer;
    // Windows decrements 20 discovery counts every 20 ticks of its 5 ms timer.
    private static readonly TimeSpan DiscoveryDuration = TimeSpan.FromSeconds(2);
    private NSTimer? discoveryTimer;
    private UILabel? discoveryLabel;
    private UIButton? registerButton;
    private DesktopConfirmation? review;
    private string Label(int id,string fallback)=>labels?.Label(id)??fallback;

    public override void ViewDidLoad()
    {
        base.ViewDidLoad();
        Text(Label(635,"Wayfarer point ") + offer.Name,new CGRect(21,14,231,24));
        UILabel[] details;
        if(offer.IsCurrent)
        {
            var current = Text(Label(642,"This is your respawn location"),new CGRect(32,91,208,25));
            current.TextAlignment = UITextAlignment.Center;
            details = [current];
        }
        else
        {
            var type = Text(Label(637,"Type")+": "+(offer.Kind switch
                {0=>Label(639,"home"),1=>Label(640,"respawn"),2=>Label(641,"inn"),_=>"—"}),new CGRect(38,68,194,23));
            var fee = Text(Label(638,"Registration")+": "+(offer.Fee==0?Label(643,"free"):$"{offer.Fee:N0} Eons"),new CGRect(38,98,194,23));
            details = [type, fee];
            registerButton=Button("Register",new CGRect(138,157,92,30),Review);
        }
        if(offer.NewlyDiscovered)
        {
            foreach(var detail in details) detail.Hidden = true;
            var label = Text(Label(644,"New waypoint discovered."),new CGRect(21,91,231,25));
            label.TextAlignment = UITextAlignment.Center;
            discoveryLabel = label;
            discoveryTimer = NSTimer.CreateScheduledTimer(DiscoveryDuration, _ =>
            {
                label.Hidden = true;
                foreach(var detail in details) detail.Hidden = false;
            });
        }
        DismissButton("Close",new CGRect(offer.IsCurrent?90:40,157,92,30),()=>{closed();DismissViewController(false,null);});
        Refresh();
    }
    internal void Refresh()
    {
        if(registerButton is not null)registerButton.Enabled=canRegister();
    }
    private void Review()
    {
        if(!canRegister() || PresentedViewController is not null)return;
        string question=Label(633,"Are you sure to make ")+offer.Name+Label(634," your new respawn location?");
        if(offer.Fee>0)question+=$"\nCost: {offer.Fee:N0} Eons.";
        review=new DesktopConfirmation(labels,Label(632,"Register Spawnpoint"),question,"Register",
            ()=>{register();Refresh();},()=>review=null);
        review.Open(this);
    }
    internal void CloseReview()=>review?.Close();

    protected override void Dispose(bool disposing)
    {
        if(disposing)
        {
            discoveryTimer?.Invalidate();
            discoveryTimer?.Dispose();
        }
        base.Dispose(disposing);
    }

#if DEBUG
    internal void VerifyPreview(bool verifyReview)
    {
        if(verifyReview)Review();
        var screen=verifyReview?review?.View:View;
        if(screen is null)throw new InvalidOperationException("Missing spawnpoint preview.");
        screen.LayoutIfNeeded();
        using var renderer=new UIGraphicsImageRenderer(screen.Bounds.Size);
        using var image=renderer.CreateImage(context=>screen.Layer.RenderInContext(context.CGContext));
        using var png=image.AsPNG();
        string name = verifyReview ? "review" : discoveryLabel is { Hidden: false } ? "discovery" : "card";
        File.WriteAllBytes($"/tmp/mac-spawn-{name}.png",png!.ToArray());
    }
#endif
}

public sealed partial class GameHudView
{
    private DesktopSpawnRegistration? desktopSpawnRegistration;
    private string? lastSpawnNotice;

    internal void UpdateSpawnRegistration(RechargedWorldState world)
    {
        if(lastSpawnNotice!=world.SpawnRegistrationNotice)
        {
            lastSpawnNotice=world.SpawnRegistrationNotice;
            if(lastSpawnNotice is {} notice)UpdateWorldMessage(notice);
        }
        var offer=sceneLocked || world.HumanVerificationRequired?null:world.SpawnRegistration;
        if(desktopSpawnRegistration is {} open)
        {
            if(ReferenceEquals(offer,open.Offer)){open.Refresh();return;}
            desktopSpawnRegistration=null;open.CloseReview();
            if(open.PresentingViewController is not null)open.DismissViewController(false,open.Dispose);
            else open.Dispose();
        }
        if(offer is null || world.SpawnRegistrationPending ||
            Window?.RootViewController is not {} host || host.PresentedViewController is not null)return;
        StopControls();
        var panel=new DesktopSpawnRegistration(desktopAssetRoot,dialogs,offer,
            ()=>!world.SpawnRegistrationPending && world.CanRegisterSpawn(offer),
            ()=>world.RegisterSpawn(offer),world.CloseSpawnRegistration)
            {ModalPresentationStyle=UIModalPresentationStyle.OverFullScreen,ModalInPresentation=true};
        desktopSpawnRegistration=panel;host.PresentViewController(panel,false,null);
    }
}
#endif
