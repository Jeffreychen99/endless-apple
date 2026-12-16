using CoreGraphics;
using UIKit;
using Endless.Apple.Protocol;
using Endless.Apple.World;
namespace Endless.Apple.iOS;

internal sealed partial class LockerView:UIView
{
    private readonly UIView panel=new();
    private readonly UILabel title=Label(18),summary=Label(13.75f),selection=Label(16.5f),status=Label(13.75f);
    private readonly UILabel itemStats=Label(13.75f);
    private readonly InventoryGridView grid;
    private readonly UIButton stored=new HudButton(),owned=new HudButton(),special=new HudButton(),close=new HudButton(),transfer=new HudButton();
    private readonly UIScrollView informationWell=new();
#if !MACCATALYST
    private readonly UIScrollView selectionWell=new(){AccessibilityIdentifier="storage-item-details"};
#endif
    private readonly UILabel informationText=Label(16.5f);
    private readonly UIImage wood,button;
    private readonly UIImageView backdrop;
    private readonly ItemCatalog catalog;
    private readonly bool isChest;
    private WorldLocker? locker;
    private WorldInventory? bag;
    private InventoryEntry? selected;
    private InventoryEntry? describedSelection;
    private bool withdrawing=true,pending,physical;
    private Func<ItemDescriptor,int,bool,bool>? canTransfer;
    private WorldChestInformation? information;
    private string? informationIssue;
    private string? lockerMessage;
    private bool showingInformation;
    public event Action? Closed;
    public event Action<InventoryEntry,bool>? TransferRequested;
    public void CancelDrag()=>grid.CancelDrag();
    private static UILabel Label(nfloat size)=>new(){Font=EoTypography.Body(size),TextColor=UIColor.FromRGB(245,225,178),Lines=0};
    public LockerView(string root,ItemCatalog catalog,bool chest=false)
    {
        PanelOutsideDismiss.Install(this,close);
        isChest=chest;Hidden=true;AccessibilityIdentifier=chest?"world-chest":"personal-locker";AccessibilityViewIsModal=true;this.catalog=catalog;
        wood=new DesktopLoginArt(root).CleanPanel();button=new DesktopHudArt(root).Button();
        backdrop=new UIImageView(wood);
        panel.AddSubview(backdrop);AddSubview(panel);
        grid=new InventoryGridView(root,catalog,chest?"chest":"locker");grid.SelectionChanged+=(entry,_)=>{selected=entry;Refresh();};
        grid.TransferDropped+=(entry,point)=>
        {
#if MACCATALYST
            if(DropDesktopStoredStack(entry,point) || isChest)return;
#endif
            var destination=withdrawing?owned:stored;
            if(pending || !physical || !destination.Bounds.Contains(destination.ConvertPointFromView(point,Window)) || entry.Descriptor is not {} item || canTransfer?.Invoke(item,1,withdrawing)!=true)return;
            TransferRequested?.Invoke(entry,withdrawing);
        };
        itemStats.AccessibilityIdentifier=chest?"chest-item-stats":"locker-item-stats";
        panel.AddSubviews(title,summary,stored,owned,special,grid,informationWell,selection,itemStats,status,close,transfer);
#if !MACCATALYST
        panel.AddSubview(selectionWell);selectionWell.AddSubviews(selection,itemStats);
#endif
        informationWell.AddSubview(informationText);informationWell.BackgroundColor=UIColor.FromRGB(49,38,22);
        informationWell.Layer.BorderWidth=2;informationWell.Layer.BorderColor=UIColor.FromRGB(45,29,11).CGColor;
        informationText.AccessibilityIdentifier="chest-information";
        title.Text=chest?"Chest":"Personal locker";summary.AccessibilityIdentifier=chest?"chest-summary":"locker-summary";status.AccessibilityIdentifier=chest?"chest-status":"locker-status";
        selection.Text="Select an item";
        var controls=new[]{stored,owned,close,transfer,special};var ids=new[]{"locker-stored","locker-inventory","locker-close","locker-transfer","locker-special"};
        for(var i=0;i<controls.Length;i++)
        {var b=controls[i];b.AccessibilityIdentifier=chest?ids[i].Replace("locker-","chest-"):ids[i];b.SetBackgroundImage(button,UIControlState.Normal);b.SetTitleColor(UIColor.FromRGB(245,225,178),UIControlState.Normal);b.SetTitleColor(UIColor.FromRGB(143,123,87),UIControlState.Disabled);b.TitleLabel!.Font=EoTypography.Body(16.5f);}
        stored.SetTitle(chest?"Chest":"Locker",UIControlState.Normal);owned.SetTitle("Inventory",UIControlState.Normal);close.SetTitle("Close",UIControlState.Normal);
        special.SetTitle("Special",UIControlState.Normal);special.TouchUpInside+=(_,_)=>{showingInformation=true;selected=null;Refresh();SetNeedsLayout();};
        stored.TouchUpInside+=(_,_)=>Switch(true);owned.TouchUpInside+=(_,_)=>Switch(false);
        close.TouchUpInside+=(_,_)=>{CancelDrag();Hidden=true;Closed?.Invoke();};
        transfer.TouchUpInside+=(_,_)=>{if(selected is {} item && canTransfer?.Invoke(item.Descriptor!,isChest && withdrawing?item.Amount:1,withdrawing)==true)TransferRequested?.Invoke(item,withdrawing);};
#if MACCATALYST
        ConfigureDesktopStorage(root);
#endif
    }
    private void Switch(bool take){if(pending)return;showingInformation=false;withdrawing=take;selected=null;Rebuild();Refresh();SetNeedsLayout();}
    public void Update(WorldLocker? value,WorldInventory? inventory,bool atVault,bool waiting,string? message,bool visible,Func<ItemDescriptor,int,bool,bool>? allowed,
        WorldChestInformation? chestInformation=null,string? chestInformationIssue=null)
    {
        if(Hidden && !visible)return;
        var reopening=Hidden && visible;
        if(reopening){withdrawing=true;selected=null;showingInformation=false;}
        if(!Equals(information,chestInformation) || informationIssue!=chestInformationIssue)
        {information=chestInformation;informationIssue=chestInformationIssue;informationText.Text=chestInformation?.Describe(id=>catalog.Find(id)?.Name)??chestInformationIssue;}
        var changed=reopening || !ReferenceEquals(locker,value) || !ReferenceEquals(bag,inventory);
        locker=value;bag=inventory;physical=atVault;pending=waiting;canTransfer=allowed;lockerMessage=message;Hidden=!visible;
        if(!visible){CancelDrag();return;}
        if(changed){selected=null;Rebuild();}
        Refresh();SetNeedsLayout();
    }
    private void Rebuild()=>grid.Update(withdrawing?locker?.Entries.Select(e=>new InventoryEntry(e.Descriptor.ItemId,e.Amount){Descriptor=e.Descriptor}).ToArray()??[]:bag?.Entries.Where(e=>e.Amount>0).ToArray()??[]);
    private void Refresh()
    {
        var hasInformation=isChest && (information is not null || informationIssue is not null);special.Hidden=!hasInformation;
        if(!hasInformation)showingInformation=false;
        stored.Selected=withdrawing && !showingInformation;owned.Selected=!withdrawing && !showingInformation;special.Selected=showingInformation;
        stored.Enabled=owned.Enabled=special.Enabled=!pending && locker is not null;
        informationWell.Hidden=!showingInformation;grid.Hidden=selection.Hidden=showingInformation;
#if !MACCATALYST
        selectionWell.Hidden=showingInformation;
#endif
        grid.UserInteractionEnabled=!pending;
        grid.TransferDraggingEnabled=!isChest && physical && !pending
#if MACCATALYST
            || DesktopTransferAvailable
#endif
            ;
        var weight=bag is {WeightConfirmed:true}?$"{bag.Weight} / {bag.Capacity}":"—";
        summary.Text=isChest && locker is not null?$"{locker.Entries.Count} stacks · Shared chest\nBag weight {weight}":locker is null?"Waiting for contents…":$"{locker.Entries.Count} stacks · Bank Eons {locker.BankEons:N0}\nBag weight {weight}";
        if(!Equals(describedSelection,selected))
        {
            describedSelection=selected;
#if !MACCATALYST
            selectionWell.ContentOffset=CGPoint.Empty;
#endif
            selection.Text=selected is {} entry?$"{catalog.Find(entry.ItemId)?.Name??"Item"} · ×{entry.Amount:N0}":"Select an item";
            itemStats.Text=selected is {} described && catalog.Find(described.ItemId) is {BaseStatsText.Length:>0} appearance?"Base stats · "+appearance.BaseStatsText:null;
        }
        itemStats.Hidden=showingInformation || string.IsNullOrEmpty(itemStats.Text);
        SetNeedsLayout();
        grid.AccessibilityHint=isChest?null:withdrawing?"Hold an item and drag it onto Inventory to withdraw":"Hold an item and drag it onto Locker to deposit";
        transfer.SetTitle(withdrawing?(isChest?"Take":"Withdraw"):"Deposit",UIControlState.Normal);
        transfer.Enabled=!showingInformation && !pending && physical && selected?.Descriptor is {} item && canTransfer?.Invoke(item,isChest && withdrawing?selected!.Amount:1,withdrawing)==true;
        status.Text=lockerMessage;
        if(!isChest && physical && !pending && (lockerMessage is null or "Locker opened."))
            status.Text=withdrawing?"Drag an item onto Inventory to withdraw.":"Drag an item onto Locker to deposit.";
        if(!physical && !pending && locker is not null)status.Text="Read only. Visit a physical locker to move items.";
    }
    public override void LayoutSubviews()
    {
        base.LayoutSubviews();
#if MACCATALYST
        LayoutDesktopStorage();
#else
        var w=Math.Min(430,Bounds.Width-24);var h=Math.Min(600,Bounds.Height-SafeAreaInsets.Top-SafeAreaInsets.Bottom-24);
        panel.Frame=new CGRect((Bounds.Width-w)/2,SafeAreaInsets.Top+12,w,h);backdrop.Frame=panel.Bounds;
        title.Frame=new CGRect(16,12,w-32,28);summary.Frame=new CGRect(16,46,w-32,44);var half=(w-38)/2;
        var tabWidth=special.Hidden?half:(w-44)/3;
        stored.Frame=new CGRect(16,96,tabWidth,44);owned.Frame=new CGRect(22+tabWidth,96,tabWidth,44);special.Frame=new CGRect(28+tabWidth*2,96,tabWidth,44);
        var detailWidth=itemStats.Hidden?w-32:half;
        var detailHeight=Math.Max(44,Math.Max(selection.SizeThatFits(new CGSize(detailWidth,600)).Height,
            itemStats.Hidden?0:itemStats.SizeThatFits(new CGSize(half,600)).Height));
        var visibleDetail=Math.Min(detailHeight,Math.Max(44,h-352));
        selectionWell.Frame=new CGRect(16,148,w-32,visibleDetail);
        selection.Frame=new CGRect(0,0,detailWidth,detailHeight);itemStats.Frame=new CGRect(6+half,0,half,detailHeight);
        selectionWell.ContentSize=new CGSize(w-32,detailHeight);
        var gridTop=156+visibleDetail;grid.Frame=new CGRect(16,gridTop,w-32,Math.Max(0,h-136-gridTop));
        informationWell.Frame=new CGRect(16,148,w-32,Math.Max(0,h-284));
        var textHeight=informationText.SizeThatFits(new CGSize(w-64,2000)).Height;informationText.Frame=new CGRect(16,14,w-64,textHeight);informationWell.ContentSize=new CGSize(w-32,textHeight+28);
        status.Frame=new CGRect(16,h-128,w-32,62);close.Frame=new CGRect(16,h-58,half,44);transfer.Frame=new CGRect(22+half,h-58,half,44);
#endif
    }
    protected override void Dispose(bool disposing)
    {
        if(disposing)
        {
            wood.Dispose();button.Dispose();grid.Dispose();
#if MACCATALYST
            desktopFrame?.Dispose();
#endif
        }
        base.Dispose(disposing);
    }
}
