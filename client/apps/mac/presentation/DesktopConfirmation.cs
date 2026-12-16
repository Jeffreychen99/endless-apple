#if MACCATALYST
using CoreGraphics;
using Endless.Apple.World;
using UIKit;

namespace Endless.Apple.iOS;

internal sealed class DesktopConfirmation(DialogCatalog? labels,string heading,string body,
    string? acceptTitle,Action accepted,Action closed,Action? declined=null,string? cancelTitle=null):DesktopServiceForm(labels)
{
    private bool closing;
    protected override CGSize? MaximumFormSize=>new CGSize(430,290);
    internal void Open(UIViewController host)
    {
        ModalPresentationStyle=UIModalPresentationStyle.OverFullScreen;ModalInPresentation=true;
        host.PresentViewController(this,true,null);
    }
    protected override void Draw()
    {
        View!.BackgroundColor=UIColor.Black.ColorWithAlpha(.45f);
        Label(heading,true);Label(body);
        if(acceptTitle is not null)Button(acceptTitle,()=>Close(true));
        DismissButton(cancelTitle??(acceptTitle is null?"OK":"Cancel"),()=>Close(false,true));
    }
    internal void Close(bool accept=false,bool userChoice=false)
    {
        if(closing)return;closing=true;
        if(PresentingViewController is not null)DismissViewController(false,null);
        closed();if(accept)accepted();else if(userChoice)declined?.Invoke();
    }
}
#endif
