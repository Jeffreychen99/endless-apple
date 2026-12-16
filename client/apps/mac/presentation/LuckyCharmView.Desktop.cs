#if MACCATALYST
using CoreAnimation;
using CoreGraphics;
using Endless.Apple.Protocol;
using Endless.Apple.World;
using Foundation;
using UIKit;

namespace Endless.Apple.iOS;

/// <summary>Original Lucky Charm card and local item picker. Only a reviewed choice can change the server selection.</summary>
internal sealed class LuckyCharmView:UIView
{
    private static readonly CGSize CardSize=new(250,220),PickerSize=new(404,250);
    private static readonly UIColor Ink=UIColor.FromRGB(243,227,196);
    private readonly UIView card=new(){Bounds=new CGRect(CGPoint.Empty,CardSize)},picker=new(){Bounds=new CGRect(CGPoint.Empty,PickerSize),Hidden=true};
    private readonly UILabel title=Text(14),status=Text(11),itemName=Text(11),chargeLabel=Text(10);
    private readonly UIView charge=new(){BackgroundColor=UIColor.FromRGB(181,121,50)};
    private readonly UIImageView itemIcon=new(){ContentMode=UIViewContentMode.ScaleAspectFit,UserInteractionEnabled=false};
    private readonly UITextField search=new(){Frame=new CGRect(19,10,366,26),Placeholder="Find an item",
        Font=EoTypography.Body(14),TextColor=Ink,AutocorrectionType=UITextAutocorrectionType.No,AccessibilityIdentifier="lucky-charm-search"};
    private readonly UITableView rows=new(){Frame=new CGRect(15,44,356,158),RowHeight=32,BackgroundColor=UIColor.Clear,SeparatorStyle=UITableViewCellSeparatorStyle.None};
    private readonly InventoryItemArt itemArt;
    private readonly ItemCatalog catalog;
    private readonly UIImage cardArt,pickerArt,plaque,reviewArt;
    private readonly HudButton choose=new(){Frame=new CGRect(27,58,114,103),AccessibilityLabel="Select Lucky Charm item"};
    private readonly WorldConfirmationView review;
    private readonly ChoiceRows source;
    private readonly record struct Choice(int Id,string Name);
    private Choice[]? eligible;
    private WorldLuckyCharm? snapshot;
    private string? issue,filter;
    private bool pending;

    public nfloat KeyboardTop {get;set;}
    public event Action<int,WorldLuckyCharm?>? Selected;
    public event Action? Closed;
    public LuckyCharmView(string root)
    {
        var art=new DesktopHudArt(root);
        cardArt=art.Crop(84,0,0,(int)CardSize.Width,(int)CardSize.Height);
        pickerArt=art.Crop(83,0,0,(int)PickerSize.Width,(int)PickerSize.Height);
        plaque=art.Button();reviewArt=new DesktopLoginArt(root).CleanPanel();
        catalog=ClientAssets.For(root).Store.Items;itemArt=new(root,catalog);
        source=new(this);rows.Source=source;
        Hidden=true;AccessibilityIdentifier="lucky-charm";AccessibilityViewIsModal=true;
        title.Frame=new CGRect(18,9,214,26);title.Text="Lucky Charm";
        itemName.Frame=new CGRect(30,126,108,28);itemName.Lines=2;itemName.TextAlignment=UITextAlignment.Center;
        status.Frame=new CGRect(16,163,218,24);status.Lines=2;status.TextAlignment=UITextAlignment.Center;
        chargeLabel.Frame=new CGRect(149,138,30,18);chargeLabel.TextAlignment=UITextAlignment.Center;
        itemIcon.Frame=new CGRect(52,71,64,50);
        itemIcon.Layer.MagnificationFilter=itemIcon.Layer.MinificationFilter=CALayer.FilterNearest;
        choose.TouchUpInside+=(_,_)=>OpenPicker();
        card.AddSubviews(Backdrop(cardArt),title,charge,itemIcon,itemName,chargeLabel,status,choose,
            Button("Select item",new CGRect(19,189,102,24),OpenPicker),
            Button("Close",new CGRect(128,189,102,24),()=>{Hide();Closed?.Invoke();}));
        picker.AddSubviews(Backdrop(pickerArt),search,rows,Button("Back",new CGRect(157,214,90,25),ClosePicker));
        search.EditingChanged+=(_,_)=>Filter();
        search.ShouldReturn=_=>{search.ResignFirstResponder();return false;};
        review=new(reviewArt,plaque,"lucky-charm-review");
        AddSubviews(card,picker,review);
    }

    private static UILabel Text(float size)=>new(){Font=EoTypography.Body(size),TextColor=Ink,AdjustsFontSizeToFitWidth=true,UserInteractionEnabled=false};
    private static UIImageView Backdrop(UIImage image)
    {
        var view=new UIImageView(image){Frame=new CGRect(CGPoint.Empty,image.Size),UserInteractionEnabled=false};
        view.Layer.MagnificationFilter=view.Layer.MinificationFilter=CALayer.FilterNearest;return view;
    }
    private HudButton Button(string label,CGRect frame,Action action)
    {
        var b=new HudButton{Frame=frame,AccessibilityLabel=label};
        b.SetBackgroundImage(plaque,UIControlState.Normal);
        b.SetTitle(label,UIControlState.Normal);b.SetTitleColor(Ink,UIControlState.Normal);b.TitleLabel!.Font=EoTypography.Body(13);
        b.TouchUpInside+=(_,_)=>action();return b;
    }
    public void Update(WorldLuckyCharm? value,bool visible,bool busy,string? message)
    {
        if(!visible){Hide();return;}
        if(!Hidden && ReferenceEquals(snapshot,value) && pending==busy && issue==message)return;
        if(!ReferenceEquals(snapshot,value) || busy){review.Hide();ClosePicker();}
        snapshot=value;pending=busy;issue=message;Hidden=false;
        choose.Enabled=value is not null && !busy;
        itemName.Text=value is null?"":catalog.Find(value.ItemId)?.Name??"No item selected";
        itemIcon.Image=value is null?null:itemArt.Get(value.ItemId);
        var amount=Math.Clamp(value?.Charge??0,0,1000);
        var height=amount/10;
        charge.Frame=new CGRect(149,159-height,30,height);
        chargeLabel.Text=value is null?"":amount.ToString();
        status.Text=message??(value is null?"Loading Lucky Charm…":$"Uses left: {value.UsesLeft}  ·  Reset: {value.ResetHours}h {value.ResetMinutes}m");
    }
    private void OpenPicker()
    {
        if(Hidden || pending || snapshot is null || !picker.Hidden)return;
        eligible??=Enumerable.Range(1,catalog.Count).Where(id=>catalog.Find(id)?.LuckyCharmSelectable==true)
            .Select(id=>new Choice(id,catalog.Find(id)!.Name)).OrderBy(item=>item.Name,StringComparer.OrdinalIgnoreCase).ThenBy(item=>item.Id).ToArray();
        search.Text="";filter=null;Filter();picker.Hidden=false;card.Hidden=true;SetNeedsLayout();
    }
    private void Filter()
    {
        var query=search.Text?.Trim()??"";
        if(filter==query)return;filter=query;
        source.Items=query.Length==0?eligible??[]:eligible?.Where(item=>item.Name.Contains(query,StringComparison.OrdinalIgnoreCase)).ToArray()??[];
        rows.ReloadData();rows.SetContentOffset(CGPoint.Empty,false);
    }
    private void ClosePicker()
    {
        if(picker.Hidden)return;
        search.ResignFirstResponder();picker.Hidden=true;card.Hidden=false;SetNeedsLayout();
    }
    private void Choose(Choice choice)
    {
        if(Hidden || pending || snapshot is not {} current || choice.Id==current.ItemId)return;
        ClosePicker();
        if(current.Charge<=500){Selected?.Invoke(choice.Id,null);return;}
        review.Show("Change Lucky Charm item",$"Changing the selected item can reduce stored charge.\n\n{catalog.Find(current.ItemId)?.Name??"None"} → {choice.Name}",
            "Change item",()=>{if(!Hidden && !pending && ReferenceEquals(snapshot,current))Selected?.Invoke(choice.Id,current);},()=>{});
        BringSubviewToFront(review);
    }
    public void Hide(){review.Hide();ClosePicker();Hidden=true;}
    public override void LayoutSubviews()
    {
        base.LayoutSubviews();
        review.Frame=Bounds;
        var available=KeyboardTop>0?Math.Min(KeyboardTop,Bounds.Height):Bounds.Height;
        Place(card,CardSize);Place(picker,PickerSize);
        void Place(UIView panel,CGSize size)
        {
            var scale=Math.Clamp(Math.Min((Bounds.Width-24)/size.Width,(available-24)/size.Height),.1,1.7);
            panel.Transform=CGAffineTransform.MakeScale((nfloat)scale,(nfloat)scale);
            panel.Center=new CGPoint(Bounds.Width/2,available/2);
        }
    }
    private sealed class ChoiceCell:UITableViewCell
    {
        private readonly UILabel name=Text(13);
        private readonly UIImageView icon=new(){ContentMode=UIViewContentMode.ScaleAspectFit};
        internal ChoiceCell():base(UITableViewCellStyle.Default,"charm")
        {
            BackgroundColor=UIColor.Clear;icon.Layer.MagnificationFilter=CALayer.FilterNearest;
            ContentView.AddSubviews(icon,name);
            IsAccessibilityElement=true;AccessibilityTraits=UIAccessibilityTrait.Button;
        }
        public override void LayoutSubviews()
        {
            base.LayoutSubviews();
            icon.Frame=new CGRect(4,2,28,28);
            name.Frame=new CGRect(39,0,Math.Max(1,ContentView.Bounds.Width-43),ContentView.Bounds.Height);
        }
        internal void Bind(Choice item,UIImage? image,bool current)
        {
            name.Text=item.Name;icon.Image=image;
            Accessory=current?UITableViewCellAccessory.Checkmark:UITableViewCellAccessory.None;
            AccessibilityIdentifier=$"lucky-charm-item-{item.Id}";AccessibilityLabel=item.Name;
            AccessibilityValue=current?"Selected":null;
        }
    }
    private sealed class ChoiceRows(LuckyCharmView owner):UITableViewSource
    {
        public Choice[] Items=[];
        public override nint RowsInSection(UITableView table,nint section)=>Items.Length;
        public override UITableViewCell GetCell(UITableView table,NSIndexPath index)
        {
            var cell=table.DequeueReusableCell("charm") as ChoiceCell??new ChoiceCell();
            var item=Items[index.Row];
            cell.Bind(item,owner.itemArt.Get(item.Id),item.Id==owner.snapshot?.ItemId);return cell;
        }
        public override void RowSelected(UITableView table,NSIndexPath index)
        {table.DeselectRow(index,false);owner.Choose(Items[index.Row]);}
    }
#if DEBUG
    internal async Task VerifyPreview()
    {
        LayoutIfNeeded();await Capture("card");
        choose.SendActionForControlEvents(UIControlEvent.TouchUpInside);
        if(picker.Hidden || !card.Hidden || source.Items.Length<2)throw new InvalidOperationException("Charm picker did not open.");
        await Capture("picker");
        var next=source.Items.First(choice=>choice.Id!=snapshot!.ItemId);
        search.Text=next.Name;search.SendActionForControlEvents(UIControlEvent.EditingChanged);
        if(!source.Items.Contains(next))throw new InvalidOperationException("Charm search did not find the chosen item.");
        int writes=0;WorldLuckyCharm? reviewed=null;
        void Received(int id,WorldLuckyCharm? value){if(id!=next.Id)throw new InvalidOperationException("Unexpected charm selection.");writes++;reviewed=value;}
        Selected+=Received;
        try
        {
            var current=snapshot;
            Choose(next);
            if(review.Hidden || writes!=0 || snapshot!=current)throw new InvalidOperationException("Charge changed without approval.");
            await Capture("review");
            var confirm=review.Subviews.SelectMany(panel=>panel.Subviews).OfType<UIButton>()
                .Single(button=>button.AccessibilityIdentifier=="lucky-charm-review-accept");
            confirm.SendActionForControlEvents(UIControlEvent.TouchUpInside);
            if(writes!=1 || !ReferenceEquals(reviewed,current))throw new InvalidOperationException("Charm review did not submit exactly once.");
        }
        finally{Selected-=Received;}
        async Task Capture(string name)
        {
            SetNeedsLayout();LayoutIfNeeded();await Task.Delay(160);
            using var renderer=new UIGraphicsImageRenderer(Bounds.Size);
            using var image=renderer.CreateImage(context=>Layer.RenderInContext(context.CGContext));
            using var png=image.AsPNG();File.WriteAllBytes($"/tmp/mac-lucky-charm-{name}.png",png!.ToArray());
        }
    }
#endif
    protected override void Dispose(bool disposing)
    {
        if(disposing){rows.Source=null;source.Dispose();itemArt.Dispose();cardArt.Dispose();pickerArt.Dispose();plaque.Dispose();review.Dispose();reviewArt.Dispose();}
        base.Dispose(disposing);
    }
}
#endif
