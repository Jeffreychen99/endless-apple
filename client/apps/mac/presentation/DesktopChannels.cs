#if MACCATALYST
using CoreGraphics;
using Endless.Apple.Protocol;
using Foundation;
using UIKit;

namespace Endless.Apple.iOS;

internal sealed class DesktopChannels(string root, string mapName, WorldChannelDirectory directory,
    Func<WorldChannel, bool> canSwitch, Func<WorldChannel, bool> requestSwitch,
    Func<bool> canCreate, Func<bool> requestCreate, Action close)
    : DesktopBitmapPanel(root, 52, new CGRect(185, 15, 284, 290))
{
    private readonly UITableView table = new()
    {
        Frame = new CGRect(19, 62, 225, 156),
        RowHeight = 26,
        BackgroundColor = UIColor.Clear,
        SeparatorStyle = UITableViewCellSeparatorStyle.None,
    };
    private ChannelRows? source;
    private UILabel? feedback;
    private DesktopConfirmation? review;
    internal WorldChannelDirectory Directory => directory;

    public override void ViewDidLoad()
    {
        base.ViewDidLoad();
        Text(mapName.Length == 0 ? "Channels" : mapName + " Channels", new CGRect(21, 8, 239, 24));
        Text(directory.CurrentId > 0 ? $"Current channel {directory.CurrentId}" : "Channels",
            new CGRect(22, 42, 224, 18));
        source = new ChannelRows(directory, Select);
        table.Source = source;
        Canvas.AddSubview(table);
        if (directory.OffersPrivateChannel)
        {
            var privateChannel = directory.PrivateChannel;
            Button(privateChannel is null ? "Create private channel" : $"Join private channel {privateChannel.Id}",
                new CGRect(19, 217, 225, 20), () =>
                {
                    if (privateChannel is not null) Select(privateChannel);
                    else if (canCreate()) OpenReview("Create private channel",
                        "Create and join a new private channel?", "Create", requestCreate);
                    else ShowUnavailable();
                });
        }
        feedback = Text("", new CGRect(22, 236, 224, 15));
        DismissButton("Close", new CGRect(92, 253, 90, 26), () => { close(); DismissViewController(false, null); });
    }

    internal void Refresh(string? status, long now)
    {
        if (feedback is null) return;
        long seconds = Math.Max(0, (directory.SwitchAfter - now + 999) / 1000);
        string message = status ?? (seconds > 0 ? $"Switching available in {seconds}s" : "");
        if (feedback.Text != message) feedback.Text = message;
    }

    private void Select(WorldChannel row)
    {
        if (review is not null || row.Id == directory.CurrentId || row.Status == 2) return;
        if (!canSwitch(row))
        {
            ShowUnavailable();
            return;
        }
        OpenReview("Switch channel", $"Switch to channel {row.Id}?", "Switch", () => requestSwitch(row));
    }

    private void ShowUnavailable()
    {
        if (feedback is not null) feedback.Text = "Channel switching is unavailable right now.";
    }

    private void OpenReview(string title, string message, string action, Func<bool> request)
    {
        if (review is not null) return;
        review = new DesktopConfirmation(null, title, message, action,
            () =>
            {
                if (!request() && feedback is not null) feedback.Text = "Channel selection expired.";
            },
            () => review = null);
        review.Open(this);
    }

    private sealed class ChannelCell : UITableViewCell
    {
        internal const string Reuse = "world-channel";
        private readonly UILabel title = new()
        {
            Font = EoTypography.Body(13),
            TextColor = UIColor.FromRGB(243, 227, 196),
            AdjustsFontSizeToFitWidth = true,
        };

        internal ChannelCell() : base(UITableViewCellStyle.Default, Reuse)
        {
            BackgroundColor = UIColor.Clear;
            ContentView.AddSubview(title);
            IsAccessibilityElement = true;
        }

        public override void LayoutSubviews()
        {
            base.LayoutSubviews();
            title.Frame = ContentView.Bounds.Inset(4, 0);
        }

        internal void Bind(WorldChannel row, int currentId)
        {
            bool current = row.Id == currentId;
            bool selectable = !current && row.Status != 2 && row.Id is > 0 and < 253;
            string suffix = current ? "  ·  Current" : row.Status == 2 ? "  ·  Unavailable" : "";
            title.Text = $"{row.Kind} channel {row.Id}{suffix}";
            title.TextColor = selectable ? UIColor.FromRGB(243, 227, 196) : UIColor.FromRGB(222, 186, 121);
            SelectionStyle = selectable ? UITableViewCellSelectionStyle.Default : UITableViewCellSelectionStyle.None;
            AccessibilityLabel = title.Text;
            AccessibilityTraits = selectable ? UIAccessibilityTrait.Button : UIAccessibilityTrait.StaticText;
        }
    }

    private sealed class ChannelRows(WorldChannelDirectory directory, Action<WorldChannel> selected) : UITableViewSource
    {
        public override nint RowsInSection(UITableView tableView, nint section) => directory.Rows.Count;

        public override UITableViewCell GetCell(UITableView tableView, NSIndexPath indexPath)
        {
            var cell = tableView.DequeueReusableCell(ChannelCell.Reuse) as ChannelCell ?? new ChannelCell();
            cell.Bind(directory.Rows[indexPath.Row], directory.CurrentId);
            return cell;
        }

        public override void RowSelected(UITableView tableView, NSIndexPath indexPath)
        {
            tableView.DeselectRow(indexPath, false);
            selected(directory.Rows[indexPath.Row]);
        }
    }

#if DEBUG
    internal void VerifyPreview()
    {
        View!.LayoutIfNeeded();
        table.LayoutIfNeeded();
        if (table.VisibleCells.Length is < 1 or > 7)
            throw new InvalidOperationException("Channel directory visible row count is incorrect.");
        using var renderer = new UIGraphicsImageRenderer(View.Bounds.Size);
        using var image = renderer.CreateImage(context => View.Layer.RenderInContext(context.CGContext));
        using var png = image.AsPNG();
        File.WriteAllBytes("/tmp/mac-channel-directory.png", png!.ToArray());
        Select(directory.Rows[0]);
        if (review is not null) throw new InvalidOperationException("The current channel must not open a switch review.");
        Select(directory.Rows[1]);
        if (review is null) throw new InvalidOperationException("An available channel must open a switch review.");
    }
#endif
}

public sealed partial class GameHudView
{
    private DesktopChannels? channelPanel;
    private HudButton? channelShortcut;
    private UIImageView? channelGlyph;
    private UIImage[]? channelIcons;
    private WorldChannelMode displayedChannelMode;

    private void SetupDesktopChannelShortcut(string root)
    {
        var art = new DesktopHudArt(root);
        channelIcons = new UIImage[(int)WorldChannelMode.Housing + 1];
        for (int i=0;i<channelIcons.Length;i++)
        {
            channelIcons[i] = art.CropCurrent(58,335+i*6,44,6,6);
            images.Add(channelIcons[i]);
        }
        channelShortcut = new HudButton
        {
            Frame = new CGRect(2,1,20,20),
            AccessibilityIdentifier = "desktop-channel-status",
            AccessibilityLabel = "Channels",
            AccessibilityValue = "Unknown channel type",
        };
        channelGlyph = new UIImageView(channelIcons[0])
        {
            Frame = new CGRect(4,4,12,12),
            UserInteractionEnabled = false,
        };
        channelGlyph.Layer.MagnificationFilter = CoreAnimation.CALayer.FilterNearest;
        channelShortcut.AddSubview(channelGlyph);
        channelShortcut.TouchUpInside += (_,_) => OpenDesktopChannels();
        bars.AddSubview(channelShortcut);
    }

    private void UpdateChannelShortcut(RechargedWorldState world)
    {
        if (channelShortcut is null || channelGlyph is null || channelIcons is null) return;
        bool enabled = world.Entered && !sceneLocked && !world.HumanVerificationRequired && !world.TransitionPending;
        if (channelShortcut.Enabled != enabled) channelShortcut.Enabled = enabled;
        if (displayedChannelMode == world.ChannelMode) return;
        displayedChannelMode = world.ChannelMode;
        channelGlyph.Image = channelIcons[(int)displayedChannelMode];
        channelShortcut.AccessibilityValue = displayedChannelMode == WorldChannelMode.Unknown
            ? "Unknown channel type" : displayedChannelMode + " channel";
    }

    private string? lastChannelStatus;
    internal Func<bool>? ChannelsRequested { get; set; }

    private void OpenDesktopChannels()
    {
        StopControls();
        if (ChannelsRequested?.Invoke() != true)
            UpdateWorldMessage("Channels are unavailable right now.");
    }

    internal void UpdateChannels(RechargedWorldState world, string mapName)
    {
        UpdateChannelShortcut(world);
        var directory = sceneLocked || world.HumanVerificationRequired ? null : world.Channels;
        if (channelPanel is {} open)
        {
            if (ReferenceEquals(open.Directory, directory))
            {
                open.Refresh(world.ChannelStatus, Environment.TickCount64);
                return;
            }
            channelPanel = null;
            if (open.PresentingViewController is {} owner) owner.DismissViewController(false, open.Dispose);
            else open.Dispose();
        }
        if (lastChannelStatus != world.ChannelStatus)
        {
            lastChannelStatus = world.ChannelStatus;
            if (lastChannelStatus is {} message) UpdateWorldMessage(message);
        }
        if (directory is null || Window?.RootViewController is not {} host || host.PresentedViewController is not null)
            return;
        StopControls();
        var panel = new DesktopChannels(desktopAssetRoot, mapName, directory,
            row => world.CanSwitchChannel(directory, row),
            row => world.SwitchChannel(directory, row), () => world.CanCreatePrivateChannel(directory),
            () => world.CreatePrivateChannel(directory), world.CloseChannels)
        {
            ModalPresentationStyle = UIModalPresentationStyle.OverFullScreen,
            ModalInPresentation = true,
        };
        channelPanel = panel;
        host.PresentViewController(panel, false, null);
    }
}
#endif
