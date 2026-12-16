using CoreGraphics;
using UIKit;
using Endless.Apple.Protocol;
using Endless.Apple.World;

namespace Endless.Apple.iOS;

/// <summary>Desktop shop board adapted to touch: choose a category, item and quantity.</summary>
internal sealed partial class ShopView : UIView
{
    private readonly UIView panel=new();
    private readonly UILabel title=Label(16.5f),balance=Label(13.5f),detail=Label(15),quantity=Label(16.5f);
    private readonly UIScrollView scroll=new();
    private readonly UIButton back=new HudButton(),confirm=new HudButton(),minus=new HudButton(),plus=new HudButton();
    private readonly UISlider sellQuantity=new(){MinValue=1,MaxValue=1,MinimumTrackTintColor=UIColor.FromRGB(211,166,76),MaximumTrackTintColor=UIColor.FromRGB(65,46,23),ThumbTintColor=UIColor.FromRGB(245,225,178),AccessibilityIdentifier="shop-sell-quantity",AccessibilityLabel="Quantity to sell"};
    private readonly UIButton closeWindow;
#if !MACCATALYST
    private readonly UIImage wood;
#endif
    private readonly UIImage button,control;
    private readonly ItemCatalog catalog;
    private readonly InventoryItemArt icons;
    private readonly UIImageView frame;
    private readonly List<(UIButton Button,UILabel Label,UIImageView Icon)> rows=[];
    private UIButton? activeRow;
    private static readonly UIColor ActiveRowColor=UIColor.FromRGB(99,73,30);
    private WorldShop? shop;
    private WorldInventory? inventory;
    private string? status;
    private bool pending;
    private enum ShopPage { Menu, Buy, Sell, Recipes }
    private ShopPage page;
    private ItemDescriptor? selected;
    private int amount=1,price,limit;
    private int? selectedRecipe;
    public event Action? Dismissed;
    public event Action<int>? CraftRequested;
    public event Action<bool,ItemDescriptor,int>? TradeRequested;
    private static UILabel Label(nfloat size)=>new(){Font=EoTypography.Body(size),TextColor=UIColor.FromRGB(245,225,178),Lines=0};
    public ShopView(string root,ItemCatalog catalog)
    {
        this.catalog=catalog;icons=new(root,catalog);
        Hidden=true;AccessibilityViewIsModal=true;AccessibilityIdentifier="npc-shop";
        button=new DesktopHudArt(root).Button();control=new DesktopHudArt(root).ControlButton();
#if MACCATALYST
        desktopArt=new DesktopHudArt(root);desktopRoot=root;
#else
        wood=new DesktopLoginArt(root).CleanPanel();
#endif
        closeWindow=WindowCloseButton.Create(control,"shop-close","Close shop",Dismiss);
        PanelOutsideDismiss.Install(this,closeWindow);
        panel.BackgroundColor=UIColor.FromRGB(145,108,48);
        panel.AccessibilityIdentifier="shop-panel";
        WoodPanelStyle.Apply(panel);panel.ClipsToBounds=true;
        frame=new UIImageView{UserInteractionEnabled=false};
#if !MACCATALYST
        frame.Image=wood;
#endif
        frame.Layer.MagnificationFilter=CoreAnimation.CALayer.FilterNearest;
        panel.AddSubview(frame);AddSubview(panel);
        foreach(var well in new UIView[]{title,scroll})
        {well.BackgroundColor=UIColor.FromRGB(49,38,22);well.Layer.BorderWidth=1;well.Layer.BorderColor=UIColor.FromRGB(164,126,62).CGColor;}
        panel.AddSubviews(title,balance,scroll,detail,quantity,minus,plus,sellQuantity,back,confirm,closeWindow);
        foreach(var b in new[]{back,confirm,minus,plus})
        {b.SetBackgroundImage(b==minus||b==plus?control:button,UIControlState.Normal);b.SetTitleColor(UIColor.FromRGB(245,225,178),UIControlState.Normal);b.TitleLabel!.Font=EoTypography.Body(18);}
#if MACCATALYST
        ConfigureDesktop();
#endif
        detail.AccessibilityIdentifier="shop-detail";quantity.AccessibilityIdentifier="shop-quantity";
        sellQuantity.ValueChanged+=(_,_)=>{status=null;amount=Math.Clamp((int)Math.Round(sellQuantity.Value),1,Math.Max(1,limit));RefreshSelection();};
        minus.SetTitle("−",UIControlState.Normal);plus.SetTitle("+",UIControlState.Normal);quantity.TextAlignment=UITextAlignment.Center;
        minus.TouchUpInside+=(_,_)=>{amount=Math.Max(1,amount-1);RefreshSelection();};
        plus.TouchUpInside+=(_,_)=>{amount=Math.Min(limit,amount+1);RefreshSelection();};
        back.TouchUpInside+=(_,_)=>
        {
            if(page!=ShopPage.Menu && !pending){page=ShopPage.Menu;selected=null;Rebuild();}
            else Dismiss();
        };
        confirm.TouchUpInside+=(_,_)=>
        {
            if(page==ShopPage.Recipes && selectedRecipe is {} recipe)
            {Craft(recipe);return;}
            if(selected is null || pending || amount<1 || amount>limit)return;
            pending=true;RefreshSelection();TradeRequested?.Invoke(page==ShopPage.Buy,selected,amount);
        };
    }
    private void Dismiss()
    {Hidden=true;shop=null;selected=null;selectedRecipe=null;Dismissed?.Invoke();}
    public void Update(WorldShop? value,WorldInventory? items,string? message,bool waiting)
    {
        if(Hidden && value is null && message is null)return;
        if(ReferenceEquals(value,shop) && ReferenceEquals(items,inventory) && status==message && pending==waiting)return;
        var changed=!ReferenceEquals(value,shop);
        shop=value;inventory=items;status=message;pending=waiting;
        Hidden=value is null && message is null;
        if(changed){page=ShopPage.Menu;selected=null;selectedRecipe=null;amount=1;}
        if(!Hidden)Rebuild();
    }
#if MACCATALYST && DEBUG
    internal void MeasureRowSelection()
    {
        const int iterations=100;
        var offers=Enumerable.Range(20,64).Select(id=>new ShopItem(id,50,20,10)).ToArray();
        Update(new WorldShop(12,0,"Merchant benchmark",offers,[]),new WorldInventory(10,70,[new(1,5000)]),null,false);
        rows[0].Button.SendActionForControlEvents(UIControlEvent.TouchUpInside);
        void SelectRow(int i)=>rows[i%2].Button.SendActionForControlEvents(UIControlEvent.TouchUpInside);
        for(var i=0;i<10;i++)SelectRow(i);
        var allocated=GC.GetAllocatedBytesForCurrentThread();
        var started=System.Diagnostics.Stopwatch.GetTimestamp();
        for(var i=0;i<iterations;i++)SelectRow(i);
        var duration=System.Diagnostics.Stopwatch.GetElapsedTime(started);
        var bytes=GC.GetAllocatedBytesForCurrentThread()-allocated;
        if(selected?.ItemId!=21 || amount!=1 || limit!=10 || rows.Count!=64)
            throw new InvalidOperationException("Merchant selection benchmark did not reach the expected offer.");
        Console.WriteLine($"Merchant selection benchmark: {iterations} selections, {bytes} allocated bytes, {duration.TotalMilliseconds:F2} ms.");
    }
#endif
    internal void PreviewPage(bool sell)
    {
        page=sell?ShopPage.Sell:ShopPage.Buy;selected=null;Rebuild();
        if(rows.Count>0)rows[0].Button.SendActionForControlEvents(UIControlEvent.TouchUpInside);
    }
    private string Name(int id)=>catalog.Find(id)?.Name??"Unknown item";
    private string Stats(int id)=>catalog.Find(id)?.BaseStatsText is {Length:>0} value?"\nBase stats · "+value:"";
    private void Rebuild()
    {
        activeRow=null;
        foreach(var row in rows){row.Button.RemoveFromSuperview();row.Button.Dispose();}rows.Clear();
        title.Text="  "+(shop?.Name??"Shop");
        balance.Text=inventory is null?"Inventory unavailable":$"{Name(1)} {inventory.Entries.Where(e=>e.ItemId==1).Sum(e=>(long)e.Amount):N0}   Weight {inventory.Weight}/{inventory.Capacity}";
#if MACCATALYST
        back.SetAttributedTitle(EoTypography.Title(page==ShopPage.Menu?"Cancel":pending?"Close":"Back",13),UIControlState.Normal);
#else
        back.SetAttributedTitle(EoTypography.Title(page==ShopPage.Menu||pending?"Close":"Back",18),UIControlState.Normal);
#endif
        if(shop is {} value)
        {
            IReadOnlyList<(InventoryEntry Entry,ShopItem Offer)> sellable=page is ShopPage.Menu or ShopPage.Sell
                ?value.SellableEntries(inventory,id=>catalog.Find(id)?.GeneralSellPrice??0):[];
            if(page==ShopPage.Menu)
            {
                var buyCount=value.Items.Count(x=>x.BuyPrice>0);
                AddRow($"Buy items\n{buyCount} {(buyCount==1?"item":"items")} in store",0,()=>{page=ShopPage.Buy;selected=null;Rebuild();});
                AddRow(inventory is null?"Sell items\nInventory unavailable":$"Sell items\n{sellable.Count} item {(sellable.Count==1?"stack":"stacks")} to sell",0,()=>{page=ShopPage.Sell;selected=null;Rebuild();});
                if(value.Recipes.Count>0)AddRow($"Craft items\n{value.Recipes.Count} recipes",0,()=>{page=ShopPage.Recipes;selected=null;Rebuild();});
            }
            else if(page==ShopPage.Buy)
            {
                foreach(var item in value.Items.Where(x=>x.BuyPrice>0))
                {
                    var id=ItemDescriptor.Parse([..EoWire.Number(item.ItemId,2),1,1,1,1,1,1,1,1]);
                    AddRow($"{Name(item.ItemId)}\n{item.BuyPrice:N0} {Name(1)} each{Stats(item.ItemId)}",item.ItemId,()=>Select(id,item.BuyPrice,item.Limit),id==selected);
                }
            }
            else if(page==ShopPage.Sell && inventory is not null)
            {
                foreach(var (entry,offer) in sellable)
                {
                    AddRow($"{Name(entry.ItemId)} ×{entry.Amount}\n{offer.SellPrice:N0} {Name(1)} each{Stats(entry.ItemId)}",entry.ItemId,()=>Select(entry.Descriptor!,offer.SellPrice,entry.Amount),entry.Descriptor==selected);
                }
            }
            else if(page==ShopPage.Recipes)
            {
                for(var i=0;i<value.Recipes.Count;i++)
                {
                    var index=i;var recipe=value.Recipes[i];
#if MACCATALYST
                    var materials=string.Join(", ",recipe.Ingredients.Select(x=>$"{x.Amount}× {Name(x.ItemId)}"));
                    AddRow($"{Name(recipe.ItemId)}\n{materials}\n{recipe.Cost:N0} {Name(1)}{Stats(recipe.ItemId)}",recipe.ItemId,
#else
                    var materials=string.Join("\n",ShopCraftTransaction.Costs(recipe).Select(x=>
                        $"{Name(x.Key)}: {(inventory is null?0:ShopCraftTransaction.Count(inventory,x.Key)):N0}/{x.Value:N0}"));
                    AddRow($"{Name(recipe.ItemId)}\n{materials}{Stats(recipe.ItemId)}",recipe.ItemId,
#endif
                        ()=>SelectRecipe(index),selectedRecipe==index);
                }
            }
            if(rows.Count==0)AddRow(page==ShopPage.Sell?(inventory is null?"Inventory unavailable.":"You have no items this shop accepts."):"No items available.",0,()=>{});
        }
        if(selected is not null && page is ShopPage.Buy or ShopPage.Sell)
        {
            var offer=shop?.Items.FirstOrDefault(x=>x.ItemId==selected.ItemId);
            SetLimit(offer?.Limit??0);
            amount=Math.Max(1,Math.Min(amount,limit));
        }
        RefreshSelection();SetNeedsLayout();
    }
    private void SelectRecipe(int index)
    {
        if(pending)return;
        selectedRecipe=index;status=null;RefreshSelection();
#if MACCATALYST
        ReviewDesktopRecipe(index);
#endif
    }
    private void Select(ItemDescriptor item,int value,int max)
    {if(pending)return;status=null;selected=item;price=value;amount=1;SetLimit(max);RefreshSelection();}
    private void SetLimit(int max)
    {
        limit=page==ShopPage.Buy?(int)Math.Min(max>0?max:999,inventory?.Entries.Where(e=>e.ItemId==1).Sum(e=>(long)e.Amount)/Math.Max(1,price)??0)
            :inventory?.Entries.FirstOrDefault(e=>e.Descriptor==selected)?.Amount??0;
    }
    private void Craft(int index)
    {
        if(pending || !CanCraft(index))return;
        pending=true;RefreshSelection();CraftRequested?.Invoke(index);
    }
    private bool CanCraft(int index) => shop is {} value && index>=0 && index<value.Recipes.Count && index<=252
        && inventory is {} bag && ShopCraftTransaction.CanAfford(value.Recipes[index],bag);
    private string CraftRequirementMessage(int index)
    {
        if(shop is null || index<0 || index>=shop.Recipes.Count || index>252)return "Recipe unavailable.";
        if(inventory is null)return "Inventory unavailable.";
        var missing=ShopCraftTransaction.Costs(shop.Recipes[index])
            .Where(c=>ShopCraftTransaction.Count(inventory,c.Key)<c.Value).ToArray();
        if(missing.Length==0)return "Craft this recipe?";
        var first=missing[0];var have=ShopCraftTransaction.Count(inventory,first.Key);
        return $"Missing {first.Value-have:N0} {Name(first.Key)}"+(missing.Length>1?$" (+{missing.Length-1} other requirements)":"")+".";
    }
    private void RefreshSelection()
    {
        var selecting=selected is not null && page is ShopPage.Buy or ShopPage.Sell;
        var crafting=page==ShopPage.Recipes && selectedRecipe is not null;
        var selling=selecting && page==ShopPage.Sell;
        quantity.Hidden=!selecting;minus.Hidden=plus.Hidden=!selecting || selling;
        sellQuantity.Hidden=!selling;sellQuantity.Enabled=selling&&!pending&&limit>1;
        sellQuantity.MaxValue=Math.Max(1,limit);sellQuantity.Value=amount;
#if MACCATALYST
        confirm.Hidden=!selecting;
#else
        confirm.Hidden=!selecting&&!crafting;
#endif
        minus.Enabled=selecting&&!pending&&amount>1;plus.Enabled=selecting&&!pending&&amount<limit;
        confirm.Enabled=!pending&&(selecting&&limit>0 || crafting&&CanCraft(selectedRecipe!.Value));quantity.Text=selling?$"{amount:N0} / {limit:N0}":$"× {amount}";
        confirm.SetAttributedTitle(EoTypography.Title(page==ShopPage.Recipes?"Craft":page==ShopPage.Buy?"Buy":"Sell",
#if MACCATALYST
            13
#else
            18
#endif
        ),UIControlState.Normal);
        detail.Text=status??(selecting?$"{Name(selected!.ItemId)}\n{(selling?"You receive":"Total cost")}: {(long)price*amount:N0} {Name(1)}":crafting?CraftRequirementMessage(selectedRecipe!.Value):page==ShopPage.Recipes?"Choose a recipe.":page==ShopPage.Menu?"Choose Buy, Sell or Craft.":"Choose an item.");
        foreach(var row in rows)row.Button.UserInteractionEnabled=!pending;
        SetNeedsLayout();
    }
    private void AddRow(string text,int itemId,Action action,bool active=false)
    {
        var row=new HudButton{BackgroundColor=active?ActiveRowColor:UIColor.Clear};
        if(active)activeRow=row;
        var label=Label(15);label.Text=text;row.AddSubview(label);
#if MACCATALYST
        label.Font=EoTypography.Body(12);
#endif
        var icon=new UIImageView{ContentMode=UIViewContentMode.ScaleAspectFit,Image=icons.Get(itemId)};
        icon.Layer.MagnificationFilter=CoreAnimation.CALayer.FilterNearest;row.AddSubview(icon);
#if MACCATALYST
        if(shop is not null && page==ShopPage.Menu)icon.Image=DesktopMenuIcon(rows.Count);
#endif
        row.AccessibilityLabel=text;
        row.TouchUpInside+=(_,_)=>
        {
            if(pending)return;
            if(itemId>0 && activeRow!=row)
            {
                if(activeRow is not null)activeRow.BackgroundColor=UIColor.Clear;
                row.BackgroundColor=ActiveRowColor;
                activeRow=row;
            }
            action();
        };
        rows.Add((row,label,icon));scroll.AddSubview(row);
    }
    public override void LayoutSubviews()
    {
        base.LayoutSubviews();
#if MACCATALYST
        LayoutDesktop();
#else
        var w=Math.Min(430,Bounds.Width-24);nfloat y=0;
        foreach(var row in rows)
        {
            var label=row.Label;var icon=row.Icon;
            var inset=icon.Image is null?12:58;var height=Math.Max(64,label.SizeThatFits(new CGSize(w-52-inset,nfloat.MaxValue)).Height+20);
            row.Button.Frame=new CGRect(0,y,w-32,height);label.Frame=new CGRect(inset,8,w-52-inset,height-16);icon.Frame=new CGRect(8,8,42,height-16);y+=(nfloat)height+1;
        }
        // Fit short pages; reserve quantity space only while an item is selected.
        // Long lists retain the same bounded, scrollable shop well.
        var detailHeight=Math.Clamp(detail.SizeThatFits(new CGSize(w-40,nfloat.MaxValue)).Height,24,48);
        var quantitySpace=quantity.Hidden?0:52;
        var footerHeight=62+12+detailHeight+quantitySpace;
        var h=Math.Min(530,Math.Min(100+y+8+footerHeight,Bounds.Height-SafeAreaInsets.Top-SafeAreaInsets.Bottom-32));
        panel.Frame=new CGRect((Bounds.Width-w)/2,SafeAreaInsets.Top+(Bounds.Height-SafeAreaInsets.Top-SafeAreaInsets.Bottom-h)/2,w,h);
        frame.Frame=panel.Bounds;title.Frame=new CGRect(16,12,w-92,44);closeWindow.Frame=new CGRect(w-60,12,44,44);balance.Frame=new CGRect(20,60,w-40,36);
        scroll.Frame=new CGRect(16,100,w-32,Math.Max(0,h-100-footerHeight-8));
        scroll.ContentSize=new CGSize(w-32,y);
        scroll.ContentOffset=new CGPoint(0,Math.Clamp(scroll.ContentOffset.Y,0,Math.Max(0,y-scroll.Bounds.Height)));
        detail.Frame=new CGRect(20,h-footerHeight,w-40,detailHeight);
        minus.Frame=new CGRect(20,h-110,44,44);quantity.Frame=new CGRect(68,h-110,68,44);plus.Frame=new CGRect(140,h-110,44,44);
        if(!sellQuantity.Hidden)
        {sellQuantity.Frame=new CGRect(20,h-110,w-148,44);quantity.Frame=new CGRect(w-120,h-110,100,44);}
        back.Frame=new CGRect(16,h-62,(w-44)/2,44);confirm.Frame=new CGRect(w/2+6,h-62,(w-44)/2,44);
#endif
    }
    protected override void Dispose(bool disposing)
    {
        if(disposing)
        {
            button.Dispose();control.Dispose();icons.Dispose();
#if !MACCATALYST
            wood.Dispose();
#endif
#if MACCATALYST
            DisposeDesktop();
#endif
        }
        base.Dispose(disposing);
    }
}
