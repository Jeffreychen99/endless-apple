using CoreGraphics;
using UIKit;
using Endless.Apple.Protocol;
namespace Endless.Apple.iOS;

/// <summary>Desktop player context actions with independent mobile touch targets.</summary>
internal sealed partial class PlayerOptionsView : UIView
{
    private readonly UIControl dismiss=new();
    private readonly UIView panel=new();
    private readonly UILabel name=new(){Font=EoTypography.Body(16.5f),TextColor=UIColor.FromRGB(245,225,178),Lines=1,LineBreakMode=UILineBreakMode.TailTruncation};
    private readonly UIButton inspect=new HudButton(),trade=new HudButton(),invite=new HudButton(),join=new HudButton();
    private readonly UIImage[] images;
    private CGPoint anchor;
    public WorldActor? Target {get;private set;}
    public event Action<WorldActor>? InspectRequested,TradeRequested;
    public event Action<WorldActor,int>? PartyRequested;
    public Func<int,int,bool>? CanParty {get;set;}
    public Func<int,bool>? CanTrade {get;set;}
    public void RefreshTrade()
    {trade.Enabled=Target is {} target && CanTrade?.Invoke(target.Id)==true;invite.Enabled=Target is {} i && CanParty?.Invoke(1,i.Id)==true;join.Enabled=Target is {} j && CanParty?.Invoke(0,j.Id)==true;}
    public PlayerOptionsView(string root)
    {
        Hidden=true;AccessibilityViewIsModal=true;AccessibilityIdentifier="player-options";
        AddSubview(dismiss);dismiss.TouchUpInside+=(_,_)=>Hide();
        var art=new DesktopHudArt(root);
        images=[art.Button(),art.Crop(41,14,11,60,14,true),art.Crop(41,14,67,60,14,true),new DesktopLoginArt(root).CleanPanel()];
        var background=new UIImageView(images[3]){Frame=panel.Bounds,AutoresizingMask=UIViewAutoresizing.FlexibleWidth|UIViewAutoresizing.FlexibleHeight,UserInteractionEnabled=false};
        background.Layer.MagnificationFilter=CoreAnimation.CALayer.FilterNearest;panel.AddSubview(background);
        AddSubview(panel);panel.AddSubview(name);
        var index=1;
        foreach(var button in new[]{inspect,trade})
        {
            button.SetBackgroundImage(images[0],UIControlState.Normal);button.SetBackgroundImage(images[0],UIControlState.Disabled);
#if MACCATALYST
            var lettering=new UIImageView(images[index++]){ContentMode=UIViewContentMode.ScaleAspectFit,UserInteractionEnabled=false,Tag=1};
            lettering.Layer.MagnificationFilter=CoreAnimation.CALayer.FilterNearest;
            button.AddSubview(lettering);
#else
            button.SetTitle(index++==1?"Paperdoll":"Trade",UIControlState.Normal);
            EoTypography.StyleAction(button,16.5f);
#endif
            panel.AddSubview(button);
        }
        inspect.AccessibilityLabel="Inspect paperdoll";inspect.AccessibilityIdentifier="player-inspect";
        trade.AccessibilityLabel="Trade with player";trade.AccessibilityIdentifier="player-trade";trade.Enabled=false;
        trade.TouchUpInside+=(_,_)=>{var target=Target;if(target is null || CanTrade?.Invoke(target.Id)!=true)return;Hide();TradeRequested?.Invoke(target);};
        foreach(var (b,text,kind,id) in new[]{(invite,"Invite to party",1,"player-party-invite"),(join,"Ask to join party",0,"player-party-join")})
        {
            b.SetBackgroundImage(images[0],UIControlState.Normal);b.SetTitle(text,UIControlState.Normal);EoTypography.StyleAction(b,16.5f);
            b.SetTitleColor(UIColor.FromRGB(245,225,178),UIControlState.Normal);b.SetTitleColor(UIColor.FromRGB(143,123,87),UIControlState.Disabled);b.AccessibilityIdentifier=id;
            b.TouchUpInside+=(_,_)=>{var target=Target;if(target is null || CanParty?.Invoke(kind,target.Id)!=true)return;Hide();PartyRequested?.Invoke(target,kind);};panel.AddSubview(b);
        }
#if MACCATALYST
        SetupDesktopActions(art,background);
#endif
        inspect.TouchUpInside+=(_,_)=>{var target=Target;Hide();if(target is not null)InspectRequested?.Invoke(target);};
    }
    public void Show(WorldActor actor,CGPoint point){Target=actor;anchor=point;name.Text=actor.Name;Hidden=false;RefreshTrade();SetNeedsLayout();}
    public void Hide(){Hidden=true;Target=null;}
    public override void LayoutSubviews()
    {
        base.LayoutSubviews();dismiss.Frame=Bounds;
#if MACCATALYST
        LayoutDesktopActions();return;
#else
        const int width=210,height=242;
        panel.Frame=new CGRect(Math.Clamp(anchor.X+12,8,Math.Max(8,Bounds.Width-width-8)),Math.Clamp(anchor.Y-36,SafeAreaInsets.Top+8,Math.Max(SafeAreaInsets.Top+8,Bounds.Height-SafeAreaInsets.Bottom-height-8)),width,height);
        name.Frame=new CGRect(10,6,width-20,28);
        inspect.Frame=new CGRect(10,38,width-20,44);trade.Frame=new CGRect(10,88,width-20,44);invite.Frame=new CGRect(10,138,width-20,44);join.Frame=new CGRect(10,188,width-20,44);
#endif
    }
    protected override void Dispose(bool disposing){
        if(disposing)
        {
#if MACCATALYST
            foreach(var image in desktopImages)image.Dispose();
#endif
            foreach(var image in images)image.Dispose();
        }
        base.Dispose(disposing);
    }
}
