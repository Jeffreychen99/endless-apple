#if !MACCATALYST
using CoreGraphics;
using UIKit;
using Endless.Apple.Protocol;
using Endless.Apple.World;
namespace Endless.Apple.iOS;

/// <summary>Server-backed Lucky Charm preference; searching does not send requests.</summary>
internal sealed class LuckyCharmView:UIView
{
    private readonly UIView panel=new(){ClipsToBounds=true,BackgroundColor=UIColor.FromRGB(143,105,44)};
    private readonly UILabel title=new(){Text="Lucky Charm",Font=EoTypography.Body(20),TextColor=UIColor.FromRGB(245,225,178)};
    private readonly UILabel summary=new(){Font=EoTypography.Body(15),TextColor=UIColor.FromRGB(245,225,178),Lines=4};
    private readonly UITextField search=new(){Placeholder="Find an item",Font=EoTypography.Body(17),TextColor=UIColor.FromRGB(245,225,178),BackgroundColor=UIColor.FromRGB(69,47,23),AutocorrectionType=UITextAutocorrectionType.No,AccessibilityIdentifier="lucky-charm-search"};
    private readonly UIScrollView list=new();
    private readonly UIButton close=new HudButton{IsTextAction=false};
    private readonly UIImage wood,button,control;
    private readonly ItemCatalog catalog;
    private readonly List<UIButton> options=[];
    private WorldLuckyCharm? snapshot;
    private bool pending;
    public nfloat KeyboardTop {get;set;}
    private string? status;
    private readonly WorldConfirmationView review;
    public event Action<int,WorldLuckyCharm?>? Selected;
    public event Action? Closed;
    public LuckyCharmView(string root)
    {
        PanelOutsideDismiss.Install(this,close);
        catalog=ClientAssets.For(root).Store.Items;wood=new DesktopLoginArt(root).CleanPanel();button=new DesktopHudArt(root).Button();control=new DesktopHudArt(root).ControlButton();
        review=new(wood,button,"lucky-charm-review");AddSubview(review);
        Hidden=true;AccessibilityIdentifier="lucky-charm";AccessibilityViewIsModal=true;
        panel.AddSubview(new UIImageView(wood));AddSubview(panel);panel.AddSubviews(title,summary,search,list,close);
        WoodPanelStyle.Apply(panel);
        close.SetTitle("×",UIControlState.Normal);close.AccessibilityLabel="Close Lucky Charm";Style(close);close.TitleLabel!.Font=EoTypography.Body(22);close.SetBackgroundImage(control,UIControlState.Normal);
        close.TouchUpInside+=(_,_)=>{Hide();Closed?.Invoke();};search.EditingChanged+=(_,_)=>RefreshOptions();
        search.ShouldReturn=_=>{search.ResignFirstResponder();return false;};
        search.Layer.BorderWidth=1;search.Layer.BorderColor=UIColor.Black.CGColor;
    }
    private void Style(UIButton b)
    {b.SetBackgroundImage(button,UIControlState.Normal);b.TitleLabel!.Font=EoTypography.Body(15);b.SetTitleColor(UIColor.FromRGB(245,225,178),UIControlState.Normal);}
    public void Update(WorldLuckyCharm? value,bool visible,bool busy,string? message)
    {
        if(!visible){Hide();return;}
        if(ReferenceEquals(snapshot,value) && pending==busy && status==message && !Hidden)return;
        var opening=Hidden;snapshot=value;pending=busy;status=message;Hidden=false;
        if(opening)search.Text="";
        search.Enabled=value is not null && !busy;
        summary.Text=value is null?message??"Loading Lucky Charm…":$"Selected: {catalog.Find(value.ItemId)?.Name??"None"}\nUses left: {value.UsesLeft} · Charged: {value.Charge}/1000\nWeekly reset: {value.ResetHours}h {value.ResetMinutes}m"+(string.IsNullOrEmpty(message)?"":"\n"+message);
        RefreshOptions();
    }
    private void RefreshOptions()
    {
        foreach(var b in options){b.RemoveFromSuperview();b.Dispose();}options.Clear();
        if(snapshot is null){SetNeedsLayout();return;}
        var text=search.Text?.Trim()??"";
        // Bound each search while retaining the official catalog eligibility rule.
        foreach(var id in Enumerable.Range(1,catalog.Count).Where(id=>catalog.Find(id) is {LuckyCharmSelectable:true,Name:var name} && name.Contains(text,StringComparison.OrdinalIgnoreCase)).Take(40))
        {
            var choice=id;var b=new HudButton{IsTextAction=false,AccessibilityIdentifier=$"lucky-charm-item-{id}"};Style(b);b.SetTitle(catalog.Find(id)!.Name,UIControlState.Normal);b.Enabled=!pending && id!=snapshot?.ItemId;
            b.TouchUpInside+=(_,_)=>
            {
                search.ResignFirstResponder();var before=snapshot;
                if(before is {Charge:>500})
                {
                    review.Show("Change Lucky Charm item",$"Changing the selected item can reduce stored charge.\n\n{catalog.Find(before.ItemId)?.Name??"None"} → {catalog.Find(choice)?.Name}","Change item",()=>{if(ReferenceEquals(snapshot,before) && !pending && !Hidden)Selected?.Invoke(choice,before);},()=>{});BringSubviewToFront(review);
                }
                else Selected?.Invoke(choice,null);
            };options.Add(b);list.AddSubview(b);
        }
        SetNeedsLayout();
    }
    public void Hide(){review.Hide();Hidden=true;search.ResignFirstResponder();}
    public override void LayoutSubviews()
    {
        base.LayoutSubviews();review.Frame=Bounds;var w=Math.Max(1,Math.Min(430,Bounds.Width-28));var available=(KeyboardTop>0?Math.Min((double)Bounds.Height,(double)KeyboardTop):(double)Bounds.Height)-(double)SafeAreaInsets.Top-(double)SafeAreaInsets.Bottom-28;var h=Math.Max(240,Math.Min(510,available));
        panel.Frame=new CGRect((Bounds.Width-w)/2,SafeAreaInsets.Top+14,w,h);panel.Subviews[0].Frame=panel.Bounds;
        title.Frame=new CGRect(16,12,w-76,40);close.Frame=new CGRect(w-56,12,44,44);summary.Frame=new CGRect(16,60,w-32,100);
        search.Frame=new CGRect(16,166,w-32,44);list.Frame=new CGRect(14,218,w-28,Math.Max(1,h-232));
        for(var i=0;i<options.Count;i++)options[i].Frame=new CGRect(2,i*50,w-32,46);list.ContentSize=new CGSize(w-28,options.Count*50);
    }
    protected override void Dispose(bool disposing){if(disposing){review.Dispose();foreach(var b in options)b.Dispose();wood.Dispose();button.Dispose();control.Dispose();}base.Dispose(disposing);}
}
#endif
