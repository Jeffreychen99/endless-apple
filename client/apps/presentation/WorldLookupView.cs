using CoreGraphics;
using UIKit;
namespace Endless.Apple.iOS;

/// <summary>Shared scrollable read-only lookup shell, using the HUD's original wood.</summary>
internal sealed class WorldLookupView:UIView
{
    private readonly UIView panel=new(){BackgroundColor=UIColor.FromRGB(143,105,44),ClipsToBounds=true};
    private readonly UIImageView wood;
    private readonly UILabel title=new(){Font=EoTypography.Body(19),TextColor=UIColor.FromRGB(245,225,178)};
    private readonly UITextField query=new(){Placeholder="Item name or ID",TextColor=UIColor.FromRGB(245,225,178),BackgroundColor=UIColor.FromRGB(49,38,22),Font=EoTypography.Body(17),AutocorrectionType=UITextAutocorrectionType.No,ReturnKeyType=UIReturnKeyType.Search,AccessibilityIdentifier="lookup-query"};
    private readonly UITextView body=new(){Editable=false,Selectable=true,BackgroundColor=UIColor.FromRGB(49,38,22),TextColor=UIColor.FromRGB(245,225,178),Font=EoTypography.Body(16),AccessibilityIdentifier="lookup-details"};
    private readonly UIScrollView choices=new(){Hidden=true,BackgroundColor=UIColor.FromRGB(49,38,22)};
    private readonly List<UIButton> rows=[];
    private readonly UIButton search=new HudButton(),close=new HudButton();
    private Action<string>? submitted;private Action<int>? selected;
    public event Action? Closed;
    public nfloat KeyboardTop {get;set;}=nfloat.MaxValue;
    public WorldLookupView(UIImage background,UIImage button)
    {
        PanelOutsideDismiss.Install(this,close);
        query.LeftView=new UIView(new CGRect(0,0,8,1));query.LeftViewMode=UITextFieldViewMode.Always;
        Hidden=true;AccessibilityViewIsModal=true;AccessibilityIdentifier="world-lookup";wood=new(background);
        AddSubview(panel);panel.AddSubviews(wood,title,query,body,choices,search,close);
        WoodPanelStyle.Apply(panel);
        foreach(var b in new[]{search,close})
        {b.SetBackgroundImage(button,UIControlState.Normal);b.SetTitleColor(UIColor.FromRGB(245,225,178),UIControlState.Normal);EoTypography.StyleAction(b,17);}
        search.AccessibilityIdentifier="lookup-search";close.AccessibilityIdentifier="lookup-close";
        close.SetTitle("Close",UIControlState.Normal);close.TouchUpInside+=(_,_)=>Hide();
        void Submit(){query.ResignFirstResponder();submitted?.Invoke(query.Text??"");}
        search.TouchUpInside+=(_,_)=>Submit();query.ShouldReturn=_=>{Submit();return false;};
    }
    public void Show(string heading,string input,bool searchable,Action<string> submit,Action<int>? select=null,string placeholder="Item name or ID")
    {
        title.Text=heading;query.Placeholder=placeholder;query.Text=input;query.Hidden=!searchable;submitted=submit;selected=select;
        search.SetTitle(searchable?"Search":"Refresh",UIControlState.Normal);Hidden=false;SetText(searchable?"Search by item name or ID.":"");SetNeedsLayout();
    }
    public void SetText(string text){choices.Hidden=true;body.Hidden=false;body.Text=text;body.ContentOffset=CGPoint.Empty;}
    public void SetChoices(IReadOnlyList<(int Id,string Name)> values)
    {
        foreach(var row in rows){row.RemoveFromSuperview();row.Dispose();}rows.Clear();
        foreach(var value in values)
        {
            var row=new UIButton(UIButtonType.System){HorizontalAlignment=UIControlContentHorizontalAlignment.Left};row.SetTitle($"{value.Name} · #{value.Id}",UIControlState.Normal);
            row.SetTitleColor(UIColor.FromRGB(245,225,178),UIControlState.Normal);row.TitleLabel!.Font=EoTypography.Body(17);row.TitleLabel.Lines=2;
            row.AccessibilityIdentifier=$"lookup-item-{value.Id}";row.TouchUpInside+=(_,_)=>selected?.Invoke(value.Id);choices.AddSubview(row);rows.Add(row);
        }
        choices.Hidden=false;body.Hidden=true;choices.ContentOffset=CGPoint.Empty;SetNeedsLayout();
    }
    public void Hide(){query.ResignFirstResponder();Hidden=true;submitted=null;selected=null;Closed?.Invoke();}
    public override void LayoutSubviews()
    {
        base.LayoutSubviews();var w=Math.Min(430,Bounds.Width-28);var top=SafeAreaInsets.Top+12;
        var bottom=Math.Min(Bounds.Height-SafeAreaInsets.Bottom-12,KeyboardTop-12);var h=Math.Max(0,Math.Min(570,bottom-top));
        panel.Frame=new CGRect((Bounds.Width-w)/2,top+(bottom-top-h)/2,w,h);wood.Frame=panel.Bounds;
        title.Frame=new CGRect(16,12,w-32,30);query.Frame=new CGRect(16,52,w-32,44);
        var contentTop=query.Hidden?52:106;body.Frame=choices.Frame=new CGRect(14,contentTop,w-28,Math.Max(0,h-contentTop-70));
        for(var i=0;i<rows.Count;i++)rows[i].Frame=new CGRect(10,i*52,choices.Bounds.Width-20,52);
        choices.ContentSize=new CGSize(choices.Bounds.Width,rows.Count*52);
        search.Frame=new CGRect(14,h-56,(w-42)/2,44);close.Frame=new CGRect(w/2+7,h-56,(w-42)/2,44);
    }
}
