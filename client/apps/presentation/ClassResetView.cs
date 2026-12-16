using CoreGraphics;
using UIKit;
using Endless.Apple.Protocol;
using Endless.Apple.World;
namespace Endless.Apple.iOS;

internal sealed class ClassResetView:UIView
{
    private readonly UIView panel=new(){BackgroundColor=UIColor.FromRGB(143,105,44),ClipsToBounds=true};
    private readonly UIScrollView list=new();
    private readonly UILabel title=new(){Font=EoTypography.Body(19),TextColor=UIColor.FromRGB(245,225,178),Lines=2};
    private readonly UILabel review=new(){Font=EoTypography.Body(17),TextColor=UIColor.FromRGB(245,225,178),Lines=0};
    private readonly UIView reviewWell=new(){BackgroundColor=UIColor.FromRGB(49,38,22)};
    private readonly UIButton close=new HudButton(),accept=new HudButton();
    private readonly UIImage wood,button;
    private readonly ClassCatalog classes;
    private readonly List<UIButton> options=[];
    private ItemDescriptor? item;
    private string itemName="";
    private int? ownClass;
    private int selection;
    private Func<ItemDescriptor,int,bool>? allowed;
    private Func<int,bool>? questAllowed;
    private Action<int>? questRequest;
    private Action? questDismiss;
    private bool Allowed(int id)=>questRequest is not null?questAllowed?.Invoke(id)==true:item is {} chosen && allowed?.Invoke(chosen,id)==true;
    public event Action<ItemDescriptor,int>? Requested;
    public ClassResetView(string root,string prefix="class-reset")
    {
        PanelOutsideDismiss.Install(this,close);
        Hidden=true;AccessibilityIdentifier=prefix;AccessibilityViewIsModal=true;
        classes=ClientAssets.For(root).Store.Classes;wood=new DesktopLoginArt(root).CleanPanel();button=new DesktopHudArt(root).Button();
        panel.AddSubview(new UIImageView(wood));AddSubview(panel);panel.AddSubviews(title,list,reviewWell,close,accept);reviewWell.AddSubview(review);
        reviewWell.Layer.BorderWidth=2;reviewWell.Layer.BorderColor=UIColor.FromRGB(45,29,11).CGColor;
        list.BackgroundColor=UIColor.FromRGB(49,38,22);list.Layer.BorderWidth=2;list.Layer.BorderColor=UIColor.FromRGB(45,29,11).CGColor;
        review.AccessibilityIdentifier=prefix+"-review";
        foreach(var b in new[]{close,accept})Style(b);
        close.AccessibilityIdentifier=prefix+"-cancel";accept.AccessibilityIdentifier=prefix+"-confirm";
        close.TouchUpInside+=(_,_)=>{if(selection>0){selection=0;Refresh();}else {var dismiss=questDismiss;Hide();dismiss?.Invoke();}};
        accept.SetTitle("Change class",UIControlState.Normal);
        accept.TouchUpInside+=(_,_)=>{if(selection>0 && Allowed(selection)){var id=selection;var chosen=item;var request=questRequest;Hide();if(request is not null)request(id);else if(chosen is not null)Requested?.Invoke(chosen,id);}};
        for(var id=1;id<=classes.Count;id++)
        {
            var choice=id;var b=new HudButton{IsTextAction=false,AccessibilityIdentifier=$"{prefix}-option-{id}"};Style(b);
            b.SetTitle(classes.Find(id),UIControlState.Normal);b.TouchUpInside+=(_,_)=>{selection=choice;Refresh();};options.Add(b);list.AddSubview(b);
        }
    }
    private void Style(UIButton b)
    {b.SetBackgroundImage(button,UIControlState.Normal);b.TitleLabel!.Font=EoTypography.Body(17);b.SetTitleColor(UIColor.FromRGB(245,225,178),UIControlState.Normal);b.SetTitleColor(UIColor.FromRGB(143,123,87),UIControlState.Disabled);}
    public void Show(ItemDescriptor descriptor,string name,int? characterClass,Func<ItemDescriptor,int,bool> canChange)
    {questRequest=null;questAllowed=null;questDismiss=null;item=descriptor;itemName=name;ownClass=characterClass;allowed=canChange;selection=0;list.ContentOffset=CGPoint.Empty;Hidden=false;Refresh();}
    public void ShowQuest(int characterClass,Func<int,bool> canChange,Action<int> selected,Action dismissed)
    {item=null;allowed=null;ownClass=characterClass;questAllowed=canChange;questRequest=selected;questDismiss=dismissed;selection=0;list.ContentOffset=CGPoint.Empty;Hidden=false;Refresh();}
    public void Update(WorldInventory? bag,bool pending,int? characterClass)
    {
        if(Hidden)return;
        if(pending || characterClass!=ownClass || bag?.Entries.Any(e=>e.Descriptor==item && e.Amount>0)!=true){Hide();return;}
        Refresh();
    }
    public void Hide(){Hidden=true;item=null;selection=0;allowed=null;questRequest=null;questAllowed=null;questDismiss=null;}
    private void Refresh()
    {
        title.Text=selection>0?"Review class change":"Choose a class";
        list.Hidden=selection>0;reviewWell.Hidden=accept.Hidden=selection==0;
        review.Text=selection>0?$"Change your class to {classes.Find(selection)}?\n\n"+(questRequest is not null?"This submits your quest choice.":$"This consumes one {itemName}."):null;
        close.SetTitle(selection>0?"Back":"Cancel",UIControlState.Normal);
        for(var i=0;i<options.Count;i++)
        {options[i].SetTitle(classes.Find(i+1)+(i+1==ownClass?" · current":""),UIControlState.Normal);options[i].Enabled=i+1!=ownClass && Allowed(i+1);}
        accept.Enabled=selection>0 && Allowed(selection);SetNeedsLayout();
    }
    public override void LayoutSubviews()
    {
        base.LayoutSubviews();var w=Math.Min(430,Bounds.Width-28);var h=Math.Min(selection>0?320:570,Bounds.Height-SafeAreaInsets.Top-SafeAreaInsets.Bottom-24);
        panel.Frame=new CGRect((Bounds.Width-w)/2,SafeAreaInsets.Top+(Bounds.Height-SafeAreaInsets.Top-SafeAreaInsets.Bottom-h)/2,w,h);panel.Subviews[0].Frame=panel.Bounds;
        title.Frame=new CGRect(16,12,w-32,46);list.Frame=new CGRect(14,68,w-28,h-142);
        for(var i=0;i<options.Count;i++)options[i].Frame=new CGRect(8,8+i*52,w-44,46);list.ContentSize=new CGSize(w-28,options.Count*52+16);
        reviewWell.Frame=list.Frame;review.Frame=new CGRect(16,14,w-60,reviewWell.Bounds.Height-28);var half=(w-42)/2;close.Frame=new CGRect(14,h-58,half,44);accept.Frame=new CGRect(w/2+7,h-58,half,44);
    }
    protected override void Dispose(bool disposing){if(disposing){foreach(var option in options)option.Dispose();wood.Dispose();button.Dispose();}base.Dispose(disposing);}
}
