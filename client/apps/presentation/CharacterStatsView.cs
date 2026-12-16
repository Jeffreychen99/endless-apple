using CoreGraphics;
using UIKit;
using Endless.Apple.Protocol;
using Endless.Apple.World;
namespace Endless.Apple.iOS;

/// <summary>Only server-derived values; a dash means the field has not been decoded.</summary>
internal sealed class CharacterStatsView:UIScrollView
{
    private readonly UILabel[] labels,values;
    private static readonly CharacterAttribute[] TrainableAttributes=Enum.GetValues<CharacterAttribute>();
    private readonly PresentationValue<(CharacterAttribute? Stat,int Value,bool HasPoints)> trainingReview=new();
    private readonly PresentationValue<(int?,int?,int?,int?,int?,int?,long?,WorldAttributes?)> data=new();
    private readonly PresentationValue<(int Weight,int Capacity)?> bagWeight=new();
    private const int WeightIndex=13;
    private readonly string?[] displayedValues=new string?[Names.Length];
    private static readonly string[] Names=["Level","Stat points","Skill points",..TrainableAttributes.Select(stat=>stat.DisplayName()),"HP","TP","Stamina","Experience","Weight","Damage","Accuracy","Evade","Armor"];
    // Progression lives in the fixed drawer header, outside the ruled table.
    private static readonly int[] SummaryIndices=[0,12,1,2];
    private static readonly (int Left,int Right)[] AttributeRows=[(3,4),(5,6),(7,8)];
    private static readonly (int Left,int Right)[] DerivedRows=[(9,10),(11,13),(14,15),(16,17)];
    private readonly StatTable attributeTable=new(3,52,"attribute-stats-table"),derivedTable=new(4,44,"derived-stats-table");
    private readonly UILabel attributeHeading=Label("Attributes",UITextAlignment.Left),derivedHeading=Label("Vitals & combat",UITextAlignment.Left);
    public UIView Summary {get;}=new(){UserInteractionEnabled=false,AccessibilityIdentifier="character-stats-summary"};
    private readonly StatIncreaseButton[] increase;
    private readonly UILabel training=Label("",UITextAlignment.Left);
    private readonly UIButton confirm=new HudButton(),cancel=new HudButton();
    private CharacterAttribute? selected;
    private int selectedValue,selectedPoints;
    private WorldAttributes? attributes;
    private WorldPointBalances? points;
    private Func<CharacterAttribute,bool>? canSpend,canOffer;
    public event Action<CharacterAttribute>? TrainingRequested;
    public event Action? TrainingOpened;
    public void CancelTrainingSelection(){selected=null;RefreshTraining();}
    public CharacterStatsView()
    {
        AccessibilityIdentifier="character-stats";AlwaysBounceVertical=true;
        BackgroundColor=UIColor.Clear;Opaque=false;
        AddSubviews(attributeHeading,attributeTable,derivedHeading,derivedTable);
        labels=Names.Select(name=>Label(name,UITextAlignment.Left)).ToArray();
        values=Names.Select(_=>Label("—",UITextAlignment.Left)).ToArray();
        foreach(var label in labels){label.AdjustsFontSizeToFitWidth=true;label.MinimumScaleFactor=.85f;}
        labels[12].Text="XP";labels[1].Text="Stat pts";labels[2].Text="Skill pts";
        for(var i=0;i<Names.Length;i++)
        {
            var parent=SummaryIndices.Contains(i)?Summary:i is >=3 and <9?attributeTable:derivedTable;
            parent.AddSubview(labels[i]);parent.AddSubview(values[i]);values[i].AccessibilityIdentifier="stat-"+(i is >=3 and <9?TrainableAttributes[i-3].ToString():Names[i]).ToLowerInvariant();
            if(SummaryIndices.Contains(i))
            {
                labels[i].Font=EoTypography.Body(12.375f);
                labels[i].TextColor=UIColor.FromRGB(225,202,153);
                values[i].Font=EoTypography.Body(16.5f);
                values[i].TextColor=UIColor.FromRGB(255,244,200);
                values[i].AdjustsFontSizeToFitWidth=true;values[i].MinimumScaleFactor=.8f;
            }
        }
        increase=TrainableAttributes.Select(stat=>
        {
            var b=new StatIncreaseButton();
            b.AccessibilityIdentifier="train-"+stat.ToString().ToLowerInvariant();b.AccessibilityLabel="Increase "+Names[3+(int)stat];
            b.TouchUpInside+=(_,_)=>
            {
                if(canSpend?.Invoke(stat)!=true || attributes is null || points is null)return;
                TrainingOpened?.Invoke();
                selected=stat;selectedValue=WorldStatTraining.Value(attributes,stat);selectedPoints=points.StatPoints;
                RefreshTraining();LayoutIfNeeded();ScrollRectToVisible(new CGRect(0,0,Bounds.Width,96),true);
            };
            attributeTable.AddSubview(b);return b;
        }).ToArray();
        training.Lines=2;training.AccessibilityIdentifier="training-message";
        confirm.SetAttributedTitle(EoTypography.Title("Train",16),UIControlState.Normal);
        cancel.SetAttributedTitle(EoTypography.Title("Cancel",16),UIControlState.Normal);
        confirm.AccessibilityIdentifier="confirm-stat-training";cancel.AccessibilityIdentifier="cancel-stat-training";
        confirm.TouchUpInside+=(_,_)=>
        {
            if(selected is not {} stat)return;
            selected=null;RefreshTraining();
            if(canSpend?.Invoke(stat)==true)TrainingRequested?.Invoke(stat);
        };
        cancel.TouchUpInside+=(_,_)=>{selected=null;RefreshTraining();};
        AddSubviews(training,confirm,cancel);RefreshTraining();
    }
    public void SetButtonArtwork(UIImage wood)
    {
        foreach(var b in new[]{confirm,cancel})
        {
            b.SetBackgroundImage(wood,UIControlState.Normal);
            b.SetTitleColor(UIColor.FromRGB(245,225,178),UIControlState.Normal);
            b.SetTitleColor(UIColor.FromRGB(145,126,89),UIControlState.Disabled);
        }
    }
    public void SetIncreaseArtwork(UIImage normal,UIImage bright)
    {foreach(var button in increase)button.SetArtwork(normal,bright);}
    public void SetStatFlash(bool bright)
    {foreach(var button in increase)button.SetBright(bright);}
#if DEBUG
    public void VerifyStatFlash(bool bright,bool enabled)
    {foreach(var button in increase)button.VerifyFlash(bright,enabled);}
#endif
    private static UILabel Label(string text,UITextAlignment alignment)=>new()
    {Text=text,Font=EoTypography.Body(13.75f),TextColor=UIColor.FromRGB(245,225,178),TextAlignment=alignment};
    public void UpdateProgression(int? level,WorldPointBalances? balances,Func<CharacterAttribute,bool>? allowed,Func<CharacterAttribute,bool>? available=null)
    {
        points=balances;canSpend=allowed;canOffer=available??allowed;
        SetValue(0,level?.ToString()??"—");SetValue(1,balances?.StatPoints.ToString()??"—");SetValue(2,balances?.SkillPoints.ToString()??"—");
        RefreshTraining();
    }
    public void Update(WorldActor? player,WorldInventory? inventory,long? experience=null,WorldAttributes? attributes=null)
    {
        this.attributes=attributes;
        (int Weight,int Capacity)? weight=inventory is {WeightConfirmed:true}?(inventory.Weight,inventory.Capacity):null;
        if(bagWeight.Changed(weight))
            SetValue(WeightIndex,weight is {} confirmed?$"{confirmed.Weight} / {confirmed.Capacity}":"—");
        if(!data.Changed((player?.Hp,player?.MaxHp,player?.Tp,player?.MaxTp,player?.Stamina,player?.MaxStamina,experience,attributes))){RefreshTraining();return;}
        var next=new[]{attributes?.Strength.ToString()??"—",attributes?.Intelligence.ToString()??"—",attributes?.Wisdom.ToString()??"—",
            attributes?.Agility.ToString()??"—",attributes?.Constitution.ToString()??"—",attributes?.Charisma.ToString()??"—",
            player==null?"—":$"{player.Hp} / {player.MaxHp}",
            player?.Tp is {} tp && player.MaxTp is {} max?$"{tp} / {max}":"—",player?.Stamina is {} sp && player.MaxStamina is {} maxSp?$"{sp} / {maxSp}":"—",experience?.ToString("N0")??"—",
            attributes is null?"—":$"{attributes.MinDamage}–{attributes.MaxDamage}",attributes?.Accuracy.ToString()??"—",
            attributes?.Evade.ToString()??"—",attributes?.Armor.ToString()??"—"};
        for(var i=0;i<next.Length;i++)
        {
            var index=i+3;
            SetValue(index<WeightIndex?index:index+1,next[i]);
        }
        RefreshTraining();
    }
#if MACCATALYST && DEBUG
    internal void MeasureInventoryQuantityProjection(WorldActor? player,WorldAttributes? stats)
    {
        var initial=new WorldInventory(22,70,[new InventoryEntry(1,4)]);
        var changed=initial with {Entries=[new InventoryEntry(1,8)]};
        Update(player,initial,12345,stats);
        Update(player,changed,12345,stats);
        var allocation=GC.GetAllocatedBytesForCurrentThread();
        var start=System.Diagnostics.Stopwatch.GetTimestamp();
        for(var index=0;index<2000;index++)Update(player,index%2==0?initial:changed,12345,stats);
        var elapsed=System.Diagnostics.Stopwatch.GetElapsedTime(start);
        var bytes=GC.GetAllocatedBytesForCurrentThread()-allocation;
        if(displayedValues[WeightIndex]!="22 / 70")throw new InvalidOperationException("Bag weight was lost on a quantity update.");
        Update(player,changed with {Weight=23},12345,stats);
        if(displayedValues[WeightIndex]!="23 / 70")throw new InvalidOperationException("New confirmed weight did not appear.");
        Update(player,changed with {WeightConfirmed=false},12345,stats);
        if(displayedValues[WeightIndex]!="—")throw new InvalidOperationException("Unconfirmed weight was presented as authoritative.");
        Console.WriteLine($"PASS: stats inventory benchmark, 2000 updates, {bytes} allocated bytes, {elapsed.TotalMilliseconds:F2} ms.");
    }
#endif
    private void SetValue(int i,string text)
    {if(displayedValues[i]==text)return;displayedValues[i]=text;values[i].Text=text;values[i].AccessibilityLabel=Names[i]+(text=="—"?" unavailable":": "+text);}
    private void RefreshTraining()
    {
        if(selected is {} stat && (attributes is null || points?.StatPoints!=selectedPoints
            || WorldStatTraining.Value(attributes,stat)!=selectedValue || canSpend?.Invoke(stat)!=true))selected=null;
        if(trainingReview.Changed((selected,selected is null?0:selectedValue,points is not null)))
        {
            training.Text=selected is {} choice?$"Spend 1 stat point on {Names[3+(int)choice]}?\n{selectedValue} → {selectedValue+1}"
                :points is null?"Stat points unavailable.":null;
            training.Hidden=selected is null && points is not null;
            confirm.Hidden=cancel.Hidden=selected is null;
            SetNeedsLayout();
        }
        foreach(var attribute in TrainableAttributes)
        {
            var button=increase[(int)attribute];
            button.Available=canOffer?.Invoke(attribute)==true;
            button.Enabled=canSpend?.Invoke(attribute)==true;
        }
    }
    private int HeaderHeight=>selected is not null?100:training.Hidden?0:48;
    public void LayoutSummary()
    {
        if(Summary.Bounds.Width<32)return;
        // Quarter columns share the table's left, center and right axes.
        var cellWidth=Summary.Bounds.Width/4;
        for(var k=0;k<SummaryIndices.Length;k++)
        {
            var i=SummaryIndices[k];var x=k*cellWidth+8;
            labels[i].Frame=new CGRect(x,0,cellWidth-16,15);
            values[i].Frame=new CGRect(x,15,cellWidth-16,22);
        }
    }
    public override void LayoutSubviews()
    {
        base.LayoutSubviews();
        LayoutSummary();
        training.Frame=new CGRect(8,0,Bounds.Width-16,48);
        confirm.Frame=new CGRect(Bounds.Width-104,48,96,44);cancel.Frame=new CGRect(8,48,96,44);
        var y=HeaderHeight;
        void Section(UILabel heading,StatTable table,(int Left,int Right)[] rows,int rowHeight)
        {
            heading.Frame=new CGRect(8,y,Bounds.Width-16,20);y+=22;
            table.Frame=new CGRect(0,y,Bounds.Width,rows.Length*rowHeight);
            var cellWidth=Bounds.Width/2;
            for(var rowIndex=0;rowIndex<rows.Length;rowIndex++)
            {
                var row=rows[rowIndex];var rowY=rowIndex*rowHeight;
                void Place(int i,nfloat x)
                {
                    var train=i is >=3 and <9;
                    var textWidth=cellWidth-(train?64:16);
                    labels[i].Frame=new CGRect(x+8,rowY+2,textWidth,20);
                    values[i].Frame=new CGRect(x+8,rowY+22,textWidth,20);
                    if(train)increase[i-3].Frame=new CGRect(x+cellWidth-48,rowY+4,44,44);
                }
                Place(row.Left,0);Place(row.Right,cellWidth);
            }
            y+=rows.Length*rowHeight;
        }
        Section(attributeHeading,attributeTable,AttributeRows,52);y+=12;
        Section(derivedHeading,derivedTable,DerivedRows,44);
        ContentSize=new CGSize(Bounds.Width,y);
    }
    private sealed class StatTable:UIView
    {
        private readonly int rows,rowHeight;
        public StatTable(int rows,int rowHeight,string identifier)
        {
            this.rows=rows;this.rowHeight=rowHeight;AccessibilityIdentifier=identifier;
            BackgroundColor=UIColor.FromRGB(126,91,40);ContentMode=UIViewContentMode.Redraw;
            Layer.BorderWidth=2;Layer.BorderColor=UIColor.FromRGB(57,36,16).CGColor;
        }
        public override void Draw(CGRect rect)
        {
            using var context=UIGraphics.GetCurrentContext();if(context==null)return;
            context.SetStrokeColor(UIColor.FromRGB(57,36,16).CGColor);context.SetLineWidth(1);
            for(var row=1;row<rows;row++){context.MoveTo(0,row*rowHeight);context.AddLineToPoint(Bounds.Width,row*rowHeight);}
            context.MoveTo(Bounds.Width/2,0);context.AddLineToPoint(Bounds.Width/2,Bounds.Height);context.StrokePath();
        }
    }
}
