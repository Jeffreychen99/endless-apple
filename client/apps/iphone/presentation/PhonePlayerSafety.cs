#if !MACCATALYST
using CoreGraphics;
using Endless.Apple.Protocol;
using UIKit;

namespace Endless.Apple.iOS;

internal sealed class PhonePlayerSafety(RechargedWorldState world) : PhoneServiceForm(null)
{
    protected override CGSize? MaximumFormSize => new CGSize(380, 530);

    private UITextField name = null!, reason = null!;
    private UIButton ignore = null!, report = null!;
    private UILabel list = null!, status = null!;
    private string? localStatus;
    private bool requestedEdit;

    protected override void Draw()
    {
        View!.BackgroundColor = UIColor.Black.ColorWithAlpha(.35f);
        Label("Player safety", true);
        name = Input("Character name");
        name.AutocapitalizationType = UITextAutocapitalizationType.None;
        list = Label("");
        ignore = Button("Ignore player", ChangeIgnore);
        reason = Input("Reason for report", "Reason for report (up to 48 characters)");
        report = Button("Send report", SendReport);
        status = Label("");
        DismissButton("Close", () => DismissViewController(false, null));
        name.EditingChanged += (_, _) => { localStatus = null; Refresh(); };
        reason.EditingChanged += (_, _) => Refresh();
        Refresh();
    }

    private string PlayerName => name.Text?.Trim() ?? "";
    private WorldPlayerReport Draft => new(PlayerName, reason.Text?.Trim() ?? "");

    private void ChangeIgnore()
    {
        var target = PlayerName;
        if (world.SocialDirectory.Ignored is null) return;
        var add = !world.SocialDirectory.Ignores(target);
        requestedEdit = world.RequestSocialEdit(SocialListKind.Ignored, target, add);
        localStatus = requestedEdit ? null : "Could not update the ignore list. Check the name and try again.";
        Refresh();
    }

    private void SendReport()
    {
        if (!world.RequestPlayerReport(Draft))
        {
            localStatus = "Could not queue the report. Check the name and reason.";
            Refresh();
            return;
        }
        reason.Text = "";
        reason.ResignFirstResponder();
        localStatus = "Report queued. Watch chat for the send status.";
        Refresh();
    }

    internal void Refresh()
    {
        if (name is null) return;
        var ignored = world.SocialDirectory.Ignored;
        var target = PlayerName;
        var validTarget = RechargedSocialDirectory.ValidName(target) &&
            !string.Equals(target, world.Player?.Name, StringComparison.OrdinalIgnoreCase);
        var ignoreTitle = world.SocialDirectory.Ignores(target) ? "Unignore player" : "Ignore player";
        if (ignore.Title(UIControlState.Normal) != ignoreTitle) ignore.SetTitle(ignoreTitle, UIControlState.Normal);
        ignore.Enabled = validTarget && ignored is not null && !world.SocialEditPending;
        report.Enabled = validTarget && Draft.Valid;
        var ignoredText = ignored is null ? "Ignore list unavailable." :
            ignored.Count == 0 ? "No ignored players." : "Ignoring " + string.Join(", ", ignored);
        var feedback = localStatus ?? (requestedEdit ? world.SocialStatus : null) ?? "";
        if (list.Text != ignoredText || status.Text != feedback)
        {
            list.Text = ignoredText;
            status.Text = feedback;
            View?.SetNeedsLayout();
        }
    }
}
#endif
