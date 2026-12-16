using CoreGraphics;
using UIKit;
using Endless.Apple.Protocol;
using Endless.Apple.World;

namespace Endless.Apple.iOS;

internal sealed partial class TradeView:UIView
{
    private readonly UIView panel=new();
    private readonly UILabel title=Label(18),ownTitle=Label(14),partnerTitle=Label(14),status=Label(14);
    private readonly UIScrollView ownList=new(),partnerList=new();
    private readonly InventoryGridView bag;
    private readonly UIButton add=new HudButton(),remove=new HudButton(),cancel=new HudButton(),agree=new HudButton();
    private readonly UIImage wood,button;
    private readonly UIImageView backdrop;
    private readonly ItemCatalog catalog;
    private readonly InventoryItemArt icons;
    private readonly List<UIView> rows=[];
    private WorldTradeState? trade;
    private WorldInventory? inventory;
    private Func<int,int,bool>? canAgree;
    private Func<int,bool>? canAccept;
    private bool pending,unconfirmed,choosing,reviewing;
    private int revision=-1;
    private (int Revision,int Own,int Partner,bool Waiting,bool Uncertain,string? Message,bool Active,int? Invitation) signature;
    private ItemDescriptor? selected;
    public event Action<int>? AcceptRequested;
    public event Action? CancelRequested,CloseRequested;
    public event Action<InventoryEntry>? OfferRequested;
    public event Action<ItemDescriptor>? RemoveRequested;
    public event Action<int,int>? AgreementRequested;
    private static UILabel Label(nfloat size)=>new(){Font=EoTypography.Body(size),TextColor=UIColor.FromRGB(245,225,178),Lines=0};
    public TradeView(string root,ItemCatalog catalog)
    {
        PanelOutsideDismiss.Install(this,cancel);
        this.catalog=catalog;icons=new(root,catalog);Hidden=true;AccessibilityIdentifier="player-trade";AccessibilityViewIsModal=true;
        wood=new DesktopLoginArt(root).CleanPanel();button=new DesktopHudArt(root).Button();
        backdrop=new UIImageView(wood){AutoresizingMask=UIViewAutoresizing.FlexibleWidth|UIViewAutoresizing.FlexibleHeight};
        panel.AddSubview(backdrop);AddSubview(panel);
        bag=new InventoryGridView(root,catalog,"trade-inventory"){Hidden=true};bag.SelectionChanged+=(entry,_)=>{if(!pending && entry.Descriptor is not null)OfferRequested?.Invoke(entry);};
        panel.AddSubviews(title,ownTitle,partnerTitle,ownList,partnerList,bag,status,add,remove,cancel,agree);
        ownList.BackgroundColor=partnerList.BackgroundColor=UIColor.FromRGB(66,46,23);
        ownList.Layer.BorderWidth=partnerList.Layer.BorderWidth=1;ownList.Layer.BorderColor=partnerList.Layer.BorderColor=UIColor.Black.CGColor;
        title.AccessibilityIdentifier="trade-title";status.AccessibilityIdentifier="trade-status";
        ownList.AccessibilityIdentifier="trade-own-offer";partnerList.AccessibilityIdentifier="trade-partner-offer";
#if MACCATALYST
        desktopArt=new(root);
        ConfigureDesktopTrade();
#endif
        var buttons=new[]{add,remove,cancel,agree};var ids=new[]{"trade-add","trade-remove","trade-cancel","trade-agree"};
        for(var i=0;i<buttons.Length;i++)
        {var b=buttons[i];b.AccessibilityIdentifier=ids[i];b.SetBackgroundImage(button,UIControlState.Normal);b.TitleLabel!.Font=EoTypography.Body(16.5f);b.SetTitleColor(UIColor.FromRGB(245,225,178),UIControlState.Normal);b.SetTitleColor(UIColor.FromRGB(143,123,87),UIControlState.Disabled);}
        add.SetTitle("Add item",UIControlState.Normal);remove.SetTitle("Remove",UIControlState.Normal);
        add.TouchUpInside+=(_,_)=>
        {
            if(pending)return;
            if(trade?.OwnAgreement==1){AgreementRequested?.Invoke(0,trade.Revision);return;}
            if(trade?.OwnAgreement!=0)return;
            choosing=true;Refresh();
        };
        remove.TouchUpInside+=(_,_)=>{if(!pending && selected is not null)RemoveRequested?.Invoke(selected);};
        cancel.TouchUpInside+=(_,_)=>
        {
            if(reviewing || choosing){reviewing=choosing=false;Refresh();return;}
            if(unconfirmed || trade?.Active!=true && trade?.Invitation is null && !pending){Hidden=true;CloseRequested?.Invoke();}
            else CancelRequested?.Invoke();
        };
        agree.TouchUpInside+=(_,_)=>
        {
            if(pending || trade is null)return;
            if(trade.Invitation is {} invite && !trade.Active){AcceptRequested?.Invoke(invite.PlayerId);return;}
            if(trade.OwnAgreement>0 && !(trade.PartnerAgreement>=1 && trade.OwnAgreement==1))
            {AgreementRequested?.Invoke(0,trade.Revision);return;}
            var stage=trade.OwnAgreement==0?1:2;
            if(canAgree?.Invoke(stage,trade.Revision)!=true)return;
            if(stage==2 && !reviewing){reviewing=true;Refresh();return;}
            reviewing=false;AgreementRequested?.Invoke(stage,trade.Revision);
        };
    }
    public void Update(WorldTradeState value,WorldInventory? bagValue,string? message,bool waiting,bool uncertain,bool visible,Func<int,int,bool>? allowed,Func<int,bool>? invitationAllowed=null)
    {
        if(!visible)
        {
            if(!Hidden){Hidden=true;reviewing=choosing=false;selected=null;}
            return;
        }
        if(revision!=value.Revision){reviewing=choosing=false;selected=null;revision=value.Revision;}
        trade=value;inventory=bagValue;pending=waiting;unconfirmed=uncertain;canAgree=allowed;canAccept=invitationAllowed;Hidden=!visible;
        var key=(value.Revision,value.OwnAgreement,value.PartnerAgreement,waiting,uncertain,message,value.Active,value.Invitation?.PlayerId);
        if(key!=signature || !ReferenceEquals(value,lastTrade) || !ReferenceEquals(bagValue,lastBag))
        {
            signature=key;lastTrade=value;lastBag=bagValue;serverStatus=message;Rebuild();
        }
        Refresh();
    }
    private WorldTradeState? lastTrade;
    private WorldInventory? lastBag;
    private string? serverStatus;
    private void Rebuild()
    {
        foreach(var row in rows){row.RemoveFromSuperview();row.Dispose();}rows.Clear();
        void Side(UIScrollView list,TradeOffer? offer,bool own)
        {
            if(offer is null)return;
            for(var i=0;i<offer.Items.Count;i++)
            {
                var entry=offer.Items[i];var row=new HudButton(){AccessibilityIdentifier=(own?"trade-own-item-":"trade-partner-item-")+i};
                var label=Label(13.75f);label.Tag=51;label.Text=$"{catalog.Find(entry.ItemId)?.Name??$"Item {entry.ItemId}"}\n× {entry.Amount:N0}";label.UserInteractionEnabled=false;row.AddSubview(label);
                var icon=new UIImageView(icons.Get(entry.ItemId)){ContentMode=UIViewContentMode.ScaleAspectFit,UserInteractionEnabled=false,Tag=50};
                icon.Layer.MagnificationFilter=icon.Layer.MinificationFilter=CoreAnimation.CALayer.FilterNearest;row.AddSubview(icon);
                row.AccessibilityLabel=label.Text;row.Tag=i;row.Frame=new CGRect(0,i*62,100,62);
                if(own)row.TouchUpInside+=(_,_)=>{selected=entry.Descriptor;Refresh();};
                list.AddSubview(row);rows.Add(row);
            }
            list.ContentSize=new CGSize(100,Math.Max(1,offer.Items.Count)*62);
            if(offer.Items.Count==0){var empty=Label(13.75f);empty.Text="No items";empty.Tag=-1;list.AddSubview(empty);rows.Add(empty);}
        }
        Side(ownList,trade?.OwnOffer,true);Side(partnerList,trade?.PartnerOffer,false);
        var available=inventory?.Entries.Where(e=>e.Descriptor is not null && e.Amount>0 && trade?.OwnOffer?.Items.Any(o=>o.Descriptor==e.Descriptor)!=true).ToArray()??[];
        bag.Update(available);SetNeedsLayout();
    }
    private void Refresh()
    {
        var active=trade?.Active==true;
        title.Text=choosing?"Choose an item":active?"Trade":trade?.Invitation is {} request?$"Trade invitation from {request.Name}":"Trade";
        string Person(int id)=>trade?.Participants is {} pair?(pair.First.Id==id?pair.First.Name:pair.Second.Name):"";
        string Stage(int stage)=>stage==0?"Choosing":stage==1?"Accepted":"Confirmed";
#if MACCATALYST
        ownTitle.Text=$"{Person(trade?.OwnOffer?.PlayerId??0)} (You)";
        partnerTitle.Text=Person(trade?.PartnerOffer?.PlayerId??0);
        ownStage.Text=Stage(trade?.OwnAgreement??0);
        partnerStage.Text=Stage(trade?.PartnerAgreement??0);
#else
        ownTitle.Text=$"{Person(trade?.OwnOffer?.PlayerId??0)} (You)\n{Stage(trade?.OwnAgreement??0)}";
        partnerTitle.Text=$"{Person(trade?.PartnerOffer?.PlayerId??0)}\n{Stage(trade?.PartnerAgreement??0)}";
#endif
        ownTitle.Hidden=partnerTitle.Hidden=ownList.Hidden=partnerList.Hidden=!active || choosing;
        bag.Hidden=!choosing;add.Hidden=remove.Hidden=!active || choosing || reviewing || unconfirmed;
        add.SetTitle(trade?.OwnAgreement==1?"Change offer":"Add item",UIControlState.Normal);
        add.Enabled=!pending && (trade?.OwnAgreement==0 || canAgree?.Invoke(0,revision)==true);
        remove.Enabled=!pending && trade?.OwnAgreement==0 && selected is not null;
        foreach(var row in ownList.Subviews.OfType<UIButton>())row.Selected=selected is not null && trade?.OwnOffer?.Items.ElementAtOrDefault((int)row.Tag)?.Descriptor==selected;
        status.Text=reviewing?"Confirm this exact exchange? Any offer change requires a new review.":choosing?"Choose an item from your bag.":serverStatus??"Review both offers before accepting.";
        cancel.SetTitle(choosing || reviewing?"Back":unconfirmed || !active && trade?.Invitation is null && !pending?"Close":trade?.Invitation is not null && !active && !pending?"Decline":"Cancel trade",UIControlState.Normal);
        agree.Hidden=choosing || unconfirmed || (!active && trade?.Invitation is null);
        var stage=trade?.OwnAgreement==0?1:2;
        agree.SetTitle(!active?"Accept":reviewing?"Confirm trade":trade?.OwnAgreement==0?"Accept offer":trade?.OwnAgreement==1 && trade.PartnerAgreement>=1?"Review trade":trade?.OwnAgreement==2?"Waiting…":"Change offer",UIControlState.Normal);
        agree.Enabled=!pending && (!active && trade?.Invitation is {} invite && canAccept?.Invoke(invite.PlayerId)==true || active && (canAgree?.Invoke(stage,revision)==true || canAgree?.Invoke(0,revision)==true));
        SetNeedsLayout();
    }
    public void CancelReview(){reviewing=choosing=false;if(!Hidden && trade is not null)Refresh();}
    public override void LayoutSubviews()
    {
        base.LayoutSubviews();
#if MACCATALYST
        LayoutDesktopTrade();
#else
        var w=Math.Min(430,Bounds.Width-24);var h=Math.Min(trade?.Active==true?620:230,Bounds.Height-SafeAreaInsets.Top-SafeAreaInsets.Bottom-24);
        panel.Frame=new CGRect((Bounds.Width-w)/2,SafeAreaInsets.Top+12,w,h);backdrop.Frame=panel.Bounds;
        title.Frame=new CGRect(16,12,w-32,52);var half=(w-38)/2;
        ownTitle.Frame=new CGRect(16,64,half,40);partnerTitle.Frame=new CGRect(22+half,64,half,40);
        ownList.Frame=new CGRect(16,108,half,Math.Max(60,h-294));partnerList.Frame=new CGRect(22+half,108,half,Math.Max(60,h-294));
        foreach(var list in new[]{ownList,partnerList})
        {
            foreach(var row in list.Subviews.Where(v=>rows.Contains(v)))
            {row.Frame=new CGRect(0,Math.Max(0,(int)row.Tag)*62,half,62);if(row is UIButton buttonRow){buttonRow.ViewWithTag(51)!.Frame=new CGRect(46,2,half-54,58);buttonRow.ViewWithTag(50)!.Frame=new CGRect(5,10,36,42);}}
            list.ContentSize=new CGSize(half,Math.Max(62,(trade?.OwnOffer==null?0:(list==ownList?trade.OwnOffer.Items.Count:trade.PartnerOffer?.Items.Count??0))*62));
        }
        bag.Frame=new CGRect(16,70,w-32,Math.Max(60,h-264));
        status.Frame=trade?.Active==true?new CGRect(16,h-180,w-32,60):new CGRect(16,92,w-32,h-172);
        add.Frame=new CGRect(16,h-114,half,44);remove.Frame=new CGRect(22+half,h-114,half,44);
        cancel.Frame=new CGRect(16,h-58,half,44);agree.Frame=new CGRect(22+half,h-58,half,44);
#endif
    }
    protected override void Dispose(bool disposing)
    {
        if(disposing)
        {
            wood.Dispose();button.Dispose();bag.Dispose();icons.Dispose();
#if MACCATALYST
            desktopTradeFrame?.Dispose();
#endif
        }
        base.Dispose(disposing);
    }
}
