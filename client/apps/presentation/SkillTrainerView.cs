using CoreGraphics;
using UIKit;
using Endless.Apple.Protocol;
using Endless.Apple.World;
namespace Endless.Apple.iOS;

internal sealed partial class SkillTrainerView:UIView
{
    private readonly UIView panel=new();
    private readonly UIScrollView list=new(),details=new();
    private readonly UILabel title=Label(19),status=Label(14),balance=Label(14),body=Label(16),empty=Label(16);
    private readonly UIImageView icon=new(){ContentMode=UIViewContentMode.ScaleAspectFit};
    private readonly UIButton close=new HudButton(),back=new HudButton(),learn=new HudButton();
    private readonly UIImage wood,button;
    private readonly UIImageView backdrop;
    private readonly SkillCatalog catalog;
    private readonly ClassCatalog classes;
    private readonly Func<int,UIImage?> skillIcon;
    private readonly List<UIButton> rows=[];
    private WorldSkillTrainer? current;
    private WorldSkillOffer? selected,rendered;
    private WorldInventory? inventory;
    private bool waiting,review,renderedReview;
    private int? reviewMoney,renderedMoney;
    private string? feedback;
    private bool successFeedback,receiptDismissed;
    private Func<WorldSkillOffer,bool>? canLearn;
    private Func<WorldSkillOffer,string?>? reason;
    public event Action? Closed;
    public event Action<WorldSkillOffer>? LearningRequested;
    private static UILabel Label(nfloat size)=>new(){Font=EoTypography.Body(size),TextColor=UIColor.FromRGB(245,225,178),Lines=0};
    public SkillTrainerView(string root,SkillCatalog catalog,Func<int,UIImage?> iconProvider)
    {
        PanelOutsideDismiss.Install(this,close);
        Hidden=true;AccessibilityIdentifier="skill-trainer";AccessibilityViewIsModal=true;
        this.catalog=catalog;classes=ClientAssets.For(root).Store.Classes;skillIcon=iconProvider;
        wood=new DesktopLoginArt(root).CleanPanel();button=new DesktopHudArt(root).Button();
        backdrop=new UIImageView(wood);
        panel.AddSubview(backdrop);AddSubview(panel);panel.AddSubviews(title,balance,status,list,details,back,learn,close);
        foreach(var well in new[]{list,details}){well.BackgroundColor=UIColor.FromRGB(49,38,22);well.Layer.BorderWidth=2;well.Layer.BorderColor=UIColor.FromRGB(45,29,11).CGColor;}
        list.AddSubview(empty);details.AddSubviews(icon,body);body.AccessibilityIdentifier="trainer-details";status.AccessibilityIdentifier="trainer-status";balance.AccessibilityIdentifier="trainer-balance";
        icon.Layer.MagnificationFilter=icon.Layer.MinificationFilter=CoreAnimation.CALayer.FilterNearest;
        foreach(var b in new[]{back,learn,close})
        {b.SetBackgroundImage(button,UIControlState.Normal);b.SetTitleColor(UIColor.FromRGB(245,225,178),UIControlState.Normal);b.TitleLabel!.Font=EoTypography.Body(16.5f);}
#if MACCATALYST
        desktopArt=new(root);
        ConfigureDesktopTrainer();
#endif
        close.SetTitle("Close",UIControlState.Normal);close.AccessibilityIdentifier="trainer-close";close.TouchUpInside+=(_,_)=>{Hidden=true;Closed?.Invoke();};
        back.AccessibilityIdentifier="trainer-back";back.TouchUpInside+=(_,_)=>{
#if MACCATALYST
            if(selected is null){ReturnToDesktopTrainerMenu();return;}
#endif
            if(review)review=false;else selected=null;Refresh();
        };
        learn.AccessibilityIdentifier="trainer-review";learn.TouchUpInside+=(_,_)=>
        {
            if(waiting || selected is not {} offer || canLearn?.Invoke(offer)!=true)return;
            if(review){review=false;LearningRequested?.Invoke(offer);}
            else{review=true;reviewMoney=Money();}
            Refresh();
        };
    }
    private int? Money()
    {
        if(inventory is null)return null;var amount=0;var found=false;
        for(var i=0;i<inventory.Entries.Count;i++)if(inventory.Entries[i].ItemId==1)
        {if(found)return null;found=true;amount=inventory.Entries[i].Amount;}
        return amount;
    }
    public void Update(WorldSkillTrainer? value,WorldInventory? bag,string? feedback,bool pending,bool visible,
        Func<WorldSkillOffer,bool>? allowed,Func<WorldSkillOffer,string?>? unmet,bool learned)
    {
        if(Hidden && visible)
        {
            selected=null;review=false;list.ContentOffset=details.ContentOffset=CGPoint.Empty;
#if MACCATALYST
            showingOffers=false;
#endif
        }
        var changed=!ReferenceEquals(current,value);var waitChanged=waiting!=pending;
        current=value;inventory=bag;waiting=pending;canLearn=allowed;reason=unmet;Hidden=!visible;
        if(changed)
        {
            foreach(var row in rows){row.RemoveFromSuperview();row.Dispose();}rows.Clear();
            if(value is not null)foreach(var offer in value.Offers)
            {
                var row=new HudButton{IsTextAction=false,AccessibilityIdentifier=$"trainer-skill-{offer.SkillId}"};
#if MACCATALYST
                ConfigureDesktopOffer(row,offer);
#else
                row.SetBackgroundImage(button,UIControlState.Normal);row.SetTitle($"{catalog.Find(offer.SkillId)?.Name??"Unknown skill"}\n{offer.Cost:N0} Eons",UIControlState.Normal);
                row.SetTitleColor(UIColor.FromRGB(245,225,178),UIControlState.Normal);row.TitleLabel!.Font=EoTypography.Body(16);row.TitleLabel.Lines=2;
#endif
                row.TouchUpInside+=(_,_)=>{selected=offer;review=false;if(successFeedback)receiptDismissed=true;details.ContentOffset=CGPoint.Empty;Refresh();};rows.Add(row);list.AddSubview(row);
            }
            if(selected is not null)selected=value?.Offers.FirstOrDefault(o=>o.SkillId==selected.SkillId);
            review=false;
        }
        if(review && (Money()!=reviewMoney || selected is null || canLearn?.Invoke(selected)!=true))review=false;
        if(changed || waitChanged)foreach(var row in rows)row.Enabled=!pending;
        if(this.feedback!=feedback || pending)receiptDismissed=false;
        this.feedback=feedback;successFeedback=learned;
        Refresh();
    }
    private string BuildDescription(WorldSkillOffer offer)
    {
        var data=catalog.Find(offer.SkillId);var lines=new List<string>();
        if(review)lines.Add($"Learn {data?.Name??"this skill"} for {offer.Cost:N0} Eons?\n");
        if(!string.IsNullOrWhiteSpace(data?.Description))lines.Add(data.Description+"\n");
        lines.Add($"Cost: {offer.Cost:N0} Eons");
        if(offer.MinimumLevel>0)lines.Add($"Level: {offer.MinimumLevel}");
        if(offer.ClassId>0)lines.Add("Class: "+(classes.Find(offer.ClassId)??"Required class"));
        var attributes=offer.MinimumAttributes;
        foreach(var (name,value) in new[]{("Power",attributes.Strength),("Defense",attributes.Intelligence),("Accuracy",attributes.Wisdom),
            ("Dexterity",attributes.Agility),("Vitality",attributes.Constitution),("Aura",attributes.Charisma)})if(value>0)lines.Add($"{name}: {value}");
        var required=offer.RequiredSkills.Where(id=>id>0).Select(id=>catalog.Find(id)?.Name??"Required skill");
        if(required.Any())lines.Add("Skills: "+string.Join(", ",required));
        if(offer.RequiredQuest>0)lines.Add("Requires completed quest progress.");
        return string.Join("\n",lines);
    }
    private void Refresh()
    {
        status.Text=(receiptDismissed && successFeedback?null:feedback)??(selected is {} selection && canLearn?.Invoke(selection)!=true?reason?.Invoke(selection)??"Training unavailable.":null);
        var money=Money();balance.Text=money is {} eons?$"{eons:N0} Eons":"Eons unavailable";
        title.Text=selected is {} offer?catalog.Find(offer.SkillId)?.Name??"Skill":
#if MACCATALYST
            current?.Title ??
#endif
            "Skill trainer";
        list.Hidden=selected is not null;details.Hidden=selected is null;
        empty.Hidden=current is not null && current.Offers.Count>0;empty.Text=current is null?(waiting?"Loading skills…":"Offers unavailable."):"No new skills offered.";
        back.Hidden=learn.Hidden=selected is null;back.Enabled=!waiting;back.SetTitle(review?"Cancel":"Back",UIControlState.Normal);
        learn.SetTitle(review?"Learn":"Review",UIControlState.Normal);learn.Enabled=!waiting && selected is {} choice && canLearn?.Invoke(choice)==true;
        if(selected is {} row && (!ReferenceEquals(rendered,row) || renderedReview!=review || renderedMoney!=money))
        {body.Text=BuildDescription(row);icon.Image=skillIcon(catalog.Find(row.SkillId)?.Icon??0);rendered=row;renderedReview=review;renderedMoney=money;}
#if MACCATALYST
        RefreshDesktopTrainer();
#endif
        SetNeedsLayout();
    }
    public override void LayoutSubviews()
    {
        base.LayoutSubviews();
#if MACCATALYST
        LayoutDesktopTrainer();
#else
        var w=Math.Min(430,Bounds.Width-24);var h=Math.Min(570,Bounds.Height-SafeAreaInsets.Top-SafeAreaInsets.Bottom-24);
        panel.Frame=new CGRect((Bounds.Width-w)/2,SafeAreaInsets.Top+(Bounds.Height-SafeAreaInsets.Top-SafeAreaInsets.Bottom-h)/2,w,h);
        backdrop.Frame=panel.Bounds;title.Frame=new CGRect(16,12,w-154,46);balance.Frame=new CGRect(w-136,12,120,46);balance.TextAlignment=UITextAlignment.Right;
        status.Frame=new CGRect(16,60,w-32,42);list.Frame=details.Frame=new CGRect(14,106,w-28,h-178);empty.Frame=new CGRect(14,12,w-56,68);
        for(var i=0;i<rows.Count;i++)rows[i].Frame=new CGRect(6,i*66+6,w-40,60);list.ContentSize=new CGSize(w-28,rows.Count*66+12);
        icon.Frame=new CGRect(14,12,42,42);var height=body.SizeThatFits(new CGSize(w-60,2000)).Height;body.Frame=new CGRect(16,66,w-60,height);details.ContentSize=new CGSize(w-28,height+82);
        var column=(w-44)/3;back.Frame=new CGRect(14,h-58,column,44);learn.Frame=new CGRect(22+column,h-58,column,44);close.Frame=new CGRect(30+column*2,h-58,column,44);
#endif
    }
    protected override void Dispose(bool disposing)
    {
        if(disposing)
        {
            foreach(var row in rows)row.Dispose();
            wood.Dispose();button.Dispose();
#if MACCATALYST
            desktopFrame?.Dispose();
#endif
        }
        base.Dispose(disposing);
    }
}
