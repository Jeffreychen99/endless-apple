#if MACCATALYST
using CoreGraphics;
using Endless.Apple.Protocol;
using Foundation;
using UIKit;
namespace Endless.Apple.iOS;

internal sealed class DesktopEventSchedule(string root,IReadOnlyList<ScheduledEvent> events,Action close)
    :DesktopBitmapPanel(root,52,new CGRect(49,15,284,290))
{
    private const int RowHeight=40;
    private readonly UITableView list=new(){Frame=new CGRect(17,44,229,197),RowHeight=RowHeight,
        BackgroundColor=UIColor.Clear,SeparatorStyle=UITableViewCellSeparatorStyle.None};
    private ScheduleRows? source;
    internal IReadOnlyList<ScheduledEvent> Events=>events;
    public override void ViewDidLoad()
    {
        base.ViewDidLoad();
        Text("Upcoming Events",new CGRect(21,8,239,24));
        source=new ScheduleRows(events,Details);list.Source=source;Canvas.AddSubview(list);
        DismissButton("Close",new CGRect(92,253,90,26),()=>{close();DismissViewController(false,null);});
    }
    private void Details(ScheduledEvent entry)
    {
        if(PresentedViewController is not null)return;
        var lines=new List<string>();
        if(entry.Kind==1)lines.Add("Location: "+(ClientAssets.For(AssetRoot).MapName(entry.Map)??$"Map {entry.Map}"));
        lines.Add("Starts in "+ScheduledEvent.Time(entry.StartsIn));
        if(entry.Detail>0)lines.Add(entry.Kind==3?"Runs for "+ScheduledEvent.Time(entry.Detail):$"Possible: {entry.Detail:N0}");
        if(entry.Reshuffles)lines.Add("Reshuffled every hour.");
        new DesktopConfirmation(null,entry.Name,string.Join("\n",lines),null,()=>{},()=>{},cancelTitle:"Close").Open(this);
    }
    private sealed class ScheduleCell:UITableViewCell
    {
        private readonly UILabel caption=new(){Font=EoTypography.Body(13),Lines=1,LineBreakMode=UILineBreakMode.TailTruncation,
            TextColor=UIColor.FromRGB(243,227,196)};
        private readonly UILabel countdown=new(){Font=EoTypography.Body(12),TextColor=UIColor.FromRGB(222,186,121)};
        internal ScheduleCell():base(UITableViewCellStyle.Default,"scheduled-event")
        {
            BackgroundColor=UIColor.Clear;
            ContentView.AddSubviews(caption,countdown);
            IsAccessibilityElement=true;AccessibilityTraits=UIAccessibilityTrait.Button;
        }
        public override void LayoutSubviews()
        {
            base.LayoutSubviews();var width=Math.Max(0,ContentView.Bounds.Width-8);
            caption.Frame=new CGRect(4,2,width,19);countdown.Frame=new CGRect(4,21,width,17);
        }
        internal void Bind(ScheduledEvent entry)
        {
            caption.Text=entry.Name;countdown.Text=ScheduledEvent.Time(entry.StartsIn);
            AccessibilityLabel=caption.Text+", starts in "+countdown.Text;
        }
    }
    private sealed class ScheduleRows(IReadOnlyList<ScheduledEvent> entries,Action<ScheduledEvent> open):UITableViewSource
    {
        public override nint RowsInSection(UITableView tableView,nint section)=>entries.Count;
        public override UITableViewCell GetCell(UITableView tableView,NSIndexPath indexPath)
        {
            var cell=tableView.DequeueReusableCell("scheduled-event") as ScheduleCell??new ScheduleCell();
            cell.Bind(entries[indexPath.Row]);return cell;
        }
        public override void RowSelected(UITableView tableView,NSIndexPath indexPath)
        {
            tableView.DeselectRow(indexPath,false);open(entries[indexPath.Row]);
        }
    }
#if DEBUG
    internal void VerifyPreview()
    {
        View!.LayoutIfNeeded();list.LayoutIfNeeded();
        if(list.VisibleCells.Length is <1 or >7)throw new InvalidOperationException("Schedule visible row count is incorrect.");
        Capture("schedule-native");
        list.ScrollToRow(NSIndexPath.FromRowSection(events.Count-1,0),UITableViewScrollPosition.Bottom,false);
        list.LayoutIfNeeded();
        if(list.VisibleCells.Length>7)throw new InvalidOperationException("Schedule allocated offscreen rows.");
        Capture("schedule-native-bottom");
        void Capture(string name)
        {
            using var renderer=new UIGraphicsImageRenderer(View.Bounds.Size);
            using var image=renderer.CreateImage(context=>View.Layer.RenderInContext(context.CGContext));
            using var png=image.AsPNG();File.WriteAllBytes($"/tmp/mac-{name}.png",png!.ToArray());
        }
    }
#endif
}
public sealed partial class GameHudView
{
    private DesktopEventSchedule? eventSchedule;
    internal void UpdateEventSchedule(RechargedWorldState world)
    {
        var entries=sceneLocked || world.HumanVerificationRequired?null:world.UpcomingEvents;
        if(eventSchedule is {} old)
        {
            if(ReferenceEquals(old.Events,entries))return;
            eventSchedule=null;old.DismissViewController(false,old.Dispose);
        }
        if(entries is null || Window?.RootViewController is not {} host || host.PresentedViewController is not null)return;
        eventSchedule=new(desktopAssetRoot,entries,world.CloseUpcomingEvents){ModalPresentationStyle=UIModalPresentationStyle.OverFullScreen,ModalInPresentation=true};
        StopControls();host.PresentViewController(eventSchedule,false,null);
    }
}
#endif
