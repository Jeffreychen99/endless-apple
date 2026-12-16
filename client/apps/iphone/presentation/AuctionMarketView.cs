using CoreGraphics;
using UIKit;
namespace Endless.Apple.iOS;

#if !MACCATALYST || DEBUG
/// <summary>Market browsing and explicit actions; all transaction state belongs to the session.</summary>
#if MACCATALYST
internal sealed class PhoneAuctionMarketPreview:UIView
#else
internal sealed class AuctionMarketView:UIView
#endif
{
    private readonly UIView panel=new(){BackgroundColor=UIColor.FromRGB(143,105,44),ClipsToBounds=true};
    private readonly UIImageView wood,saleWood;
    private readonly UIScrollView marketBody=new(){KeyboardDismissMode=UIScrollViewKeyboardDismissMode.OnDrag,AccessibilityIdentifier="auction-content"};
    private readonly UIScrollView saleBody=new(){KeyboardDismissMode=UIScrollViewKeyboardDismissMode.OnDrag,AccessibilityIdentifier="auction-sale-content"};
    private readonly ActionTitleLabel title=new(){AttributedText=EoTypography.Title("Auction Market",21)};
    private readonly UITextField query=new(){Placeholder="Item name or ID",Font=EoTypography.Body(17),TextColor=UIColor.FromRGB(245,225,178),BackgroundColor=UIColor.FromRGB(49,38,22),AutocorrectionType=UITextAutocorrectionType.No,ReturnKeyType=UIReturnKeyType.Search,AccessibilityIdentifier="auction-query"};
    private readonly UILabel status=new(){Font=EoTypography.Body(15),TextColor=UIColor.FromRGB(245,225,178),Lines=0,AccessibilityIdentifier="auction-status"};
    private readonly UIScrollView list=new(){BackgroundColor=UIColor.FromRGB(49,38,22),ScrollEnabled=false};
    private readonly UIButton browse=new HudButton(),sell=new HudButton(),own=new HudButton(),collect=new HudButton(),search=new HudButton(),close=new HudButton();
    private readonly List<UIButton> rows=[];
    private IReadOnlyList<AuctionMarketRow> rowValues=[];
    private int saleItem,saleMaxLots,saleLotSize;
    private string saleName="";
    private readonly Endless.Apple.World.ItemCatalog catalog;
    private readonly UIView saleForm=new(){Hidden=true,AccessibilityViewIsModal=true,AccessibilityIdentifier="auction-sale-form"};
    private readonly UILabel saleDetails=new(){AccessibilityIdentifier="auction-sale-summary",Lines=0,TextColor=UIColor.FromRGB(245,225,178),Font=EoTypography.Body(16)};
    private readonly UITextField salePrice=new(){KeyboardType=UIKeyboardType.NumberPad,Placeholder="Price per lot in Eons",AccessibilityIdentifier="auction-sale-price",TextColor=UIColor.FromRGB(245,225,178),BackgroundColor=UIColor.FromRGB(49,38,22),Font=EoTypography.Body(18)};
    private readonly UITextField saleLots=new(){KeyboardType=UIKeyboardType.NumberPad,AccessibilityIdentifier="auction-sale-lots",AccessibilityLabel="Lots",TextColor=UIColor.FromRGB(245,225,178),BackgroundColor=UIColor.FromRGB(49,38,22),Font=EoTypography.Body(18)};
    private readonly UILabel saleLotsLabel=new(){Text="Lots",TextColor=UIColor.FromRGB(245,225,178),Font=EoTypography.Body(16)};
    private readonly UIButton saleConfirm=new HudButton(),saleCancel=new HudButton(),saleMax=new HudButton();
    private Action? collectAction;
    private bool busyState;
    private readonly AttentionBorder collectAttention=new(),ownAttention=new();
    private readonly InventoryItemArt itemArt;
    public Action<string>? Search;
    public Action<string>? QueryChanged;
    public Action<AuctionMarketPage>? PageChanged;
    public Action<string,int>? ReviewSale;
    public event Action? Closed;
    public AuctionMarketPage Page {get;private set;}
    public bool Collecting=>Page==AuctionMarketPage.Collect;
    public nfloat KeyboardTop {get;set;}=nfloat.MaxValue;
#if MACCATALYST
    public PhoneAuctionMarketPreview(UIImage background,UIImage button,string root,Endless.Apple.World.ItemCatalog catalog)
#else
    public AuctionMarketView(UIImage background,UIImage button,string root,Endless.Apple.World.ItemCatalog catalog)
#endif
    {
        PanelOutsideDismiss.Install(this,()=>saleForm.Hidden?close:saleCancel);
        this.catalog=catalog;
        foreach(var field in new[]{query,salePrice,saleLots})
        {
            field.LeftView=new UIView(new CGRect(0,0,8,1));field.LeftViewMode=UITextFieldViewMode.Always;
        }
        itemArt=new(root,catalog);
        WoodPanelStyle.Apply(panel);WoodPanelStyle.Apply(saleForm);
        saleWood=new(background){UserInteractionEnabled=false};
        saleForm.AddSubviews(saleWood,saleBody,saleConfirm,saleCancel);saleBody.AddSubviews(saleDetails,saleLotsLabel,saleLots,saleMax,salePrice);
        saleLots.EditingDidBegin+=(_,_)=>SetNeedsLayout();
        saleLots.EditingChanged+=(_,_)=>UpdateSaleSummary();salePrice.EditingChanged+=(_,_)=>UpdateSaleSummary();
        salePrice.EditingDidBegin+=(_,_)=>SetNeedsLayout();
        foreach(var pair in new[]{(saleConfirm,"List item"),(saleCancel,"Cancel"),(saleMax,"Max")})
        {pair.Item1.SetBackgroundImage(button,UIControlState.Normal);pair.Item1.SetTitle(pair.Item2,UIControlState.Normal);EoTypography.StyleAction(pair.Item1,17);}
        saleConfirm.AccessibilityIdentifier="auction-sale-confirm";saleCancel.AccessibilityIdentifier="auction-sale-cancel";
        saleCancel.TouchUpInside+=(_,_)=>CloseSaleForm();
        saleMax.AccessibilityIdentifier="auction-sale-max";
        saleMax.TouchUpInside+=(_,_)=>{saleLots.Text=saleMaxLots.ToString(System.Globalization.CultureInfo.InvariantCulture);UpdateSaleSummary();};
        saleConfirm.TouchUpInside+=(_,_)=>{
            if(!TryLotCount(out var lots) || !TrySalePrice(out _))return;
            var text=salePrice.Text??"";CloseSaleForm();ReviewSale?.Invoke(text,lots);
        };
        Hidden=true;AccessibilityViewIsModal=true;AccessibilityIdentifier="auction-market";wood=new(background);
        AddSubview(panel);panel.AddSubviews(wood,title,browse,sell,own,collect,marketBody,search,close,saleForm);
        marketBody.AddSubviews(query,status,list);
        query.EditingDidBegin+=(_,_)=>SetNeedsLayout();
        foreach(var (b,text,id) in new[]{(browse,"Browse","auction-browse"),(sell,"Sell","auction-sell"),(own,"Yours","auction-own"),(collect,"Collect","auction-collect"),(search,"Search","auction-search"),(close,"Close","auction-close")})
        {b.SetBackgroundImage(button,UIControlState.Normal);b.SetTitle(text,UIControlState.Normal);b.SetTitleColor(UIColor.FromRGB(245,225,178),UIControlState.Normal);EoTypography.StyleAction(b,17);b.TitleLabel.AdjustsFontSizeToFitWidth=true;b.TitleLabel.MinimumScaleFactor=.7f;b.AccessibilityIdentifier=id;}
        browse.TouchUpInside+=(_,_)=>SelectPage(AuctionMarketPage.Browse);collect.TouchUpInside+=(_,_)=>SelectPage(AuctionMarketPage.Collect);
        sell.TouchUpInside+=(_,_)=>SelectPage(AuctionMarketPage.Sell);own.TouchUpInside+=(_,_)=>SelectPage(AuctionMarketPage.Own);
        own.AccessibilityLabel="My auction listings";
        collect.AddSubview(collectAttention);own.AddSubview(ownAttention);
        close.TouchUpInside+=(_,_)=>Hide();
        void Submit(){query.ResignFirstResponder();if(Page==AuctionMarketPage.Sell)OpenSaleForm();else if(Page==AuctionMarketPage.Browse)Search?.Invoke(query.Text??"");else collectAction?.Invoke();}
        query.EditingChanged+=(_,_)=>
        {
            if(Page==AuctionMarketPage.Browse && !Hidden)QueryChanged?.Invoke(query.Text??"");
        };
        search.TouchUpInside+=(_,_)=>Submit();query.ShouldReturn=_=>{Submit();return false;};
    }
    public void Show(bool collecting=false){Hidden=false;SelectPage(collecting?AuctionMarketPage.Collect:AuctionMarketPage.Browse);}
    public void Show(AuctionMarketPage page){Hidden=false;SelectPage(page);}
    private void SelectPage(AuctionMarketPage page)
    {
        CloseSaleForm();query.ResignFirstResponder();marketBody.ContentOffset=CGPoint.Empty;Page=page;query.Text="";saleItem=0;collectAction=null;
        search.Enabled=page is AuctionMarketPage.Browse or AuctionMarketPage.Sell;
        browse.Selected=page==AuctionMarketPage.Browse;sell.Selected=page==AuctionMarketPage.Sell;
        own.Selected=page==AuctionMarketPage.Own;collect.Selected=Collecting;
        query.Hidden=page!=AuctionMarketPage.Browse;
        query.Placeholder=page==AuctionMarketPage.Sell?"Total lot price in Eons":"Item name or ID";
        query.KeyboardType=page==AuctionMarketPage.Sell?UIKeyboardType.NumberPad:UIKeyboardType.Default;
        query.AccessibilityLabel=query.Placeholder;
        search.SetTitle(page==AuctionMarketPage.Sell?"List item":page==AuctionMarketPage.Browse?"Search":page==AuctionMarketPage.Own?"Collect all":"Collect",UIControlState.Normal);
        SetRows([]);SetStatus(page==AuctionMarketPage.Browse?"Search for an item.":"Loading…");PageChanged?.Invoke(page);SetNeedsLayout();
    }
    internal void FinishSearchInput()=>query.ResignFirstResponder();
    private void OpenSaleForm()
    {
        if(saleItem==0 || catalog.Find(saleItem) is not {} item)
        {SetStatus("Choose an item to list first.");return;}
        if(saleMaxLots<1){SetStatus("You have reached your listing limit.");return;}
        saleName=item.Name;saleLotSize=item.AuctionLotSize;
        ResetSaleForm();
        salePrice.BecomeFirstResponder();
    }
    private bool TryLotCount(out int lots)=>TrySaleNumber(saleLots.Text,out lots) && lots>=1 && lots<=saleMaxLots;
    private bool TrySalePrice(out int price)=>TrySaleNumber(salePrice.Text,out price) && price>=Endless.Apple.Protocol.WorldAuctionSale.MinimumPrice;
    private static bool TrySaleNumber(string? text,out int number)=>int.TryParse(text,System.Globalization.NumberStyles.None,System.Globalization.CultureInfo.InvariantCulture,out number);
    private void ResetSaleForm()
    {
        saleLots.Text="1";salePrice.Text="";saleBody.ContentOffset=CGPoint.Empty;
        saleMax.Enabled=saleMaxLots>1;SetSaleFormVisible(true);UpdateSaleSummary();
    }
    private void UpdateSaleSummary()
    {
        var validLots=TryLotCount(out var lots);
        var validPrice=TrySalePrice(out var price);
        saleDetails.Text=validLots
            ? $"{saleName} · {lots:N0} × {saleLotSize:N0} = {(long)lots*saleLotSize:N0} items\n"+
                (validPrice?$"{(long)price*lots:N0} Eons total before fees":$"At least {Endless.Apple.Protocol.WorldAuctionSale.MinimumPrice} Eons per lot")
            : $"{saleName}\nEnter 1 to {saleMaxLots:N0} lots.";
        saleConfirm.SetTitle(validLots && lots>1?$"List {lots:N0} lots":"List item",UIControlState.Normal);
        saleConfirm.Enabled=validLots && validPrice;
        SetNeedsLayout();
    }
    private void SetSaleFormVisible(bool visible)
    {
        saleForm.Hidden=!visible;marketBody.Hidden=search.Hidden=close.Hidden=visible;
        if(visible)panel.BringSubviewToFront(saleForm);
    }
    private void CloseSaleForm(){salePrice.ResignFirstResponder();saleLots.ResignFirstResponder();SetSaleFormVisible(false);}
    internal void SetCollectionAttention(bool gifts,bool proceeds)
    {
        collectAttention.Hidden=!gifts;ownAttention.Hidden=!proceeds;
        collect.AccessibilityValue=gifts?"Items available to collect":null;
        own.AccessibilityValue=proceeds?"Sale proceeds available to collect":null;
    }
    internal void SetAttentionBrightness(nfloat alpha)
    {collectAttention.Alpha=ownAttention.Alpha=alpha;}
    public void SetSaleItem(int itemId,int maxLots=0)
    {
        saleItem=itemId;saleMaxLots=maxLots;
        for(var i=0;i<rows.Count;i++)
        {
            var row=rows[i];var sold=rowValues[i].Sold;
            row.Selected=Page==AuctionMarketPage.Sell && row.Tag==itemId;
            row.BackgroundColor=row.Selected?UIColor.FromRGB(83,60,30):sold?UIColor.FromRGB(103,82,43):UIColor.Clear;
            row.AccessibilityValue=row.Selected?"Selected for sale":sold?"Sold — proceeds ready to collect":null;
        }
    }
    internal void SetCollectAction(Action? action)
    {
        collectAction=action;
        if(Page is AuctionMarketPage.Collect or AuctionMarketPage.Own)search.Enabled=!busyState && action is not null;
    }
    internal void SetBusy(bool busy)
    {
        if(busyState==busy)return;
        busyState=busy;list.UserInteractionEnabled=!busy;
        search.Enabled=!busy && (Page is AuctionMarketPage.Browse or AuctionMarketPage.Sell || collectAction is not null);
    }
    public void SetStatus(string text){if(status.Text==text)return;status.Text=text;SetNeedsLayout();}
    public void SetRows(IReadOnlyList<AuctionMarketRow> values)
    {
        SetCollectAction(null);
        var same=values.Count==rowValues.Count && values.Select((v,i)=>v.Text==rowValues[i].Text && v.ItemId==rowValues[i].ItemId && v.Sold==rowValues[i].Sold && (v.Select is null)==(rowValues[i].Select is null)).All(x=>x);
        rowValues=values;
        if(same)return;
        var offset=marketBody.ContentOffset;
        foreach(var row in rows){row.RemoveFromSuperview();row.Dispose();}rows.Clear();
        foreach(var value in values)
        {
            var row=new UIButton(UIButtonType.System){Tag=value.ItemId,HorizontalAlignment=UIControlContentHorizontalAlignment.Left,Enabled=value.Select is not null};
            row.SetTitle(value.Text,UIControlState.Normal);row.SetTitleColor(UIColor.FromRGB(245,225,178),UIControlState.Normal);row.SetTitleColor(UIColor.FromRGB(190,175,144),UIControlState.Disabled);
            if(itemArt.Get(value.ItemId) is {} image)
            {
                var icon=new UIImageView(image){ContentMode=UIViewContentMode.ScaleAspectFit,UserInteractionEnabled=false,Tag=71};
                icon.Layer.MinificationFilter=icon.Layer.MagnificationFilter=CoreAnimation.CALayer.FilterNearest;
                row.AddSubview(icon);row.ContentEdgeInsets=new UIEdgeInsets(0,62,0,0);
            }
            row.TitleLabel!.Font=EoTypography.Body(16);row.TitleLabel.Lines=3;row.AccessibilityIdentifier=$"auction-row-{rows.Count}";
            var index=rows.Count;
            row.TouchUpInside+=(_,_)=>rowValues[index].Select?.Invoke();list.AddSubview(row);rows.Add(row);
        }
        SetSaleItem(saleItem,saleMaxLots);marketBody.ContentOffset=values.Count==0?CGPoint.Empty:offset;SetNeedsLayout();
    }
#if DEBUG
    internal void PreviewOwn()=>SelectPage(AuctionMarketPage.Own);
    internal void PreviewSale(string details)
    {
        Hidden=false;saleName=details;saleLotSize=10;saleMaxLots=10;
        ResetSaleForm();
    }
    internal void PreviewFocus(bool sale)
    {if(sale)salePrice.BecomeFirstResponder();else query.BecomeFirstResponder();SetNeedsLayout();LayoutIfNeeded();}
    internal void VerifyPreviewLayout()
    {
        SetNeedsLayout();LayoutIfNeeded();
        var availableBottom=Math.Min(Bounds.Height-SafeAreaInsets.Bottom-12,KeyboardTop-12);
        if(panel.Frame.Top<SafeAreaInsets.Top+11.5f || panel.Frame.Bottom>availableBottom+.5f ||
            !panel.Bounds.Contains(search.Frame) || !panel.Bounds.Contains(close.Frame) ||
            marketBody.Frame.IntersectsWith(search.Frame) || marketBody.Frame.IntersectsWith(close.Frame) ||
            search.Bounds.Height<44 || close.Bounds.Height<44 || query.Bounds.Height<44 ||
            marketBody.ContentSize.Height<list.Frame.Bottom || list.ScrollEnabled || list.Frame.Height<rows.Count*78)
            throw new InvalidOperationException("Auction content overlaps its fixed actions or available keyboard area.");
        if(rowValues.Any(v=>v.Sold) && rows.Where((r,i)=>rowValues[i].Sold).Any(r=>r.BackgroundColor==UIColor.Clear || r.AccessibilityValue is null))
            throw new InvalidOperationException("Sold listings lack visible and accessible distinction.");
        if(!ownAttention.Hidden && (ownAttention.Frame!=own.Bounds || ownAttention.Alpha<=0))
            throw new InvalidOperationException("Proceeds attention is not visible on Yours.");
        var tabFrames=new[]{browse.Frame,sell.Frame,own.Frame,collect.Frame};
        var previousOffset=marketBody.ContentOffset;
        marketBody.ContentOffset=new CGPoint(0,120);
        if(new[]{browse,sell,own,collect}.Where((tab,i)=>tab.Superview!=panel || tab.Frame!=tabFrames[i] || tab.Frame.Bottom>marketBody.Frame.Top).Any())
            throw new InvalidOperationException("Auction tabs move with scroll content.");
        marketBody.ContentOffset=previousOffset;
        if(!saleForm.Hidden && (!panel.Bounds.Contains(saleForm.Frame) ||
            !saleForm.Bounds.Contains(saleConfirm.Frame) || !saleForm.Bounds.Contains(saleCancel.Frame) ||
            saleBody.Frame.IntersectsWith(saleConfirm.Frame) || saleBody.Frame.IntersectsWith(saleCancel.Frame) ||
            saleConfirm.Bounds.Height<44 || saleCancel.Bounds.Height<44 || salePrice.Bounds.Height<44 ||
            saleBody.ContentSize.Height<salePrice.Frame.Bottom || saleLots.Frame.IntersectsWith(saleMax.Frame) ||
            saleMax.Frame.Right>saleBody.Bounds.Width || saleMax.Bounds.Height<44))
            throw new InvalidOperationException("Auction sale content overlaps its fixed actions or frame.");
    }
#endif
    protected override void Dispose(bool disposing){if(disposing)itemArt.Dispose();base.Dispose(disposing);}
    public void Hide(){CloseSaleForm();query.ResignFirstResponder();Hidden=true;SetRows([]);Closed?.Invoke();}
    public override void LayoutSubviews()
    {
        base.LayoutSubviews();if(Hidden)return;
        var w=Math.Min(430,Bounds.Width-28);var top=SafeAreaInsets.Top+12;var bottom=Math.Min(Bounds.Height-SafeAreaInsets.Bottom-12,KeyboardTop-12);
        var h=Math.Max(0,Math.Min(600,bottom-top));panel.Frame=new CGRect((Bounds.Width-w)/2,top+(bottom-top-h)/2,w,h);wood.Frame=panel.Bounds;
        // The footer remains reachable while the keyboard reduces the viewport.
        // Navigation stays fixed; only fields/status/results belong to the scroll body.
        marketBody.Frame=new CGRect(14,100,w-28,Math.Max(0,h-168));
        var bodyWidth=marketBody.Bounds.Width;
        title.Frame=new CGRect(14,12,bodyWidth,30);
        var tabs=new[]{browse,sell,own,collect};var tabWidth=(bodyWidth-18)/4;
        for(var i=0;i<tabs.Length;i++)tabs[i].Frame=new CGRect(14+i*(tabWidth+6),48,tabWidth,44);
        collectAttention.Frame=collect.Bounds;ownAttention.Frame=own.Bounds;
        query.Frame=new CGRect(0,0,bodyWidth,44);
        var statusTop=query.Hidden?0:52;
        var statusHeight=Math.Max(24,status.SizeThatFits(new CGSize(bodyWidth,nfloat.MaxValue)).Height);
        status.Frame=new CGRect(0,statusTop,bodyWidth,statusHeight);
        var listTop=status.Frame.Bottom+8;
        var minimumList=Math.Max(78,rows.Count*78);
        list.Frame=new CGRect(0,listTop,bodyWidth,Math.Max(minimumList,marketBody.Bounds.Height-listTop));
        marketBody.ContentSize=new CGSize(bodyWidth,list.Frame.Bottom);
        if(query.IsFirstResponder)marketBody.ScrollRectToVisible(query.Frame.Inset(0,-4),false);

        var saleHeight=Math.Max(0,Math.Min(270,h-24));
        saleForm.Frame=new CGRect(12,(h-saleHeight)/2,w-24,saleHeight);saleWood.Frame=saleForm.Bounds;
        var saleWidth=saleForm.Bounds.Width;
        saleBody.Frame=new CGRect(14,12,saleWidth-28,Math.Max(0,saleHeight-80));
        var detailsHeight=Math.Max(44,saleDetails.SizeThatFits(new CGSize(saleBody.Bounds.Width,nfloat.MaxValue)).Height);
        saleDetails.Frame=new CGRect(0,0,saleBody.Bounds.Width,detailsHeight);
        var lotsTop=saleDetails.Frame.Bottom+8;
        saleLotsLabel.Frame=new CGRect(0,lotsTop,48,44);
        saleLots.Frame=new CGRect(52,lotsTop,saleBody.Bounds.Width-122,44);
        saleMax.Frame=new CGRect(saleBody.Bounds.Width-62,lotsTop,62,44);
        salePrice.Frame=new CGRect(0,lotsTop+52,saleBody.Bounds.Width,44);
        saleBody.ContentSize=new CGSize(saleBody.Bounds.Width,salePrice.Frame.Bottom+8);
        if(salePrice.IsFirstResponder || saleLots.IsFirstResponder)
            saleBody.ScrollRectToVisible((salePrice.IsFirstResponder?salePrice.Frame:saleLots.Frame).Inset(0,-4),false);
        saleConfirm.Frame=new CGRect(14,saleHeight-56,(saleWidth-42)/2,44);
        saleCancel.Frame=new CGRect(saleWidth/2+7,saleHeight-56,(saleWidth-42)/2,44);
        for(var i=0;i<rows.Count;i++)
        {
            rows[i].Frame=new CGRect(10,i*78,list.Bounds.Width-20,78);
            if(rows[i].ViewWithTag(71) is UIImageView icon && icon.Image is {} image)
            {
                var scale=Math.Min(1,Math.Min(52/image.Size.Width,64/image.Size.Height));
                icon.Frame=new CGRect((52-image.Size.Width*scale)/2,(78-image.Size.Height*scale)/2,image.Size.Width*scale,image.Size.Height*scale);
            }
        }
        list.ContentSize=new CGSize(list.Bounds.Width,rows.Count*78);
        search.Frame=new CGRect(14,h-56,(w-42)/2,44);close.Frame=new CGRect(w/2+7,h-56,(w-42)/2,44);
    }
}

#endif
