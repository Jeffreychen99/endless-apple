using CoreGraphics;
using UIKit;
using Endless.Apple.Protocol;
namespace Endless.Apple.iOS;

internal sealed partial class TransportView : UIView
{
    private readonly UIView panel=new();
    private readonly UILabel title=Label(),detail=Label();
    private readonly UIScrollView destinations=new();
    private readonly UIButton close=new HudButton(),confirm=new HudButton();
    private readonly UIImage wood,button;
    private readonly UIImageView backdrop;
    private readonly List<UIButton> rows=[];
    private WorldTransport? listing;
    private WorldInventory? inventory;
    private int selected=-1;
    private bool pending;
    public event Action<WorldTransport,int>? TravelRequested;
    public event Action? Dismissed;
    private static UILabel Label()=>new(){Font=EoTypography.Body(16.5f),TextColor=UIColor.FromRGB(245,225,178),Lines=0};
    public TransportView(string root)
    {
        PanelOutsideDismiss.Install(this,close);
        Hidden=true;AccessibilityViewIsModal=true;AccessibilityIdentifier="npc-transport";
        wood=new DesktopLoginArt(root).CleanPanel();button=new DesktopHudArt(root).Button();
        backdrop=new UIImageView(wood);
        panel.AddSubview(backdrop);AddSubview(panel);
        panel.AddSubviews(title,destinations,detail,close,confirm);
        destinations.BackgroundColor=UIColor.FromRGB(49,38,22);
        foreach(var b in new[]{close,confirm})
        {b.SetBackgroundImage(button,UIControlState.Normal);b.SetTitleColor(UIColor.FromRGB(245,225,178),UIControlState.Normal);b.TitleLabel!.Font=EoTypography.Body(18);}
#if MACCATALYST
        desktopRoot=root;
        ConfigureDesktopTransport();
#endif
        close.SetTitle("Close",UIControlState.Normal);confirm.SetTitle("Travel",UIControlState.Normal);
        close.TouchUpInside+=(_,_)=>{Hidden=true;listing=null;selected=-1;Dismissed?.Invoke();};
        confirm.TouchUpInside+=(_,_)=>
        {
            if(pending || listing is not {} value || !value.CanSelect(selected,inventory))return;
            TravelRequested?.Invoke(value,selected);
        };
    }
    private string? status;
    public void Update(WorldTransport? value,string? message,bool waiting,WorldInventory? bag)
    {
        if(Hidden && value is null && message is null)return;
        var listingChanged=!ReferenceEquals(listing,value);
        if(!listingChanged && ReferenceEquals(inventory,bag) && status==message && pending==waiting)return;
        if(listingChanged)selected=-1;
        listing=value;inventory=bag;status=message;pending=waiting;Hidden=value is null && message is null;
        if(listingChanged)RebuildDestinations();
        title.Text=value?.Title??"Travel";
        RefreshSelection();SetNeedsLayout();
    }
    private void RebuildDestinations()
    {
        foreach(var row in rows){row.RemoveFromSuperview();row.Dispose();}rows.Clear();
        if(listing is not {} value)return;
        for(var i=0;i<value.Options.Count;i++)
        {
            var index=i;var option=value.Options[i];var row=new HudButton{IsTextAction=false};
            var price=option.Cost==0?"Free":value.Payment is {} payment?$"{option.Cost:N0} {payment.Name}":$"{option.Cost:N0}";
#if MACCATALYST
            ConfigureDesktopDestination(row,option,price);
#else
            row.SetTitle(option.Name+" · "+price,UIControlState.Normal);
            row.TitleLabel!.Font=EoTypography.Body(16.5f);row.TitleLabel.Lines=0;
            row.SetTitleColor(UIColor.FromRGB(245,225,178),UIControlState.Normal);
            row.HorizontalAlignment=UIControlContentHorizontalAlignment.Left;
#endif
            row.TouchUpInside+=(_,_)=>ChooseDestination(index);
            rows.Add(row);destinations.AddSubview(row);
        }
    }
    private void ChooseDestination(int index)
    {
        if(pending)return;
        selected=index;RefreshSelection();
#if MACCATALYST
        ReviewDesktopDestination();
#endif
    }
    private void RefreshSelection()
    {
        for(var i=0;i<rows.Count;i++)
        {
            rows[i].BackgroundColor=i==selected?UIColor.FromRGB(94,68,30):UIColor.Clear;
            rows[i].Enabled=!pending;
        }
        var option=listing is not null && selected>=0?listing.Options[selected]:null;
        var allowed=listing?.CanSelect(selected,inventory)==true;
        detail.Text=status??(option is null?"Choose a destination.":allowed?$"Travel to {option.Name}?":listing?.Mode==5?"This service is not accepting trips.":listing?.Payment is {} payment?$"Not enough {payment.Name}.":"Travel payment information is unavailable.");
        confirm.Enabled=!pending && allowed;
    }
    public override void LayoutSubviews()
    {
        base.LayoutSubviews();
#if MACCATALYST
        LayoutDesktopTransport();
#else
        var w=Math.Min(430,Bounds.Width-24);var h=Math.Min(400,Bounds.Height-SafeAreaInsets.Top-SafeAreaInsets.Bottom-32);
        panel.Frame=new CGRect((Bounds.Width-w)/2,SafeAreaInsets.Top+(Bounds.Height-SafeAreaInsets.Top-SafeAreaInsets.Bottom-h)/2,w,h);
        backdrop.Frame=panel.Bounds;title.Frame=new CGRect(16,12,w-32,42);
        destinations.Frame=new CGRect(16,60,w-32,h-186);
        nfloat y=0;foreach(var row in rows){row.Frame=new CGRect(8,y,w-48,54);y+=56;}destinations.ContentSize=new CGSize(w-32,y);
        detail.Frame=new CGRect(16,h-120,w-32,54);close.Frame=new CGRect(16,h-58,(w-44)/2,44);confirm.Frame=new CGRect(w/2+6,h-58,(w-44)/2,44);
#endif
    }
    protected override void Dispose(bool disposing)
    {
        if(disposing)
        {
            wood.Dispose();button.Dispose();
#if MACCATALYST
            desktopFrame?.Dispose();
            foreach(var banner in desktopBanners.Values)banner?.Dispose();
#endif
        }
        base.Dispose(disposing);
    }
}
