#if MACCATALYST
using CoreGraphics;
using Endless.Apple.Protocol;
using UIKit;

namespace Endless.Apple.iOS;

internal sealed class DesktopEntryNews(WorldEntryNews news, Action dismissed) : DesktopServiceForm(null)
{
    internal WorldEntryNews News => news;
    protected override CGSize? MaximumFormSize => new CGSize(460, 260);

    protected override void Draw()
    {
        Label("Server news", heading: true);
        foreach (string entry in news.Entries) Label(entry);
        DismissButton("Continue", () =>
        {
            dismissed();
            DismissViewController(false, null);
        });
    }
}

public sealed partial class GameHudView
{
    private DesktopEntryNews? entryNewsPanel;

    internal void UpdateEntryNews(RechargedWorldState world)
    {
        var news = world.Entered && !sceneLocked && !world.HumanVerificationRequired ? world.EntryNews : null;
        if (entryNewsPanel is {} old)
        {
            if (ReferenceEquals(old.News, news)) return;
            entryNewsPanel = null;
            if (old.PresentingViewController is {} owner) owner.DismissViewController(false, old.Dispose);
            else old.Dispose();
        }
        if (news is null || Window?.RootViewController is not {} host || host.PresentedViewController is not null)
            return;

        StopControls();
        var panel = new DesktopEntryNews(news, () => world.DismissEntryNews(news))
        {
            ModalPresentationStyle = UIModalPresentationStyle.OverFullScreen,
            ModalInPresentation = true,
        };
        entryNewsPanel = panel;
        host.PresentViewController(panel, false, null);
    }
}
#endif
