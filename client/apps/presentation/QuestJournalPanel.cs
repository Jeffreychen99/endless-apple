using CoreGraphics;
using UIKit;
using Endless.Apple.Protocol;
using Endless.Apple.World;

namespace Endless.Apple.iOS;

/// <summary>Independent active objectives and read-only completed history.</summary>
internal sealed partial class QuestJournalPanel:UIView
{
    private readonly QuestJournalView active;
#if !MACCATALYST
    private readonly UIScrollView history=new(){BackgroundColor=UIColor.FromRGB(49,38,22),AlwaysBounceVertical=true,AccessibilityIdentifier="quest-history"};
    private readonly List<UIView> historyRows=[];
#endif
    private readonly UIButton activeTab=new HudButton(),historyTab=new HudButton(),refresh=new HudButton();
    private readonly UILabel status=Label(13.75f);
    private readonly UIImage button;
    private readonly QuestCatalog catalog;
    private WorldQuestHistory? currentHistory;
    private string activeStatus="Open Quests to load your journal.";
    private string? historyStatus;
    private bool showingHistory,historyPending;
    public event Action? ActiveRequested,HistoryRequested;
    public event Action<int,int>? AbandonRequested;
    private static UILabel Label(nfloat size)=>new(){Font=EoTypography.Body(size),TextColor=UIColor.FromRGB(245,225,178),Lines=0};
    public QuestJournalPanel(string root,QuestCatalog catalog,ItemCatalog items)
    {
        this.catalog=catalog;active=new(root,catalog,items);active.AbandonRequested+=(id,state)=>AbandonRequested?.Invoke(id,state);
        button=new DesktopHudArt(root).Button();
        var buttons=new[]{activeTab,historyTab,refresh};var titles=new[]{"Active","Completed","Refresh"};var ids=new[]{"quests-active","quests-completed","quests-refresh"};
        for(var i=0;i<buttons.Length;i++)
        {
            var b=buttons[i];b.SetTitle(titles[i],UIControlState.Normal);b.SetBackgroundImage(button,UIControlState.Normal);b.SetTitleColor(UIColor.FromRGB(245,225,178),UIControlState.Normal);b.TitleLabel!.Font=EoTypography.Body(16.5f);b.AccessibilityIdentifier=ids[i];
        }
        status.AccessibilityIdentifier="quests-status";
        activeTab.TouchUpInside+=(_,_)=>Select(false);historyTab.TouchUpInside+=(_,_)=>Select(true);refresh.TouchUpInside+=(_,_)=>RefreshSelected();
        AddSubviews(activeTab,historyTab,refresh,status,active);
#if MACCATALYST
        SetupOfferTabs();
#else
        AddSubview(history);
#endif
        Refresh();
    }
    private void Select(bool completed)
    {
#if MACCATALYST
        selectedOfferCategory=null;
#endif
        if(showingHistory!=completed){active.CancelAbandonChoice();showingHistory=completed;}
#if MACCATALYST
        UpdateDesktopQuestTable();
#endif
        Refresh();RefreshSelected();
    }
    public void CancelChoices()=>active.CancelAbandonChoice();
    public void RefreshSelected()
    {
#if MACCATALYST
        if(selectedOfferCategory is not null){OfferRefreshRequested?.Invoke();return;}
#endif
        if(showingHistory)HistoryRequested?.Invoke();else ActiveRequested?.Invoke();
    }
    public void UpdateCharacter(string? name,int? gender,string? className=null)=>active.UpdateCharacter(name,gender,className);
    public void Update(WorldQuestJournal? value,int? pending,string message,string? characterName=null,int? gender=null,string? className=null)
    {activeStatus=message;active.Update(value,pending,characterName,gender,className);Refresh();}
    public void UpdateHistory(WorldQuestHistory? value,bool pending,string? message)
    {
        historyPending=pending;historyStatus=message;
        if(!ReferenceEquals(value,currentHistory))
        {
            currentHistory=value;
#if MACCATALYST
            if(showingHistory && selectedOfferCategory is null)UpdateDesktopQuestTable(resetScroll:false);
#else
            foreach(var row in historyRows){row.RemoveFromSuperview();row.Dispose();}historyRows.Clear();
            foreach(var id in value?.QuestIds??[])
            {
                var row=new UIView();var name=Label(16.5f);var completed=Label(13.75f);
                name.Text=catalog.Find(id)??$"Quest {id}";name.Tag=1;name.AccessibilityIdentifier=$"completed-quest-{id}";
                completed.Text="Completed";completed.Tag=2;
                row.AddSubviews(name,completed,new UIView{Tag=3,BackgroundColor=UIColor.FromRGB(137,100,48)});
                historyRows.Add(row);history.AddSubview(row);
            }
            SetNeedsLayout();
#endif
        }
        Refresh();
    }
    private void Refresh()
    {
#if MACCATALYST
        if(RefreshOfferTab())return;
#endif
        active.Hidden=showingHistory;
#if !MACCATALYST
        history.Hidden=!showingHistory;
#endif
        activeTab.Selected=!showingHistory;historyTab.Selected=showingHistory;
        activeTab.AccessibilityValue=showingHistory?"Closed":"Open";historyTab.AccessibilityValue=showingHistory?"Open":"Closed";
        refresh.Enabled=!showingHistory || !historyPending;
        status.Text=showingHistory?historyStatus??(currentHistory is null?"Refresh to load completed quests.":currentHistory.QuestIds.Count==0?"No completed quests.":$"{currentHistory.QuestIds.Count:N0} completed quests"):activeStatus;
    }
    public override void LayoutSubviews()
    {
        base.LayoutSubviews();if(Bounds.Width<44 || Bounds.Height<1)return;
        var w=Bounds.Width;
#if MACCATALYST
        LayoutOfferTabs(w);
#else
        var column=(w-12)/3;
        activeTab.Frame=new CGRect(0,0,column,44);historyTab.Frame=new CGRect(column+6,0,column,44);refresh.Frame=new CGRect(2*(column+6),0,column,44);
        status.Frame=new CGRect(0,48,w,36);active.Frame=history.Frame=new CGRect(0,88,w,Math.Max(0,Bounds.Height-88));
        nfloat y=0;
        foreach(var row in historyRows)
        {
            var name=(UILabel)row.ViewWithTag(1)!;var h=(nfloat)Math.Ceiling(name.SizeThatFits(new CGSize(Math.Max(0,w-24),nfloat.MaxValue)).Height);
            var height=(nfloat)Math.Max(64,(double)h+35);row.Frame=new CGRect(0,y,w,height);
            name.Frame=new CGRect(12,8,w-24,h);row.ViewWithTag(2)!.Frame=new CGRect(12,h+12,w-24,20);row.ViewWithTag(3)!.Frame=new CGRect(8,height-1,w-16,1);y+=height;
        }
        history.ContentSize=new CGSize(w,y);
#endif
    }
    protected override void Dispose(bool disposing)
    {
        if(disposing)
        {
#if MACCATALYST
            offerTable.Dispose();
            foreach(var tab in offerTabs)tab.Dispose();
#endif
            active.Dispose();button.Dispose();
        }
        base.Dispose(disposing);
    }
}
