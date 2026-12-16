using CoreGraphics;
using Foundation;
using UIKit;
using Endless.Apple.Protocol;
using Endless.Apple.World;
namespace Endless.Apple.iOS;

internal sealed partial class InventoryGridView:UIScrollView
{
    private readonly ItemCatalog catalog;
    private readonly string accessibilityPrefix;
    private readonly InventoryItemArt itemArt;
    private readonly Board board=new();
    private readonly InventoryPages pages=new();
    public bool PagesEnabled {get;init;}
    public int ActivePage {get;private set;}
    public int VisibleItemCount
    {
        get
        {
            if(!PagesEnabled)return entries.Count;
            var count=0;
            for(var i=0;i<entries.Count;i++)if(PageOfEntry(i)==ActivePage)count++;
            return count;
        }
    }
    private int PageOfEntry(int index)
    {
#if MACCATALYST
        if(PagesEnabled)return desktopBag.Slots[index].Page;
#endif
        return pages.PageOf(entries[index].Descriptor);
    }
    public Func<CGPoint,int?>? PageAtDropPoint {get;set;}
    public event Action? PageChanged;
    public void SelectPage(int page)
    {
        if(!PagesEnabled || page is <0 or >=InventoryPages.Count || page==ActivePage)return;
        CancelDrag();pageOffsets[ActivePage]=ContentOffset;ActivePage=page;pendingOffset=pageOffsets[page];laidOutWidth=-1;
        for(var i=0;i<buttons.Count;i++)buttons[i].Hidden=PageOfEntry(i)!=page;
        SetNeedsLayout();PageChanged?.Invoke();
    }
    private readonly List<HudButton> buttons=[];
    private IReadOnlyList<InventoryEntry> entries=[];
    private readonly CGPoint[] pageOffsets=new CGPoint[InventoryPages.Count];
    private CGPoint? pendingOffset;
    private ItemDescriptor? selectedItem;
    private nfloat laidOutWidth=-1;
#if MACCATALYST
    private nfloat laidOutHeight=-1;
#endif
    private readonly Dictionary<ItemDescriptor,(int X,int Y)> preferred=[];
    private IReadOnlyList<InventoryPlacement> placements=[];
    private UIImageView? draggedIcon;
    private HudButton? draggedSource;
    private ItemDescriptor? draggedItem;
    private CGPoint grabOffset,iconOffset;
    private (ItemDescriptor Item,CGPoint Board,CGPoint Window)? dragCandidate;
    private readonly UILongPressGestureRecognizer reorderGesture;
    private bool rearrangingEnabled;
    private bool transferDraggingEnabled;
    public bool TransferDraggingEnabled
    {
        get=>transferDraggingEnabled;
        set{if(transferDraggingEnabled==value)return;CancelDrag();transferDraggingEnabled=value;DelaysContentTouches=!(value || RearrangingEnabled);reorderGesture.Enabled=value || RearrangingEnabled;}
    }
    public event Action<InventoryEntry,CGPoint>? TransferDropped;
#if MACCATALYST
    internal Func<ItemDescriptor,CGPoint,bool>? DesktopItemDrop {get;set;}
#endif
    private bool CanDrag=>RearrangingEnabled || TransferDraggingEnabled;
    public bool RearrangingEnabled
    {
        get=>rearrangingEnabled;
        set{if(rearrangingEnabled==value)return;CancelDrag();rearrangingEnabled=value;DelaysContentTouches=!CanDrag;reorderGesture.Enabled=CanDrag;}
    }

    public event Action<InventoryEntry,string>? SelectionChanged;
    public event Action<ItemDescriptor>? ItemActivated;
    public InventoryGridView(string root,ItemCatalog catalog,string accessibilityPrefix="inventory")
    {
        this.accessibilityPrefix=accessibilityPrefix;AccessibilityIdentifier=accessibilityPrefix+"-grid";
        this.catalog=catalog;itemArt=new(root,catalog);
        BackgroundColor=UIColor.FromRGB(126,91,40);Layer.BorderWidth=2;Layer.BorderColor=UIColor.FromRGB(57,36,16).CGColor;
        AddSubview(board);AlwaysBounceVertical=true;ShowsVerticalScrollIndicator=true;
        // One parent recognizer arbitrates item holds against scrolling. Disabling
        // scrolling during a child gesture can cancel the touch being dragged.
        reorderGesture=new UILongPressGestureRecognizer(DragItem){MinimumPressDuration=.2,AllowableMovement=24,Enabled=false};
        // Explicitly admit touches from child item controls before scroll arbitration.
        reorderGesture.ShouldReceiveTouch=(_,touch)=>
        {
            dragCandidate=null;
            var point=touch.LocationInView(board);var index=buttons.FindIndex(b=>!b.Hidden && b.Frame.Contains(point));
            if(!CanDrag || Window is null || index<0 || entries[index].Descriptor is not {} item)return false;
            dragCandidate=(item,point,touch.LocationInView(Window));
            return true;
        };
        reorderGesture.ShouldBegin=_=>dragCandidate is not null;
        // Let swipes start immediately. A recognized stationary hold owns only
        // the scroll pan recognizer; toggling the whole scroll view would cancel
        // its item gesture as well.
        reorderGesture.ShouldRecognizeSimultaneously=(_,other)=>other.Handle==PanGestureRecognizer.Handle;
        AddGestureRecognizer(reorderGesture);
    }
    // A short swipe must cancel item-button tracking and fail the hold before
    // the scroll view takes over. A stationary hold retains item dragging.
    public override bool TouchesShouldCancelInContentView(UIView view)=>true;
    public void Update(IReadOnlyList<InventoryEntry> next)
    {
        CancelDrag();
        if(RefreshQuantities(next))return;
        entries=next;laidOutWidth=-1;
        var present=next.Where(e=>e.Descriptor is not null).Select(e=>e.Descriptor!).ToHashSet();
        if(selectedItem is {} selected && !present.Contains(selected))selectedItem=null;
        if(PagesEnabled)pages.Reconcile(present);
        foreach(var key in preferred.Keys.Where(k=>!present.Contains(k)).ToArray())preferred.Remove(key);
#if MACCATALYST
        if(PagesEnabled)ReflowDesktopBag();
#endif
        foreach(var button in buttons){button.RemoveFromSuperview();button.Dispose();}buttons.Clear();
        for(int i=0;i<entries.Count;i++)
        {
            var index=i;var entry=entries[index];var name=ItemName(entry.ItemId);
            var button=new HudButton{Hidden=PagesEnabled && PageOfEntry(i)!=ActivePage,AccessibilityIdentifier=$"{accessibilityPrefix}-item-{i}",AccessibilityLabel=$"{name}, quantity {entry.Amount}",BackgroundColor=UIColor.Clear};
            var image=itemArt.Get(entry.ItemId);
            if(image!=null){var icon=new UIImageView(image){ContentMode=UIViewContentMode.ScaleAspectFit,Tag=1,UserInteractionEnabled=false};icon.Layer.MagnificationFilter=CoreAnimation.CALayer.FilterNearest;icon.Layer.MinificationFilter=CoreAnimation.CALayer.FilterNearest;button.AddSubview(icon);}
            else button.AddSubview(new UILabel{Text=name,Font=EoTypography.Body(11),TextColor=UIColor.FromRGB(245,225,178),Lines=2,TextAlignment=UITextAlignment.Center,Tag=1});
            SetQuantity(button,entry.Amount);
            if(entry.Descriptor is {} retained && retained==selectedItem){button.Layer.BorderColor=UIColor.FromRGB(245,215,135).CGColor;button.Layer.BorderWidth=2;}
            button.TouchUpInside+=(_,_)=>{
                if(index>=buttons.Count || !ReferenceEquals(buttons[index],button))return;
                var current=entries[index];selectedItem=current.Descriptor;
                foreach(var other in buttons)other.Layer.BorderWidth=0;
                button.Layer.BorderColor=UIColor.FromRGB(245,215,135).CGColor;button.Layer.BorderWidth=2;
                SelectionChanged?.Invoke(current,$"{name} · ×{current.Amount:N0}");
            };
            button.AddGestureRecognizer(new UITapGestureRecognizer(()=>
            {
                if(entry.Descriptor is {} descriptor)ItemActivated?.Invoke(descriptor);
            }){NumberOfTapsRequired=2,CancelsTouchesInView=false,DelaysTouchesEnded=false});
#if MACCATALYST
            button.AddGestureRecognizer(new UITapGestureRecognizer(()=>
            {
                if(entry.Descriptor is {} descriptor)ItemActivated?.Invoke(descriptor);
            }){ButtonMaskRequired=UIEventButtonMask.Secondary});
#endif
            if(RearrangingEnabled)
            {
                button.AccessibilityHint=PagesEnabled?"Hold and drag to rearrange, or drop onto an inventory tab to organize":"Hold and drag to rearrange your inventory";
            }
            board.AddSubview(button);buttons.Add(button);
        }
        if(!RearrangingEnabled)ContentOffset=CGPoint.Empty;SetNeedsLayout();
    }
    private bool RefreshQuantities(IReadOnlyList<InventoryEntry> next)
    {
        if(ReferenceEquals(entries,next) || next.Count!=entries.Count || buttons.Count!=next.Count)return false;
        for(var i=0;i<next.Count;i++)
            if(entries[i].ItemId!=next[i].ItemId || entries[i].Descriptor!=next[i].Descriptor)return false;
        var needsLayout=false;
        for(var i=0;i<next.Count;i++)
        {
            var amount=next[i].Amount;
            if(entries[i].Amount==amount)continue;
            var button=buttons[i];
            button.AccessibilityLabel=$"{ItemName(next[i].ItemId)}, quantity {amount}";
            needsLayout|=SetQuantity(button,amount);
        }
        entries=next;
#if MACCATALYST
        if(PagesEnabled)desktopBag=desktopBag with {Entries=next};
#endif
        if(needsLayout){laidOutWidth=-1;SetNeedsLayout();}
        return true;
    }

    private string ItemName(int itemId)=>catalog.Find(itemId)?.Name??$"Item {itemId}";
    private static bool SetQuantity(HudButton button,int amount)
    {
        var quantity=button.ViewWithTag(2) as UILabel;
        if(amount<=1)
        {
            if(quantity is not null)quantity.Hidden=true;
            return false;
        }
        var added=quantity is null;
        if(quantity is null)
        {
            quantity=new UILabel{Font=EoTypography.Body(11),TextColor=UIColor.FromRGB(255,240,185),
                ShadowColor=UIColor.Black,ShadowOffset=new CGSize(1,1),TextAlignment=UITextAlignment.Right,Tag=2,UserInteractionEnabled=false};
            button.AddSubview(quantity);
        }
        quantity.Hidden=false;quantity.Text=amount.ToString("N0");
        return added;
    }

    private int ColumnCount =>
#if MACCATALYST
        PagesEnabled?DesktopBagLayout.Columns:Math.Clamp((int)(Bounds.Width/38),2,16);
#else
        Math.Clamp((int)(Bounds.Width/44),2,12);
#endif
    public override void LayoutSubviews()
    {
        base.LayoutSubviews();
        if(Bounds.Width<1 || Bounds.Height<1)return;
#if MACCATALYST
        if(Bounds.Width==laidOutWidth && (!PagesEnabled || Bounds.Height==laidOutHeight))return;
        laidOutHeight=Bounds.Height;
#else
        if(Bounds.Width==laidOutWidth)return;
#endif
        laidOutWidth=Bounds.Width;
#if MACCATALYST
        if(LayoutDesktopStorage())return;
#endif
        var columns=ColumnCount;
        var cell=Bounds.Width/columns;
        var rowHeight=cell;
#if MACCATALYST
        if(PagesEnabled)rowHeight=(System.Runtime.InteropServices.NFloat)Math.Min(cell,Bounds.Height/DesktopBagLayout.Rows);
#endif
        var minimumRows=3;var extraRows=RearrangingEnabled?3:0;
#if MACCATALYST
        if(PagesEnabled)
        {
            placements=DesktopBagPage(ActivePage);
            minimumRows=DesktopBagLayout.Rows;extraRows=0;
        }
        else
#endif
        {
            var visible=Enumerable.Range(0,entries.Count).Where(i=>!PagesEnabled || PageOfEntry(i)==ActivePage).ToArray();
            var footprints=visible.Select(i=>catalog.Find(entries[i].ItemId)?.Footprint??(1,1)).ToArray();
            var saved=new Dictionary<int,(int X,int Y)>();
            for(var i=0;i<visible.Length;i++)if(entries[visible[i]].Descriptor is {} key && preferred.TryGetValue(key,out var at))saved[i]=at;
            var local=RearrangingEnabled?InventoryArrangement.Place(footprints,columns,saved):InventoryLayout.Pack(footprints,columns);
            placements=local.Select(p=>p with {Index=visible[p.Index]}).ToArray();
        }
        var rows=Math.Min(InventoryArrangement.MaximumRows,Math.Max(minimumRows,(placements.Count==0?0:placements.Max(p=>p.Y+p.Height))+extraRows));
        board.Frame=new CGRect(0,0,Bounds.Width,rows*rowHeight);board.Cell=cell;board.RowHeight=rowHeight;board.SetNeedsDisplay();
        foreach(var p in placements)
        {
            if(entries[p.Index].Descriptor is {} key)preferred[key]=(p.X,p.Y);
            var button=buttons[p.Index];button.AccessibilityValue=$"Column {p.X+1}, row {p.Y+1}";button.Frame=ItemFrame(p,cell,rowHeight);
            var content=button.ViewWithTag(1)!;
            if(content is UIImageView icon && icon.Image is {} image)
            {
                var scale=Math.Min(Math.Min(cell,rowHeight)/26,Math.Min((button.Bounds.Width-6)/image.Size.Width,(button.Bounds.Height-6)/image.Size.Height));
                var width=image.Size.Width*scale;var height=image.Size.Height*scale;
                content.Frame=new CGRect((button.Bounds.Width-width)/2,(button.Bounds.Height-height)/2,width,height);
            }
            else content.Frame=new CGRect(3,3,button.Bounds.Width-6,button.Bounds.Height-6);
            if(button.ViewWithTag(2) is {} quantity)quantity.Frame=new CGRect(2,button.Bounds.Height-17,button.Bounds.Width-5,15);
        }
        ContentSize=board.Bounds.Size;
        if(pendingOffset is {} offset)
        {pendingOffset=null;ContentOffset=new CGPoint(0,Math.Clamp((double)offset.Y,0,Math.Max(0,(double)(ContentSize.Height-Bounds.Height))));}
#if MACCATALYST
        DesktopBagLayoutChanged?.Invoke();
#endif
    }
    private static CGRect ItemFrame(InventoryPlacement item,nfloat cell,nfloat rowHeight)=>
        new(item.X*cell+1,item.Y*rowHeight+1,item.Width*cell-2,item.Height*rowHeight-2);
    private void DragItem(UILongPressGestureRecognizer gesture)
    {
        if(gesture.State==UIGestureRecognizerState.Began)
        {
            var candidate=dragCandidate;CancelDrag();
            if(!CanDrag || candidate is not {} start || Window is null)return;
            var index=entries.ToList().FindIndex(e=>e.Descriptor==start.Item);
            if(index<0 || buttons[index].ViewWithTag(1) is not UIImageView {Image:not null} source)return;
            var button=buttons[index];AccessibilityValue=TransferDraggingEnabled?"Moving item":"Rearranging item";
            selectedItem=start.Item;
            var entry=entries[index];SelectionChanged?.Invoke(entry,$"{catalog.Find(entry.ItemId)?.Name??"Item"} · ×{entry.Amount:N0}");
            draggedItem=start.Item;draggedSource=button;
#if MACCATALYST
            DesktopDragBegan?.Invoke();
#endif
            // Recognition callbacks can arrive after the finger has moved. Keep
            // the original item and grab position rather than picking the drop tile.
            grabOffset=new CGPoint(start.Board.X-button.Frame.X,start.Board.Y-button.Frame.Y);
            var frame=source.ConvertRectToView(source.Bounds,Window);var finger=start.Window;
            draggedIcon=new UIImageView(source.Image){Frame=frame,UserInteractionEnabled=false,AccessibilityIdentifier="inventory-drag-icon"};
            draggedIcon.Layer.MagnificationFilter=CoreAnimation.CALayer.FilterNearest;draggedIcon.Layer.MinificationFilter=CoreAnimation.CALayer.FilterNearest;
            iconOffset=new CGPoint(frame.GetMidX()-finger.X,frame.GetMidY()-finger.Y);
            PanGestureRecognizer.Enabled=false;
            button.Layer.Opacity=0;Window.AddSubview(draggedIcon);
        }
        if(draggedIcon is not null)
        {var finger=gesture.LocationInView(Window);draggedIcon.Center=new CGPoint(finger.X+iconOffset.X,finger.Y+iconOffset.Y);}
        if(gesture.State==UIGestureRecognizerState.Ended)
        {
            var item=draggedItem;var point=gesture.LocationInView(board);var inside=Bounds.Contains(gesture.LocationInView(this));
            var dropPoint=gesture.LocationInView(Window);
            var transfer=TransferDraggingEnabled?entries.FirstOrDefault(e=>e.Descriptor==item):null;
            var offset=grabOffset;CancelDrag();
#if MACCATALYST
            if(item is not null && DesktopItemDrop?.Invoke(item,dropPoint)==true)return;
#endif
            if(transfer is not null){TransferDropped?.Invoke(transfer,dropPoint);return;}
            if(PagesEnabled && RearrangingEnabled && item is not null && PageAtDropPoint?.Invoke(dropPoint) is {} target && target!=ActivePage)
            {
#if MACCATALYST
                if(!MoveDesktopBagPage(item,target)){AccessibilityValue="No room on that tab";return;}
#else
                if(!pages.Move(item,target))return;
                preferred.Remove(item);
#endif
                SelectPage(target);LayoutIfNeeded();AccessibilityValue=$"Item moved to tab {target+1}";
                UIAccessibility.PostNotification(UIAccessibilityPostNotification.Announcement,new NSString($"Item moved to tab {target+1}"));return;
            }
            if(!inside || item is null || (board.Cell<=0 || board.RowHeight<=0) || !RearrangingEnabled)return;
            var index=entries.ToList().FindIndex(e=>e.Descriptor==item);
            var columns=ColumnCount;
            var x=(int)Math.Round((point.X-offset.X)/board.Cell);var y=(int)Math.Round((point.Y-offset.Y)/board.RowHeight);
#if MACCATALYST
            if(PagesEnabled && (index<0 || y>DesktopBagLayout.Rows-desktopBag.Sizes[index].Height))
            {AccessibilityValue="No room for item";return;}
#endif
            if(InventoryArrangement.Move(placements,index,x,y,columns) is not {} moved){AccessibilityValue="No room for item";return;}
            foreach(var p in moved)if(entries[p.Index].Descriptor is {} key)preferred[key]=(p.X,p.Y);
#if MACCATALYST
            if(PagesEnabled)ReflowDesktopBag();
#endif
            laidOutWidth=-1;SetNeedsLayout();LayoutIfNeeded();AccessibilityValue=$"Item moved to column {x+1}, row {y+1}";
            UIAccessibility.PostNotification(UIAccessibilityPostNotification.Announcement,new NSString("Item moved"));
        }
        else if(gesture.State is UIGestureRecognizerState.Cancelled or UIGestureRecognizerState.Failed)CancelDrag();
    }
    public void CancelDrag()
    {
        dragCandidate=null;
        if(draggedIcon is null)return;
        PanGestureRecognizer.Enabled=true;
        if(draggedSource is not null){draggedSource.Layer.Opacity=1;draggedSource.Highlighted=false;}
        AccessibilityValue="Move cancelled";draggedSource=null;draggedItem=null;
        draggedIcon.RemoveFromSuperview();draggedIcon.Dispose();draggedIcon=null;
    }
    public override void WillMoveToWindow(UIWindow? window){if(window is null)CancelDrag();base.WillMoveToWindow(window);}
    protected override void Dispose(bool disposing){if(disposing){CancelDrag();itemArt.Dispose();}base.Dispose(disposing);}
    private sealed class Board:UIView
    {
        public nfloat Cell {get;set;}
        public nfloat RowHeight {get;set;}
        public Board(){BackgroundColor=UIColor.FromRGB(126,91,40);Opaque=true;}
        public override void Draw(CGRect rect)
        {
            using var context=UIGraphics.GetCurrentContext();if(context==null||Cell<=0||RowHeight<=0)return;
            context.SetStrokeColor(UIColor.FromRGB(58,38,18).CGColor);context.SetLineWidth(1);
            for(nfloat x=0;x<=Bounds.Width;x+=Cell){context.MoveTo(x,0);context.AddLineToPoint(x,Bounds.Height);}
            for(nfloat y=0;y<=Bounds.Height;y+=RowHeight){context.MoveTo(0,y);context.AddLineToPoint(Bounds.Width,y);}
            context.StrokePath();
        }
    }
}
