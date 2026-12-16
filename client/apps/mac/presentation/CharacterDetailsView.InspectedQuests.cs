#if MACCATALYST
using CoreAnimation;
using CoreGraphics;
using Endless.Apple.Protocol;
using Endless.Apple.World;
using UIKit;

namespace Endless.Apple.iOS;

internal sealed partial class CharacterDetailsView
{
    private readonly UIButton inspectedQuestButton=new HudButton(){Hidden=true};
    private UIView? inspectedQuestPage;
    private UITableView? inspectedQuestTable;
    private UILabel? inspectedQuestStatus;
    private InspectedQuestSource? inspectedQuestSource;
    private bool showingInspectedQuests;
    private (int Target,InspectedCompletedQuests? History,bool Pending,string? Status) inspectedQuestSnapshot;
    internal Func<int,bool>? RequestInspectedQuests {get;set;}

    private void SetupInspectedQuests()
    {
        inspectedQuestButton.SetTitle("Completed quests",UIControlState.Normal);
        inspectedQuestButton.TitleLabel!.Font=EoTypography.Body(13);
        inspectedQuestButton.SetBackgroundImage(styleButtonArt,UIControlState.Normal);
        inspectedQuestButton.TouchUpInside+=(_,_)=>OpenInspectedQuests();
        profilePane!.AddSubview(inspectedQuestButton);
    }

    private void OpenInspectedQuests()
    {
        if(profile is not {} details)return;
        if(inspectedQuestPage is null)
        {
            var root=desktopProfileRoot!;
            using var art=new DesktopHudArt(root).CropCurrent(91,405,0,405,290);
            var background=new UIImageView(art);
            background.Layer.MagnificationFilter=background.Layer.MinificationFilter=CALayer.FilterNearest;
            inspectedQuestPage=new UIView{AccessibilityIdentifier="paperdoll-completed-quests"};
            inspectedQuestSource=new InspectedQuestSource(ClientAssets.For(root).Store.Quests);
            inspectedQuestTable=new UITableView(CGRect.Empty,UITableViewStyle.Plain)
            {
                Source=inspectedQuestSource,RowHeight=19,SeparatorStyle=UITableViewCellSeparatorStyle.None,
                BackgroundColor=UIColor.Clear,AllowsSelection=false
            };
            inspectedQuestStatus=GuildPageLabel(11);
            inspectedQuestStatus.Lines=0;
            inspectedQuestPage.AddSubviews(background,inspectedQuestTable,inspectedQuestStatus);
            board.InsertSubviewBelow(inspectedQuestPage,desktopStats[0]);
        }
        CancelDrag();
        showingInspectedQuests=true;
        var waiting=inspectedQuestSnapshot.Target==details.PlayerId && inspectedQuestSnapshot.Pending;
        if(!waiting && (inspectedQuestSnapshot.History?.PlayerId!=details.PlayerId || inspectedQuestSnapshot.Status is not null))
        {
            var requested=RequestInspectedQuests?.Invoke(details.PlayerId)==true;
            inspectedQuestSnapshot=(details.PlayerId,null,requested,requested?"Loading completed quests…":"Completed quests unavailable.");
        }
        PresentInspectedQuests();
        SetNeedsLayout();
    }

    internal void UpdateInspectedQuests(int target,InspectedCompletedQuests? history,bool pending,string? status)
    {
        var next=(target,history,pending,status);
        if(inspectedQuestSnapshot==next)return;
        inspectedQuestSnapshot=next;
        if(showingInspectedQuests)PresentInspectedQuests();
    }

    private void PresentInspectedQuests()
    {
        var target=profile?.PlayerId;
        var history=inspectedQuestSnapshot.History;
        var quests=history?.PlayerId==target?history?.QuestIds:null;
        if(!ReferenceEquals(inspectedQuestSource!.Quests,quests))
        {
            inspectedQuestSource.Quests=quests;
            inspectedQuestTable!.ReloadData();
            inspectedQuestTable.ContentOffset=CGPoint.Empty;
        }
        inspectedQuestStatus!.Text=inspectedQuestSnapshot.Target==target && inspectedQuestSnapshot.Status is {} status
            ?status:quests?.Count>0?"":quests is null?"Completed quests unavailable.":"No completed quests.";
        inspectedQuestStatus.Hidden=string.IsNullOrEmpty(inspectedQuestStatus.Text);
    }

    private void LayoutInspectedQuests(double scale)
    {
        inspectedQuestButton.Frame=new CGRect(6*scale,228*scale,164*scale,29*scale);
        if(inspectedQuestPage is null)return;
        inspectedQuestPage.Hidden=!showingInspectedQuests;
        if(!showingInspectedQuests)return;
        inspectedQuestPage.Frame=board.Bounds;
        inspectedQuestPage.Subviews[0].Frame=inspectedQuestPage.Bounds;
        var frame=new CGRect(23*scale,38*scale,179*scale,226*scale);
        inspectedQuestTable!.Frame=frame;
        inspectedQuestStatus!.Frame=frame;
    }

#if DEBUG
    internal void VerifyInspectedQuestPreview(int player)
    {
        desktopInfo.SendActionForControlEvents(UIControlEvent.TouchUpInside);
        LayoutIfNeeded();
        if(inspectedQuestButton.Hidden)throw new InvalidOperationException("Missing completed-quests control.");
        inspectedQuestButton.SendActionForControlEvents(UIControlEvent.TouchUpInside);
        UpdateInspectedQuests(player,new(player,Enumerable.Range(1,2048).ToArray()),false,null);
        LayoutIfNeeded();
        inspectedQuestTable!.LayoutIfNeeded();
        if(inspectedQuestPage!.Hidden || inspectedQuestTable.VisibleCells.Length is <1 or >24 || !inspectedQuestStatus!.Hidden)
            throw new InvalidOperationException("Completed quests must use a bounded visible native table.");
    }
#endif

    private sealed class InspectedQuestSource(QuestCatalog catalog):UITableViewSource
    {
        private const string CellId="inspected-completed-quest";
        internal IReadOnlyList<int>? Quests {get;set;}
        public override nint RowsInSection(UITableView tableView,nint section)=>Quests?.Count??0;
        public override UITableViewCell GetCell(UITableView tableView,Foundation.NSIndexPath indexPath)
        {
            var cell=tableView.DequeueReusableCell(CellId) as QuestCell??new QuestCell(CellId);
            var quest=Quests![(int)indexPath.Row];
            cell.Name.Text=catalog.Find(quest)??$"Quest #{quest}";
            return cell;
        }
    }

    private sealed class QuestCell: UITableViewCell
    {
        internal readonly UILabel Name=new()
        {
            Font=EoTypography.Body(11),TextColor=UIColor.FromRGB(245,222,180),
            LineBreakMode=UILineBreakMode.TailTruncation
        };

        internal QuestCell(string reuseId):base(UITableViewCellStyle.Default,reuseId)
        {
            BackgroundColor=UIColor.Clear;
            SelectionStyle=UITableViewCellSelectionStyle.None;
            ContentView.AddSubview(Name);
        }

        public override void LayoutSubviews()
        {
            base.LayoutSubviews();
            Name.Frame=ContentView.Bounds.Inset(3,0);
        }
    }
}
#endif
