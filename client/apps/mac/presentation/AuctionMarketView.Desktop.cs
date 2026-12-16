#if MACCATALYST
using CoreAnimation;
using CoreGraphics;
using Foundation;
using UIKit;
using Endless.Apple.World;

namespace Endless.Apple.iOS;

/// <summary>Official484×290 auction board; session/controller retain all transaction ownership.</summary>
internal sealed class AuctionMarketView:UIView
{
    private readonly UIView canvas=new(){Bounds=new CGRect(0,0,484,290)};
    private readonly UIImage background,plaque;
    private readonly UIButton mode=new HudButton(),filter=new HudButton(),action=new HudButton(),close=new HudButton();
    private readonly UITextField query=new(){Font=EoTypography.Body(13),TextColor=UIColor.FromRGB(243,227,196),
        AutocorrectionType=UITextAutocorrectionType.No,AutocapitalizationType=UITextAutocapitalizationType.None,
        ReturnKeyType=UIReturnKeyType.Search,AccessibilityIdentifier="auction-query"};
    private readonly UILabel status=new(){Font=EoTypography.Body(12),TextColor=UIColor.FromRGB(243,227,196),Lines=2,
        AccessibilityIdentifier="auction-status"};
    private readonly UITableView table=new(){RowHeight=37,BackgroundColor=UIColor.Clear,SeparatorStyle=UITableViewCellSeparatorStyle.None};
    private readonly UIView saleSlot=new(){Frame=new CGRect(25,58,65,67),UserInteractionEnabled=false};
    private readonly UIImageView saleIcon=new(){ContentMode=UIViewContentMode.ScaleAspectFit,UserInteractionEnabled=false};
    private readonly UILabel saleHint=new(){Font=EoTypography.Body(11),TextAlignment=UITextAlignment.Center,
        Lines=2,Text="Drop item",TextColor=UIColor.FromRGB(243,227,196)};
    private readonly InventoryItemArt icons;
    internal Func<CGPoint,bool>? InventoryPassThrough {get;set;}
    internal bool CanDropSale=>!Hidden && Page==AuctionMarketPage.Sell;
    internal bool IsSaleDropPoint(CGPoint point)=>CanDropSale && Window is {} window &&
        saleSlot.Bounds.Contains(saleSlot.ConvertPointFromView(point,window));
    internal void SetSaleItem(int itemId)
    {
        saleIcon.Image=icons.Get(itemId);
        saleHint.Hidden=saleIcon.Image is not null;
    }
    public override UIView? HitTest(CGPoint point,UIEvent? uievent)
    {
        var hit=base.HitTest(point,uievent);
        return hit==this && CanDropSale && InventoryPassThrough?.Invoke(point)==true?null:hit;
    }
#if DEBUG
    internal CGPoint SaleDropCenter()=>saleSlot.ConvertPointToView(new CGPoint(32,33),Window);
    internal bool SaleItemVisible=>saleIcon.Image is not null;
#endif
    private readonly MarketRows source;
    private CGPoint origin=new(77,16),dragOrigin;
    // Ordered type names from the original73bd64 constructor. Blank entries
    // are intentionally omitted from the desktop type selector, not renumbered.
    private static readonly string[] categoryNames=["General","Core","","Potion","Teleport","Transform","Exp Reward","Skill Book",
        "Reset","Key","Weapon","Shield/Back","Armor","Hat","Boots","Gloves","Accessory","Belt","Necklace","Ring","Bracelet","Bracer",
        "Costume","Coshat","Wings","Buddy Up","Buddy Down","Mount","","","Hairdye","Hairtool","Cure","Input","Visual","Audio",
        "Speaker","Fireworks","Explosive","Revive","Stimpack","Knowledge","Ticket","Beverage","Effect","","Debuff","Buff"];
    public Action<string>? Search;
    public Action<int>? CategoryRequested;
    public int? SelectedCategory {get;private set;}
    public Action<AuctionMarketPage>? PageChanged;
    public Action<string>? ReviewSale;
    public event Action? Closed;
    public AuctionMarketPage Page {get;private set;}
    public bool Collecting=>Page==AuctionMarketPage.Collect;
    public nfloat KeyboardTop {get;set;}=nfloat.MaxValue;
    public AuctionMarketView(UIImage unusedBackground,UIImage unusedButton,string root,ItemCatalog catalog)
    {
        var art=new DesktopHudArt(root);
        // Current43704e loads resource185: original gfx002/85.740e70 gives484×290;
        // 73bd64 sets(77,16), and73f4f0 indexes the native37px rows.
        background=art.Crop(85,0,0,484,290);plaque=art.Button();icons=new(root,catalog);
        source=new(icons);table.Source=source;
        Hidden=true;AccessibilityViewIsModal=true;AccessibilityIdentifier="auction-market";
        var wood=new UIImageView(background){Frame=canvas.Bounds};
        wood.Layer.MinificationFilter=wood.Layer.MagnificationFilter=CALayer.FilterNearest;
        AddSubview(canvas);canvas.AddSubview(wood);
        foreach(var b in new[]{mode,filter,action,close})
        {b.TitleLabel!.Font=EoTypography.Body(13);b.SetTitleColor(status.TextColor,UIControlState.Normal);}
        filter.TitleLabel!.Font=EoTypography.Body(12);
        mode.AccessibilityIdentifier="auction-mode";mode.HorizontalAlignment=UIControlContentHorizontalAlignment.Left;
        mode.ShowsMenuAsPrimaryAction=true;
        filter.AccessibilityIdentifier="auction-search";action.AccessibilityIdentifier="auction-review";close.AccessibilityIdentifier="auction-close";
        action.SetBackgroundImage(plaque,UIControlState.Normal);close.SetBackgroundImage(plaque,UIControlState.Normal);
        close.SetTitle("Close",UIControlState.Normal);close.TouchUpInside+=(_,_)=>Hide();
        // The original third field is +0; 73f4f0 explicitly reports that this
        // additional item filter was not implemented. It is not the type search.
        filter.SetTitle("+0",UIControlState.Normal);filter.AccessibilityLabel="Additional item filters";
        filter.TouchUpInside+=(_,_)=>SetStatus("Additional item filters are not available.");
        action.TouchUpInside+=(_,_)=>Submit();query.EditingChanged+=(_,_)=>UpdateActionTitle();
        query.ShouldReturn=_=>{Submit();return false;};
        var drag=new UIView{Frame=new CGRect(0,0,484,9)};
        drag.AddGestureRecognizer(new UIPanGestureRecognizer(g=>
        {
            var delta=g.TranslationInView(this);
            if(g.State==UIGestureRecognizerState.Began)dragOrigin=origin;
            origin=new CGPoint(Math.Clamp(dragOrigin.X+delta.X*640/Bounds.Width,0,156),
                Math.Clamp(dragOrigin.Y+delta.Y*480/Bounds.Height,0,190));SetNeedsLayout();
        }));
        saleSlot.Layer.BorderWidth=1;
        saleSlot.Layer.BorderColor=UIColor.FromRGB(142,109,68).CGColor;
        saleSlot.BackgroundColor=UIColor.FromRGB(50,38,24);
        saleIcon.Frame=new CGRect(12,10,41,47);
        saleIcon.Layer.MagnificationFilter=CoreAnimation.CALayer.FilterNearest;
        saleHint.Frame=saleSlot.Bounds;
        saleSlot.AddSubviews(saleIcon,saleHint);
        canvas.AddSubviews(drag,mode,query,filter,table,status,action,close,saleSlot);
    }
    private static string Title(AuctionMarketPage page)=>page switch
    {AuctionMarketPage.Sell=>"Sell an item",AuctionMarketPage.Own=>"My Auctions",AuctionMarketPage.Collect=>"Gift Box",_=>"Recent Auctions"};
    private void Submit()
    {
        query.ResignFirstResponder();
        if(Page==AuctionMarketPage.Sell)ReviewSale?.Invoke(query.Text??"");
        else if(Page==AuctionMarketPage.Browse)Search?.Invoke(query.Text??"");
        else PageChanged?.Invoke(Page);
    }
    public void Show(bool collecting=false)=>Show(collecting?AuctionMarketPage.Collect:AuctionMarketPage.Browse);
    public void Show(AuctionMarketPage page){Hidden=false;SelectPage(page);}
    private void SelectPage(AuctionMarketPage page)
    {
        query.ResignFirstResponder();Page=page;SelectedCategory=null;query.Text="";UpdateModeMenu();
        saleSlot.Hidden=page!=AuctionMarketPage.Sell;
        SetSaleItem(0);
        query.Hidden=page is AuctionMarketPage.Own or AuctionMarketPage.Collect;
        query.Placeholder=page==AuctionMarketPage.Sell?"Total lot price in Eons":"Item name or ID";
        query.AccessibilityLabel=query.Placeholder;
        query.KeyboardType=page==AuctionMarketPage.Sell?UIKeyboardType.NumberPad:UIKeyboardType.Default;
        UpdateActionTitle();SetRows([]);SetStatus("Loading…");PageChanged?.Invoke(page);SetNeedsLayout();
    }
    private void UpdateActionTitle()=>action.SetTitle(Page==AuctionMarketPage.Sell?"Review":
        Page==AuctionMarketPage.Browse && !string.IsNullOrWhiteSpace(query.Text)?"Search":"Refresh",UIControlState.Normal);
    private void UpdateModeMenu()
    {
        mode.SetTitle(SelectedCategory is {} selected?categoryNames[selected]:Title(Page),UIControlState.Normal);
        var choices=Enum.GetValues<AuctionMarketPage>().Select(value=>
        {
            var item=UIAction.Create(Title(value),null,null,_=>SelectPage(value));
            item.State=value==Page && SelectedCategory is null?UIMenuElementState.On:UIMenuElementState.Off;return (UIMenuElement)item;
        }).ToList();
        if(Page==AuctionMarketPage.Browse)
        {
            var types=Enumerable.Range(0,categoryNames.Length).Where(index=>categoryNames[index].Length>0).Select(index=>
            {
                var item=UIAction.Create(categoryNames[index],null,null,_=>SelectCategory(index));
                item.State=index==SelectedCategory?UIMenuElementState.On:UIMenuElementState.Off;return (UIMenuElement)item;
            }).ToArray();
            choices.Add(UIMenu.Create("Filter type",null,null,default,types));
        }
        mode.Menu=UIMenu.Create(choices.ToArray());
    }
    internal void ShowItemFilter(string name,int category)
    {
        query.Text=name;SelectedCategory=category>=0 && category<categoryNames.Length && categoryNames[category].Length>0?category:null;
        UpdateActionTitle();UpdateModeMenu();
    }
    private void SelectCategory(int category)
    {
        query.ResignFirstResponder();query.Text="";SelectedCategory=category;
        UpdateActionTitle();UpdateModeMenu();CategoryRequested?.Invoke(category);
    }
    public void SetRows(IReadOnlyList<AuctionMarketRow> values)
    {source.Rows=values;table.ReloadData();table.ContentOffset=CGPoint.Empty;}
    public void SetStatus(string text)=>status.Text=text;
    public void Hide(){query.ResignFirstResponder();Hidden=true;SetRows([]);Closed?.Invoke();}
    public override void LayoutSubviews()
    {
        base.LayoutSubviews();if(Hidden)return;
        var sx=Bounds.Width/640;var sy=Bounds.Height/480;
        canvas.Transform=CGAffineTransform.MakeScale(sx,sy);canvas.Center=new CGPoint((origin.X+242)*sx,(origin.Y+145)*sy);
        mode.Frame=new CGRect(16,10,145,25);query.Frame=new CGRect(207,10,146,25);filter.Frame=new CGRect(400,10,46,25);
        table.Frame=Page==AuctionMarketPage.Sell?new CGRect(99,44,348,198):new CGRect(16,44,431,198);status.Frame=new CGRect(16,249,301,31);
        action.Frame=new CGRect(320,252,72,27);close.Frame=new CGRect(397,252,70,27);
    }
    protected override void Dispose(bool disposing)
    {if(disposing){table.Source=null;source.Dispose();icons.Dispose();background.Dispose();plaque.Dispose();}base.Dispose(disposing);}
    private sealed class MarketRows(InventoryItemArt icons):UITableViewSource
    {
        internal IReadOnlyList<AuctionMarketRow> Rows=[];
#if DEBUG
        internal int CreatedCells {get;private set;}
#endif
        public override nint RowsInSection(UITableView view,nint section)=>Rows.Count;
        public override UITableViewCell GetCell(UITableView view,NSIndexPath path)
        {
            if(view.DequeueReusableCell("market") is not MarketCell cell)
            {
                cell=new MarketCell();
#if DEBUG
                CreatedCells++;
#endif
            }
            cell.Set(Rows[path.Row],icons);cell.AccessibilityIdentifier=$"auction-row-{path.Row}";return cell;
        }
        public override void RowSelected(UITableView view,NSIndexPath path)
        {view.DeselectRow(path,false);if(path.Row<Rows.Count)Rows[path.Row].Select?.Invoke();}
    }
    private sealed class MarketCell:UITableViewCell
    {
        private readonly UIImageView icon=new(){ContentMode=UIViewContentMode.ScaleAspectFit};
        private readonly UILabel text=new(){Font=EoTypography.Body(13),TextColor=UIColor.FromRGB(243,227,196)};
        private readonly UILabel detail=new(){Font=EoTypography.Body(12),TextColor=UIColor.FromRGB(209,190,151)};
        private readonly UILabel time=new(){Font=EoTypography.Body(11),TextColor=UIColor.FromRGB(225,198,147),TextAlignment=UITextAlignment.Right};
        internal MarketCell():base(UITableViewCellStyle.Default,"market")
        {
            BackgroundColor=UIColor.Clear;SelectedBackgroundView=new UIView{BackgroundColor=UIColor.FromRGBA(169,130,67,65)};
            icon.Layer.MinificationFilter=icon.Layer.MagnificationFilter=CALayer.FilterNearest;
            ContentView.AddSubviews(icon,text,detail,time);
        }
        internal void Set(AuctionMarketRow row,InventoryItemArt images)
        {
            var line=row.Text.IndexOf('\n');text.Text=line<0?row.Text:row.Text[..line];
            detail.Text=line<0?null:row.Text[(line+1)..];detail.Hidden=line<0;time.Text=row.TimeText;time.Hidden=row.TimeText is null;
            icon.Image=images.Get(row.ItemId);SelectionStyle=row.Select is null?UITableViewCellSelectionStyle.None:UITableViewCellSelectionStyle.Default;
            UserInteractionEnabled=row.Select is not null;AccessibilityLabel=row.Text;
        }
        public override void LayoutSubviews()
        {
            base.LayoutSubviews();var width=Math.Max(1,ContentView.Bounds.Width-45);
            var timeWidth=time.Hidden?0:78;
            icon.Frame=new CGRect(1,3,30,31);text.Frame=new CGRect(39,1,width-(detail.Hidden?timeWidth:0),detail.Hidden?35:17);
            detail.Frame=new CGRect(39,18,width-timeWidth,17);time.Frame=new CGRect(39+width-timeWidth,detail.Hidden?1:18,timeWidth,detail.Hidden?35:17);
        }
    }
#if DEBUG
    internal void VerifyPreview(string name)
    {
        void Capture(string suffix)
        {
            SetNeedsLayout();LayoutIfNeeded();table.LayoutIfNeeded();
            if(!Bounds.Contains(canvas.Frame) || table.Frame.IntersectsWith(close.Frame) || filter.Frame.IntersectsWith(query.Frame))
                throw new InvalidOperationException("Market controls overlap or leave the window.");
            using var renderer=new UIGraphicsImageRenderer(Bounds.Size);
            using var image=renderer.CreateImage(_=>DrawViewHierarchy(Bounds,true));using var png=image.AsPNG();
            File.WriteAllBytes($"/tmp/mac-market-{name}-{suffix}.png",png!.ToArray());
        }
        Capture("normal");Bounds=new CGRect(0,0,640,400);Capture("compact");
        var original=source.Rows;
        if(original.Count>0)
        {
            var before=source.CreatedCells;
            SetRows(Enumerable.Repeat(original[0],5000).ToArray());table.LayoutIfNeeded();
            table.ContentOffset=new CGPoint(0,Math.Max(0,table.ContentSize.Height-table.Bounds.Height));Capture("scrolled");
            var created=source.CreatedCells-before;
            if(table.VisibleCells.Length>8 || created>16)throw new InvalidOperationException("Market allocated nonvisible rows.");
            Console.WriteLine($"Market {name}: 5,000 rows, {created} newly allocated cells through end-to-end scroll.");
            SetRows(original);
        }
        if(Page==AuctionMarketPage.Browse)
        {
            SelectCategory(19);SetRows([new("Airguard Ring ×1\n1,200 Eons total · Preview Seller",null,1963,"1d 04h 40m")]);
            SetStatus("Preview type filter · Ring");Capture("category");
        }
    }
#endif
}
#endif
