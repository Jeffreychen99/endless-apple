using CoreGraphics;
using UIKit;
using Endless.Apple.Protocol;
using Endless.Apple.World;

namespace Endless.Apple.iOS;

/// <summary>Active objectives, catalog reward previews and deliberate abandonment.</summary>
internal sealed class QuestJournalView : UIScrollView
{
    private readonly QuestCatalog catalog;
    private readonly ItemCatalog items;
    private readonly NpcCatalog npcs;
    private string? characterName,className;private int? gender;
    private readonly UIImage button;
    private readonly List<Row> rows=[];
    private WorldQuestJournal? current;
    private int? pending;
    public event Action<int,int>? AbandonRequested;
    public QuestJournalView(string root,QuestCatalog catalog,ItemCatalog items)
    {
        this.catalog=catalog;this.items=items;npcs=ClientAssets.For(root).Store.Npcs;button=new DesktopHudArt(root).Button();
        BackgroundColor=UIColor.FromRGB(49,38,22);AccessibilityIdentifier="quest-journal";
        AlwaysBounceVertical=true;
    }
    private readonly PresentationValue<(string?,int?,string?)> character=new();
    public void UpdateCharacter(string? name,int? characterGender,string? characterClass=null)
    {if(character.Changed((name,characterGender,characterClass)))Update(current,pending,name,characterGender,characterClass);}
    public void Update(WorldQuestJournal? journal,int? pendingQuest,string? name=null,int? characterGender=null,string? characterClass=null)
    {
        var contextChanged=characterName!=name || gender!=characterGender || className!=characterClass;
        characterName=name;gender=characterGender;className=characterClass;
        if(ReferenceEquals(current,journal) && pending==pendingQuest && !contextChanged)return;
        pending=pendingQuest;
        if(!ReferenceEquals(current,journal) || contextChanged)
        {
            foreach(var row in rows){row.RemoveFromSuperview();row.Dispose();}rows.Clear();
            current=journal;
            foreach(var entry in journal?.Entries ?? [])
            {
                var row=new Row(entry,catalog.Find(entry.QuestId) ?? $"Quest {entry.QuestId}",
                    entry.DisplayText(id=>items.Find(id)?.Name ?? $"Item {id}",id=>npcs.Name(id) ?? $"Creature {id}",characterName,gender,className),
                    catalog.Rewards(entry.QuestId)?.Describe(id=>items.Find(id)?.Name) ?? "Reward details unavailable.",button);
                row.Changed+=()=>
                {
                    SetNeedsLayout();LayoutIfNeeded();
                    if(row.Confirming)SetContentOffset(new CGPoint(0,Math.Min(row.Frame.Y,Math.Max(0,ContentSize.Height-Bounds.Height))),false);
                };
                row.Confirmed+=()=>AbandonRequested?.Invoke(entry.QuestId,entry.StateId);
                rows.Add(row);AddSubview(row);
            }
        }
        foreach(var row in rows)row.SetPending(pending);
        SetNeedsLayout();
    }
    public void CancelAbandonChoice(){if(!rows.Any(row=>row.Confirming))return;foreach(var row in rows)row.CancelChoice();SetNeedsLayout();}
    public override void LayoutSubviews()
    {
        base.LayoutSubviews();if(Bounds.Width<=16 || Bounds.Height<1)return;
        nfloat y=8;var width=Bounds.Width-16;
        foreach(var row in rows){var height=row.HeightFor(width);row.Frame=new CGRect(8,y,width,height);y+=height+12;}
        ContentSize=new CGSize(Bounds.Width,y);
    }
    protected override void Dispose(bool disposing)
    {
        if(disposing){foreach(var row in rows)row.Dispose();button.Dispose();}
        base.Dispose(disposing);
    }
    private sealed class Row : UIView
    {
        public WorldQuestEntry Entry {get;}
        private bool confirming;
        private int? pendingQuest;
        public bool Confirming=>confirming;
        private readonly UILabel heading=Label(),objective=Label(),reward=Label(),confirmation=Label();
        private readonly UIButton abandon=new HudButton(),keep=new HudButton(),confirm=new HudButton();
        private readonly UIView divider=new(){BackgroundColor=UIColor.FromRGB(137,100,48)};
        public event Action? Changed,Confirmed;
        private static UILabel Label()=>new(){Font=EoTypography.Body(16.5f),TextColor=UIColor.FromRGB(240,225,180),Lines=0};
        public Row(WorldQuestEntry entry,string name,string text,string rewardText,UIImage wood)
        {
            Entry=entry;
            heading.AttributedText=new Foundation.NSAttributedString(name,new UIStringAttributes
                {Font=EoTypography.Body(16.5f),ForegroundColor=UIColor.FromRGB(255,239,193),UnderlineStyle=Foundation.NSUnderlineStyle.Single});
            heading.AccessibilityIdentifier=$"quest-name-{entry.QuestId}";
            objective.AccessibilityIdentifier=$"quest-objective-{entry.QuestId}";
            objective.Text=text+(entry.Target>0?$"\n{entry.Current} / {entry.Target}":"");
            reward.Text=rewardText;reward.AccessibilityIdentifier=$"quest-rewards-{entry.QuestId}";
            confirmation.Text="Abandon?";
            foreach(var b in new[]{abandon,keep,confirm})
            {b.SetBackgroundImage(wood,UIControlState.Normal);b.TitleLabel!.Font=EoTypography.Body(16.5f);b.SetTitleColor(UIColor.FromRGB(245,225,178),UIControlState.Normal);}
            Title(abandon,"×");Title(keep,"No");Title(confirm,"Yes");
            abandon.AccessibilityLabel=$"Abandon {name}";
            keep.AccessibilityLabel=$"Keep {name}";confirm.AccessibilityLabel=$"Confirm abandoning {name}";
            abandon.AccessibilityIdentifier=$"quest-abandon-{entry.QuestId}";
            keep.AccessibilityIdentifier=$"quest-keep-{entry.QuestId}";confirm.AccessibilityIdentifier=$"quest-confirm-abandon-{entry.QuestId}";
            AddSubviews(heading,objective,reward,abandon,confirmation,keep,confirm,divider);
            abandon.TouchUpInside+=(_,_)=>{confirming=true;Changed?.Invoke();};
            keep.TouchUpInside+=(_,_)=>{confirming=false;Changed?.Invoke();};
            confirm.TouchUpInside+=(_,_)=>{confirming=false;Confirmed?.Invoke();Changed?.Invoke();};
        }
        private static void Title(UIButton b,string text)=>b.SetAttributedTitle(EoTypography.Title(text,16),UIControlState.Normal);
        public void CancelChoice(){confirming=false;}
        public void SetPending(int? quest)
        {
            if(pendingQuest==quest)return;
            pendingQuest=quest;
            abandon.Enabled=confirm.Enabled=quest is null;
            Title(abandon,quest==Entry.QuestId?"…":"×");
            if(quest is not null)confirming=false;
        }
        public nfloat HeightFor(nfloat width)
        {
            var controlsWidth=confirming?96:44;
            var headingWidth=width-controlsWidth-8;
            var headingHeight=(nfloat)Math.Ceiling(heading.SizeThatFits(new CGSize(headingWidth,nfloat.MaxValue)).Height);
            heading.Frame=new CGRect(0,0,headingWidth,headingHeight);
            confirmation.Hidden=!confirming;
            confirmation.TextAlignment=UITextAlignment.Center;
            confirmation.Frame=new CGRect(width-96,0,96,22);
            abandon.Hidden=confirming;keep.Hidden=confirm.Hidden=!confirming;
            abandon.Frame=new CGRect(width-44,0,44,44);
            keep.Frame=new CGRect(width-96,25,44,44);confirm.Frame=new CGRect(width-44,25,44,44);
            var objectiveHeight=(nfloat)Math.Ceiling(objective.SizeThatFits(new CGSize(headingWidth,nfloat.MaxValue)).Height);
            objective.Frame=new CGRect(0,headingHeight+4,headingWidth,objectiveHeight);
            nfloat y=(nfloat)Math.Max(confirming?69:44,(double)(headingHeight+4+objectiveHeight))+14;
            var rewardHeight=(nfloat)Math.Ceiling(reward.SizeThatFits(new CGSize(width,nfloat.MaxValue)).Height);
            reward.Frame=new CGRect(0,y,width,rewardHeight);y+=rewardHeight+6;
            divider.Frame=new CGRect(0,y,width,1);return y+1;
        }
    }
}
