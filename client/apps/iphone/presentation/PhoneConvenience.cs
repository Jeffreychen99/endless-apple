using CoreGraphics;
using Endless.Apple.Protocol;
using Endless.Apple.World;
using UIKit;
using Foundation;
namespace Endless.Apple.iOS;

internal sealed class PhoneLoadouts(RechargedWorldState world):PhoneServiceForm(null)
{
    protected override CGSize? MaximumFormSize=>new CGSize(360,350);
    private UILabel? status;
    private readonly List<UIButton> choices=[];
    private bool requested;
    private string? submittedStatus;
    protected override void Draw()
    {
        View!.BackgroundColor=UIColor.Black.ColorWithAlpha(.35f);
        Label("Equipment loadouts",true);
        Label("Switch between your two server-managed equipment sets.");
        status=Label("");
        for(int i=0;i<2;i++)
        {
            var mode=i;
            choices.Add(Button($"Equip loadout {i+1}",()=>
            {
                if(PresentedViewController is not null)return;
                new PhoneConfirmation(null,"Switch equipment",$"Equip loadout {mode+1}?","Equip",()=>
                {
                    if(!world.RequestLoadout(mode)){status!.Text="Finish the current action, then reopen your Paperdoll and try again.";return;}
                    requested=true;submittedStatus=world.LoadoutStatus;Refresh();
                },()=>{}).Open(this);
            }));
        }
        DismissButton("Close",()=>DismissViewController(false,null));Refresh();
    }
    internal void Refresh()
    {
        if(status is null)return;
        if(requested && world.LoadoutStatus!=submittedStatus)requested=false;
        var known=world.Player is {} player && world.Paperdoll?.PlayerId==player.Id && world.Equipment is not null;
        var text=world.LoadoutStatus??(known?$"Current: loadout {world.Equipment!.Mode+1}":"Loading your equipment…");
        if(status.Text!=text)status.Text=text;
        for(int i=0;i<choices.Count;i++)choices[i].Enabled=known && !requested && !world.EquipmentPending && world.Equipment!.Mode!=i;
    }
}

internal sealed class PhoneWaypoints(RechargedWorldState world,string root):PhoneServiceForm(null)
{
    protected override CGSize? MaximumFormSize=>new CGSize(380,500);
    private (WaypointDirectory?,string?,bool,int)? shown;
#if DEBUG
    private WaypointDirectory? previewDirectory;
    internal void PreviewDirectory(WaypointDirectory value){previewDirectory=value;Draw();}
    private WaypointDirectory? Directory=>previewDirectory??world.Waypoints;
#else
    private WaypointDirectory? Directory=>world.Waypoints;
#endif
    private string Name(Waypoint row)=>ClientAssets.For(root).MapName(row.Map)??$"Map {row.Map}";
    protected override void Draw()
    {
        View!.BackgroundColor=UIColor.Black.ColorWithAlpha(.35f);
        Clear();Label("Fast travel",true);Label(world.WaypointStatus??$"Waystones: {world.Waystones:N0}");
        if(Directory is {} directory)
        {
            if(directory.Rows.Count==0)Label("No waypoints available.");
            foreach(var row in directory.Rows.OrderBy(Name,StringComparer.OrdinalIgnoreCase))
            {
                var action=row.Unlocked?"Travel":"Unlock";
                var button=DataButton($"{Name(row)} · {action} · {row.Cost}",()=>Review(row));
                button.Enabled=!world.WaypointPending && row.Cost<=world.Waystones;
            }
        }
        DismissButton("Close",()=>{world.CloseWaypoints();DismissViewController(false,null);});View!.SetNeedsLayout();
    }
    private void Review(Waypoint row)
    {
        if(PresentedViewController is not null)return;
        var action=row.Unlocked?"Travel":"Unlock";
        new PhoneConfirmation(null,$"{action}: {Name(row)}",$"Spend {row.Cost} waystones? You own {world.Waystones:N0}.",action,()=>
        {
            if(!world.ChooseWaypoint(row))new PhoneConfirmation(null,"Fast travel unavailable","The location, cost or character state changed. Close this list and try again.",null,()=>{},()=>{}).Open(this);
            Refresh();
        },()=>{}).Open(this);
    }
    internal void Refresh()
    {
        var value=(world.Waypoints,world.WaypointStatus,world.WaypointPending,world.Waystones);
        if(shown==value)return;shown=value;if(IsViewLoaded)Draw();
    }
}

internal sealed class PhoneEventSchedule(string root,IReadOnlyList<ScheduledEvent>? events,Action close):PhoneServiceForm(null)
{
    protected override CGSize? MaximumFormSize=>new CGSize(380,500);
    private ScheduleRows? rows;
    private UITableView? list;
    internal IReadOnlyList<ScheduledEvent>? Events=>events;
    protected override void Draw()
    {
        View!.BackgroundColor=UIColor.Black.ColorWithAlpha(.35f);
        Label("Event schedule",true);
        if(events is null)Label("No schedule has been received from the server this visit. Server event announcements will appear here.");
        else if(events.Count==0)Label("The server lists no upcoming events.");
        else
        {
            Label("Times are relative to the server announcement.");
            list=new UITableView{RowHeight=56,BackgroundColor=UIColor.FromRGB(49,38,22),SeparatorColor=UIColor.FromRGB(91,64,28)};
            rows=new ScheduleRows(events,Details);list.Source=rows;
            list.HeightAnchor.ConstraintEqualTo(Math.Min(336,events.Count*56)).Active=true;
            content.AddArrangedSubview(list);
        }
        DismissButton("Close",()=>{close();DismissViewController(false,null);});
    }
    private void Details(ScheduledEvent entry)
    {
        if(PresentedViewController is not null)return;
        var lines=new List<string>{"Starts in "+ScheduledEvent.Time(entry.StartsIn)+" (when received)."};
        if(entry.Kind==1)lines.Add("Location: "+(ClientAssets.For(root).MapName(entry.Map)??$"Map {entry.Map}"));
        if(entry.Detail>0)lines.Add(entry.Kind==3?"Duration: "+ScheduledEvent.Time(entry.Detail):$"Possible: {entry.Detail:N0}");
        if(entry.Reshuffles)lines.Add("Reshuffled every hour.");
        new PhoneConfirmation(null,entry.Name,string.Join("\n",lines),null,()=>{},()=>{}).Open(this);
    }
    private sealed class ScheduleCell:UITableViewCell
    {
        private readonly UILabel name=new(){Font=EoTypography.Body(15),TextColor=UIColor.FromRGB(241,220,175)};
        private readonly UILabel time=new(){Font=EoTypography.Body(13),TextColor=UIColor.FromRGB(222,186,121)};
        internal ScheduleCell():base(UITableViewCellStyle.Default,"event")
        {BackgroundColor=UIColor.Clear;SelectedBackgroundView=new UIView{BackgroundColor=UIColor.FromRGB(83,60,30)};ContentView.AddSubviews(name,time);IsAccessibilityElement=true;AccessibilityTraits=UIAccessibilityTrait.Button;}
        internal void Bind(ScheduledEvent value)
        {name.Text=value.Name;time.Text=ScheduledEvent.Time(value.StartsIn);AccessibilityLabel=value.Name+", starts in "+time.Text;}
        public override void LayoutSubviews()
        {base.LayoutSubviews();name.Frame=new CGRect(8,5,Math.Max(1,ContentView.Bounds.Width-16),24);time.Frame=new CGRect(8,29,Math.Max(1,ContentView.Bounds.Width-16),22);}
    }
    private sealed class ScheduleRows(IReadOnlyList<ScheduledEvent> entries,Action<ScheduledEvent> open):UITableViewSource
    {
        public override nint RowsInSection(UITableView table,nint section)=>entries.Count;
        public override UITableViewCell GetCell(UITableView table,NSIndexPath index)
        {
            var cell=table.DequeueReusableCell("event") as ScheduleCell??new ScheduleCell();
            cell.Bind(entries[index.Row]);return cell;
        }
        public override void RowSelected(UITableView table,NSIndexPath index){table.DeselectRow(index,false);open(entries[index.Row]);}
    }
    protected override void Dispose(bool disposing)
    {if(disposing){if(list is not null)list.Source=null;rows?.Dispose();list?.Dispose();}base.Dispose(disposing);}
}

// The offline Mac diagnostic reuses the forms, not phone HUD coordination.
#if !MACCATALYST
public sealed partial class GameHudView
{
    private string desktopAssetRoot=>ClientBundle.WorldAssets;
    private RechargedWorldState? phoneCoreWorld;
    private PhoneLoadouts? phoneLoadouts;
    private PhonePlayerSafety? phonePlayerSafety;
    private PhoneWaypoints? phoneWaypoints;
    private PhoneEventSchedule? phoneSchedule;
    private IReadOnlyList<ScheduledEvent>? lastPhoneEvents;
    private int phoneCoreScene=-1;
    private readonly string?[] phoneServiceNotices=new string?[4];
    internal void BindPhoneCore(RechargedWorldState world)
    {
        phoneCoreWorld=world;world.SkillStatusLookup=id=>skills.Catalog.Find(id)?.Status;
        world.EventLabel=id=>dialogs?.Label(id);
        // Tapping a HUD control inside the world must not also walk/pan/zoom.
        foreach(var gesture in World.GestureRecognizers??[])
            gesture.ShouldReceiveTouch=(_,touch)=>
            {
                for(var view=touch.View;view is not null && view!=World;view=view.Superview)
                    if(view is UIControl)return false;
                return true;
            };
    }
    private bool CanPresentPhoneService=>!sceneLocked && phoneCoreWorld?.HumanVerificationRequired!=true &&
        Window?.RootViewController is {PresentedViewController:null};
    private bool PresentPhoneService(UIViewController panel)
    {
        if(!CanPresentPhoneService || Window?.RootViewController is not {} host)return false;
        PrepareModal();CancelItemChoices();
        panel.ModalPresentationStyle=panel is PhoneLoadouts or PhoneWaypoints or PhoneEventSchedule or PhonePlayerSafety?UIModalPresentationStyle.OverFullScreen:UIModalPresentationStyle.FormSheet;panel.ModalInPresentation=true;
        host.PresentViewController(panel,true,null);return true;
    }
    private void OpenPhonePlayerSafety()
    {
        if (phoneCoreWorld is not {} world || !CanPresentPhoneService) return;
        var panel = new PhonePlayerSafety(world);
        if (PresentPhoneService(panel))
        {
            phonePlayerSafety = panel;
            world.SetSocialPanel(true);
        }
        else panel.Dispose();
    }
    private void OpenPhoneLoadouts()
    {
        if(phoneCoreWorld is not {} world || world.Player is not {} player)return;
        world.RequestPaperdoll(player.Id);
        var panel=new PhoneLoadouts(world);if(PresentPhoneService(panel))phoneLoadouts=panel;else panel.Dispose();
    }
    private void OpenPhoneWaypoints()
    {
        PrepareModal();CancelItemChoices();
        if(phoneCoreWorld?.OpenWaypoints()!=true)UpdateWorldMessage("Fast travel is unavailable until the current action finishes.");
    }
    private void OpenPhoneEvents()
    {
        var panel=new PhoneEventSchedule(desktopAssetRoot,lastPhoneEvents,()=>phoneCoreWorld?.CloseUpcomingEvents());
        if(PresentPhoneService(panel))phoneSchedule=panel;else panel.Dispose();
    }
    internal void UpdatePhoneCore(RechargedWorldState world,WorldArtwork? art,NpcCatalog npcs)
    {
        if(sceneLocked || world.HumanVerificationRequired || world.TransitionPending || phoneCoreScene!=world.SceneRevision)
        {
            foreach(var panel in new UIViewController?[]{phoneLoadouts,phoneSchedule,phoneEffects,phonePlayerSafety})
                if(panel?.PresentingViewController is not null)panel.DismissViewController(false,null);
        }
        if(phoneCoreScene!=world.SceneRevision)
        {
            phoneCoreScene=world.SceneRevision;lastPhoneEvents=null;
        }
        if (phonePlayerSafety is {} safety)
        {
            if (safety.PresentingViewController is null)
            {
                phonePlayerSafety = null;
                world.SetSocialPanel(false);
                safety.Dispose();
            }
            else safety.Refresh();
        }
        if(phoneLoadouts?.PresentingViewController is null){phoneLoadouts?.Dispose();phoneLoadouts=null;}
        else phoneLoadouts.Refresh();
        if(phoneSchedule?.PresentingViewController is null){phoneSchedule?.Dispose();phoneSchedule=null;}
        if(world.UpcomingEvents is {} events && !ReferenceEquals(events,lastPhoneEvents))
        {lastPhoneEvents=events;if(phoneSchedule is null)OpenPhoneEvents();}
        if(world.Waypoints is null || sceneLocked || world.HumanVerificationRequired)
        {if(phoneWaypoints is {} old){phoneWaypoints=null;old.DismissViewController(false,old.Dispose);}}
        else if(phoneWaypoints is {} waypoints)waypoints.Refresh();
        else if(CanPresentPhoneService)
        {var panel=new PhoneWaypoints(world,desktopAssetRoot);if(PresentPhoneService(panel))phoneWaypoints=panel;else panel.Dispose();}
        UpdateInn(world);UpdateSpawnRegistration(world);UpdateWedding(world);UpdateMarriageOffice(world);
        if(art is not null)UpdateBarber(world,art);
        void Notice(int index,string? text)
        {if(phoneServiceNotices[index]==text)return;phoneServiceNotices[index]=text;if(text is not null)UpdateWorldMessage(text);}
        Notice(0,world.InnNotice);Notice(1,world.BarberStatus);Notice(2,WeddingMessage(world));Notice(3,MarriageMessage(world));
        UpdatePhoneCombat(world,npcs);
    }
}

#endif
