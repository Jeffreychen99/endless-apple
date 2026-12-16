#if MACCATALYST
using CoreGraphics;
using Endless.Apple.Protocol;
using Endless.Apple.World;
using UIKit;

namespace Endless.Apple.iOS;

internal sealed class DesktopWeddingChecklist(string root,DialogCatalog? labels,WeddingPrompt prompt,
    Func<int,bool> affordable,Func<int,bool> submit,Action close):DesktopBitmapPanel(root,67,new CGRect(185,78,284,190))
{
    private const int RowHeight=16;
    private int flags=WeddingOptions.Default;
    private UIButton? reviewButton;
    private UILabel? total;
    private DesktopConfirmation? review;
    protected override UIImage Background()=>new DesktopHudArt(AssetRoot).CropCurrent(67,0,0,284,190);
    private string Label(int id,string fallback)=>labels?.Label(id)??fallback;
    private string Name(WeddingOption option)=>option.Label==0?option.Name:Label(option.Label,option.Name);
    public override void ViewDidLoad()
    {
        base.ViewDidLoad();
        Text(Label(665,"Wedding Options")+" · "+prompt.Partner,new CGRect(17,12,250,22));
        var rows=new UIScrollView(new CGRect(16,44,252,97)){AlwaysBounceVertical=false};
        Canvas.AddSubview(rows);
        var heading=Text(Label(670,"Wedding ceremony"),new CGRect(3,0,229,RowHeight));
        rows.AddSubview(heading);
        for(int i=0;i<WeddingOptions.Choices.Count;i++)
        {
            var option=WeddingOptions.Choices[i];int bit=1<<i;
            var row=new UIButton{Frame=new CGRect(0,(i+1)*RowHeight,248,RowHeight),
                AccessibilityLabel=Name(option),HorizontalAlignment=UIControlContentHorizontalAlignment.Left};
            row.TitleLabel!.Font=EoTypography.Body(11);
            row.SetTitleColor(UIColor.FromRGB(239,218,174),UIControlState.Normal);
            void Show()
            {
                bool selected=(flags&bit)!=0;
                var price=option.Eons==0?"":$"   +{option.Eons:N0}";
                row.SetTitle((selected?"[X]  ":"[  ]  ")+Name(option)+price,UIControlState.Normal);
                row.AccessibilityValue=selected?"On":"Off";
            }
            row.TouchUpInside+=(_,_)=>{flags^=bit;Show();Refresh();};
            Show();rows.AddSubview(row);
        }
        rows.ContentSize=new CGSize(252,(WeddingOptions.Choices.Count+1)*RowHeight);
        total=Text("",new CGRect(17,144,250,12));total.Font=EoTypography.Body(9);
        reviewButton=Button("Review",new CGRect(48,156,90,27),Review);
        DismissButton("Close",new CGRect(144,156,90,27),()=>{close();DismissViewController(false,null);});
        Refresh();
    }
    internal void Refresh()
    {
        if(total is null || reviewButton is null)return;
        var cost=WeddingOptions.Price(flags);var caption=cost==0?"Total: Free":$"Total: {cost:N0} Eons";
        if(total.Text!=caption)total.Text=caption;
        var enabled=affordable(flags);
        if(reviewButton.Enabled!=enabled)reviewButton.Enabled=enabled;
    }
    private void Review()
    {
        if(review is not null || !affordable(flags))return;
        int reviewed=flags,cost=WeddingOptions.Price(reviewed);
        string price=cost==0?"No charge.":$"Total: {cost:N0} Eons.";
        string selected=string.Join(", ",WeddingOptions.Choices.Where((_,i)=>(reviewed&(1<<i))!=0).Select(Name));
        var message=$"Start the wedding with {prompt.Partner}?\n{price}"+(selected.Length==0?"":$"\n{selected}");
        review=new DesktopConfirmation(labels,Label(667,"Wedding Confirmation"),message,"Start wedding",
            ()=>{submit(reviewed);Refresh();},()=>review=null);
        review.Open(this);
    }
    internal void CloseReview()=>review?.Close();
#if DEBUG
    internal async Task VerifyPreview()
    {
        var options=Canvas.Subviews.OfType<UIScrollView>().Single().Subviews.OfType<UIButton>().ToArray();
        if(options.Length!=7 || flags!=1)throw new InvalidOperationException("Wedding checklist did not start at the official defaults.");
        options[6].SendActionForControlEvents(UIControlEvent.TouchUpInside);
        if(flags!=65 || total?.Text!="Total: 12,000 Eons")throw new InvalidOperationException("Giveaway flag or price is wrong.");
        var rows=options[0].Superview as UIScrollView??throw new InvalidOperationException("Missing scroll view.");
        rows.ContentOffset=new CGPoint(0,rows.ContentSize.Height-rows.Bounds.Height);
        if(options[6].Frame.GetMaxY()>rows.ContentOffset.Y+rows.Bounds.Height)throw new InvalidOperationException("Last choice is clipped.");
        View!.LayoutIfNeeded();Capture(View,"options");
        Review();await Task.Delay(200);
        if(review?.View is not {} screen)throw new InvalidOperationException("Wedding cost review missing.");
        screen.LayoutIfNeeded();Capture(screen,"review");
        CloseReview();await Task.Delay(200);
    }
    private static void Capture(UIView view,string page)
    {
        using var renderer=new UIGraphicsImageRenderer(view.Bounds.Size);
        using var image=renderer.CreateImage(context=>view.Layer.RenderInContext(context.CGContext));
        using var png=image.AsPNG();File.WriteAllBytes($"/tmp/mac-wedding-checklist-{page}.png",png!.ToArray());
    }
#endif
}
#endif
