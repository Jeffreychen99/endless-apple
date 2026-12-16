#if MACCATALYST
using CoreGraphics;
using Endless.Apple.Protocol;
using Endless.Apple.World;
using Foundation;
using UIKit;

namespace Endless.Apple.iOS;

internal sealed partial class QuestJournalPanel
{
    private const string OfferCellId="desktop-quest-offer";
    private readonly UITableView offerTable=new(CGRect.Empty,UITableViewStyle.Plain)
    {
        BackgroundColor=UIColor.FromRGB(49,38,22),RowHeight=32,Hidden=true,
        AccessibilityIdentifier="desktop-quest-list",
    };
    private readonly UIButton[] offerTabs=[new HudButton(),new HudButton(),new HudButton()];
    private QuestOfferCategory? selectedOfferCategory;
    private (WorldQuestRepository? Repository,int? Level,IReadOnlySet<int>? Unavailable) offerSnapshot;
    private QuestEligibility[] offerRows=[];
    public event Action? OfferRefreshRequested;
    public event Action<QuestEligibility>? OfferSelected;

    private void SetupOfferTabs()
    {
        var titles=new[]{"Possible","Daily","Weekly"};
        string[] labels=["Possible Quests","Daily Quest Offer","Weekly Quest Offer"]; // EDS 581, 583 and 584
        for(var i=0;i<offerTabs.Length;i++)
        {
            var category=(QuestOfferCategory)i;
            var tab=offerTabs[i];
            tab.SetTitle(titles[i],UIControlState.Normal);
            tab.SetBackgroundImage(button,UIControlState.Normal);
            tab.SetTitleColor(UIColor.FromRGB(245,225,178),UIControlState.Normal);
            tab.TitleLabel!.Font=EoTypography.Body(14);
            tab.AccessibilityLabel=labels[i];
            tab.AccessibilityIdentifier="desktop-quests-"+titles[i].ToLowerInvariant();
            tab.TouchUpInside+=(_,_)=>SelectOfferTab(category);
            AddSubview(tab);
        }
        offerTable.RegisterClassForCellReuse(typeof(OfferCell),OfferCellId);
        offerTable.Source=new OfferSource(this);
        AddSubview(offerTable);
    }

    private void SelectOfferTab(QuestOfferCategory category)
    {
        active.CancelAbandonChoice();
        if(selectedOfferCategory!=category)
        {
            selectedOfferCategory=category;
            RebuildOfferRows();
            UpdateDesktopQuestTable();
        }
        Refresh();
        if(offerSnapshot.Repository is null)OfferRefreshRequested?.Invoke();
    }

    internal void UpdateOffers(WorldQuestRepository? repository,int? level,IReadOnlySet<int> unavailable)
    {
        var snapshot=(repository,level,unavailable);
        if(offerSnapshot==snapshot)return;
        offerSnapshot=snapshot;
        if(selectedOfferCategory is null)return;
        RebuildOfferRows();
        UpdateDesktopQuestTable(resetScroll:false);
        Refresh();
    }

    private void RebuildOfferRows()
    {
        var (repository,level,_)=offerSnapshot;
        offerRows=repository is null || level is null ? [] : catalog.Eligibility
            .Where(q=>QuestOfferRules.Category(q.Kind)==selectedOfferCategory && QuestOfferRules.Includes(q,repository,level.Value))
            .OrderBy(q=>catalog.Find(q.QuestId),StringComparer.OrdinalIgnoreCase).ToArray();
    }

    private bool ShowingCompletedRows=>showingHistory && selectedOfferCategory is null;
    private void UpdateDesktopQuestTable(bool resetScroll=true)
    {
        offerTable.AccessibilityIdentifier=ShowingCompletedRows?"quest-history":"desktop-quest-offers";
        offerTable.AllowsSelection=!ShowingCompletedRows;
        offerTable.ReloadData();
        if(resetScroll)offerTable.SetContentOffset(CGPoint.Empty,false);
    }

    private bool RefreshOfferTab()
    {
        offerTable.Hidden=selectedOfferCategory is null && !showingHistory;
        for(var i=0;i<offerTabs.Length;i++)offerTabs[i].Selected=selectedOfferCategory==(QuestOfferCategory)i;
        if(selectedOfferCategory is not {} category)return false;
        active.Hidden=true;
        activeTab.Selected=historyTab.Selected=false;
        activeTab.AccessibilityValue=historyTab.AccessibilityValue="Closed";
        refresh.Enabled=true;
        status.Text=offerSnapshot.Repository is null || offerSnapshot.Level is null ? "Waiting for quest and character data. Use Refresh to check again." :
            offerRows.Length==0 ? $"No {category.ToString().ToLowerInvariant()} quests available." :
            $"{offerRows.Length:N0} {category.ToString().ToLowerInvariant()} quests";
        return true;
    }

    private void LayoutOfferTabs(nfloat width)
    {
        const int gap=4;
        var column=(width-gap*4)/5;
        var stride=column+gap;
        activeTab.Frame=new CGRect(0,0,column,28);
        offerTabs[0].Frame=new CGRect(stride,0,column,28);
        historyTab.Frame=new CGRect(2*stride,0,column,28);
        offerTabs[1].Frame=new CGRect(3*stride,0,column,28);
        offerTabs[2].Frame=new CGRect(4*stride,0,column,28);
        const int refreshWidth=68;
        refresh.Frame=new CGRect(Math.Max(0,width-refreshWidth),32,refreshWidth,25);
        status.Frame=new CGRect(0,31,Math.Max(0,width-refreshWidth-gap),27);
        active.Frame=offerTable.Frame=new CGRect(0,60,width,Math.Max(0,Bounds.Height-60));
    }

#if DEBUG
    internal void VerifyOfferPreview()
    {
        UpdateOffers(new WorldQuestRepository(new Dictionary<int,int>{{3001,1}},[71,166])
            {OfferGroups=new(1,2)},32,new HashSet<int>());
        SelectOfferTab(QuestOfferCategory.Possible);
        if(!offerRows.Any(q=>q.QuestId==85))throw new InvalidOperationException("Possible quest prerequisite fixture failed.");
        SelectOfferTab(QuestOfferCategory.Weekly);
        if(!offerRows.Any(q=>q.QuestId==2501))throw new InvalidOperationException("Assigned weekly quest group is missing.");
        SelectOfferTab(QuestOfferCategory.Daily);
        LayoutIfNeeded();offerTable.LayoutIfNeeded();
        if(offerTable.VisibleCells.Length==0 || !offerRows.Any(q=>q.QuestId==3001) ||
           offerRows.Any(q=>q.MinimumLevel>32) || !active.Hidden)
            throw new InvalidOperationException("Daily quest page did not render the eligible rows.");
        using var renderer=new UIGraphicsImageRenderer(Bounds.Size);
        using var image=renderer.CreateImage(context=>Layer.RenderInContext(context.CGContext));
        using var png=image.AsPNG();
        File.WriteAllBytes("/tmp/mac-quest-offers.png",png!.ToArray());
        UpdateHistory(new(Enumerable.Repeat(85,2048).ToArray()),false,null);
        Select(true);
        offerTable.LayoutIfNeeded();
        if(offerTable.NumberOfRowsInSection(0)!=2048 || offerTable.VisibleCells.Length is <1 or >20 || offerTable.AllowsSelection)
            throw new InvalidOperationException("Completed quests must use a read-only, bounded native table.");
        Console.WriteLine($"PASS: possible, daily and weekly pages, plus 2048 completed quests in {offerTable.VisibleCells.Length} visible cells.");
    }
#endif

    private sealed class OfferCell(ObjCRuntime.NativeHandle handle):UITableViewCell(handle)
    {
        private readonly UILabel title=new()
        {
            Font=EoTypography.Body(15),TextColor=UIColor.FromRGB(245,225,178),
            AutoresizingMask=UIViewAutoresizing.FlexibleWidth|UIViewAutoresizing.FlexibleHeight,
        };
        internal void Configure(string name,string? status,string identifier)
        {
            BackgroundColor=UIColor.FromRGB(49,38,22);
            if(title.Superview is null)ContentView.AddSubview(title);
            title.Frame=ContentView.Bounds.Inset(8,0);
            title.Text=status is null?name:$"{name}  ·  {status}";
            IsAccessibilityElement=true;
            AccessibilityLabel=title.Text;
            AccessibilityIdentifier=identifier;
        }
    }

    private sealed class OfferSource(QuestJournalPanel panel):UITableViewSource
    {
        public override nint RowsInSection(UITableView tableView,nint section)=>panel.ShowingCompletedRows
            ? panel.currentHistory?.QuestIds.Count??0 : panel.offerRows.Length;
        public override UITableViewCell GetCell(UITableView tableView,NSIndexPath indexPath)
        {
            var cell=(OfferCell)tableView.DequeueReusableCell(OfferCellId,indexPath);
            if(panel.ShowingCompletedRows)
            {
                var quest=panel.currentHistory!.QuestIds[indexPath.Row];
                cell.Configure(panel.catalog.Find(quest)??$"Quest {quest}","Completed",$"completed-quest-{quest}");
                return cell;
            }
            var row=panel.offerRows[indexPath.Row];
            var (repository,_,unavailable)=panel.offerSnapshot;
            var status=repository?.Active.ContainsKey(row.QuestId)==true?"Active":
                unavailable?.Contains(row.QuestId)==true?"Unavailable":null;
            cell.Configure(panel.catalog.Find(row.QuestId)??$"Quest {row.QuestId}",status,$"quest-offer-{row.QuestId}");
            return cell;
        }

        public override void RowSelected(UITableView tableView,NSIndexPath indexPath)
        {
            tableView.DeselectRow(indexPath,false);
            if(!panel.ShowingCompletedRows && indexPath.Row<panel.offerRows.Length)panel.OfferSelected?.Invoke(panel.offerRows[indexPath.Row]);
        }
    }
}

public sealed partial class GameHudView
{
    private RechargedWorldState? journalWorld;
    private (DesktopMessage Panel,int Quest,int Scene)? questOfferReview;

    private void SetupDesktopQuestOffers()
    {
        journal.OfferRefreshRequested+=()=>
        {
            journalWorld?.RequestJournal();
            journalWorld?.RequestQuestHistory();
        };
        journal.OfferSelected+=ShowDesktopQuestOffer;
    }

    internal void UpdateDesktopQuestOffers(RechargedWorldState world,int? level)
    {
        if(!ReferenceEquals(journalWorld,world))
        {
            journalWorld=world;
            world.JournalOfferEligible=(id,repository,level)=>questCatalog.Rule(id) is {} rule &&
                QuestOfferRules.CanAccept(rule,repository,level);
        }
        journal.UpdateOffers(world.QuestRepository,level,world.UnavailableQuestOffers);
        if(questOfferReview is not {} review)return;
        if(review.Panel.PresentingViewController is null || world.SceneRevision!=review.Scene || world.TransitionPending)
        {
            questOfferReview=null;
            if(review.Panel.PresentingViewController is not null)review.Panel.Close();
            return;
        }
        review.Panel.SetAcceptEnabled(world.CanAcceptJournalOffer(review.Quest,review.Scene));
    }

#if DEBUG
    internal void VerifyDesktopQuestOffers()=>journal.VerifyOfferPreview();
#endif

    private void ShowDesktopQuestOffer(QuestEligibility rule)
    {
        if(journalWorld is not {} world || Window?.RootViewController is not {} host || host.PresentedViewController is not null)return;
        var name=questCatalog.Find(rule.QuestId)??$"Quest {rule.QuestId}";
        var category=QuestOfferRules.Category(rule.Kind);
        var details=questCatalog.Rewards(rule.QuestId)?.Describe(ItemName);
        var npcs=ClientAssets.For(desktopAssetRoot).Store.Npcs;
        var giver=npcs.SceneDefinition(rule.StartNpc) is {} npc?npcs.Name(npc):null;
        var scene=world.SceneRevision;
        var canReview=category is QuestOfferCategory.Daily or QuestOfferCategory.Weekly &&
            world.QuestRepository?.Active.ContainsKey(rule.QuestId)!=true;
        Action? accept=canReview?()=>
        {
            if(world.RequestJournalOffer(rule.QuestId,scene))UpdateWorldMessage($"Quest offer sent for {name}.");
            else UpdateWorldMessage("That quest offer has changed. Refresh Quests.");
        }:null;
        var prompt=canReview?$"Accept {name}?":$"{category} quest";
        if(giver is not null)prompt+=$"\nQuest giver: {giver}";
        var panel=new DesktopMessage(desktopAssetRoot,name,details is null?prompt:prompt+"\n"+details,accept)
            {ModalPresentationStyle=UIModalPresentationStyle.OverFullScreen};
        panel.SetAcceptEnabled(world.CanAcceptJournalOffer(rule.QuestId,scene));
        questOfferReview=(panel,rule.QuestId,scene);
        StopControls();
        host.PresentViewController(panel,false,null);
    }
}
#endif
