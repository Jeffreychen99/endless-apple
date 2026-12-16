#if MACCATALYST
using CoreGraphics;
using Endless.Apple.Protocol;
using Endless.Apple.World;
using Foundation;
using UIKit;

namespace Endless.Apple.iOS;

internal sealed class DesktopBarber(RechargedWorldState world,BarberOffer offer,WorldArtwork artwork,WorldActor actor):DesktopDialogController
{
    internal static readonly CGSize PanelSize=new(425,193);
    internal BarberOffer Offer=>offer;
    private readonly UIImageView portrait=new(){Frame=new CGRect(308,22,102,118),ContentMode=UIViewContentMode.ScaleAspectFit};
    private readonly UILabel price=new(){Frame=new CGRect(39,151,160,27),TextAlignment=UITextAlignment.Center,TextColor=UIColor.FromRGB(244,219,160)};
    private readonly UIView board=new(){Frame=new CGRect(CGPoint.Empty,PanelSize)};
    private readonly List<UIButton> styles=[],swatches=[];
    private readonly UIButton buy=new HudButton();
    private UIImage? preview,background;
    private readonly List<UIImage> gallery=[];
    private int style=Math.Clamp(actor.HairStyle,0,offer.Styles),color=Math.Clamp(actor.HairColor,0,11),page;

    public override void ViewDidLoad()
    {
        base.ViewDidLoad();View!.BackgroundColor=UIColor.FromRGB(43,36,26);View.AddSubview(board);
        background=new DesktopHudArt(ClientBundle.WorldAssets).Crop(56,0,0,425,193);
        var backing=new UIImageView(background){Frame=board.Bounds};
        backing.Layer.MagnificationFilter=CoreAnimation.CALayer.FilterNearest;board.AddSubview(backing);
        void AddButton(UIButton b,string label,CGRect rect,Action action,bool text=false)
        {
            b.Frame=rect;b.AccessibilityLabel=label;
            if(text)
            {
                b.SetBackgroundImage(new DesktopLoginArt(ClientBundle.WorldAssets).BlankPlaque(),UIControlState.Normal);
                b.SetTitle(label,UIControlState.Normal);EoTypography.StyleAction(b,13);
            }
            b.TouchUpInside+=(_,_)=>action();board.AddSubview(b);
        }
        page=Math.Max(0,style-1)/16;
        for(int i=0;i<16;i++)
        {
            int index=i;var b=new UIButton();styles.Add(b);
            AddButton(b,"Hair style",new CGRect(30+i%8*32,30+i/8*36,31,34),()=>
            {style=page*16+index+1;DrawPortrait();});
        }
        for(int i=0;i<12;i++)
        {
            int index=i;var b=new UIButton();swatches.Add(b);
            AddButton(b,$"Hair color {i+1}",new CGRect(24+22*i,120,18,19),()=>{color=index;DrawGallery();DrawPortrait();});
        }
        var previous=new UIButton();var next=new UIButton();
        AddButton(previous,"Previous styles",new CGRect(11,25,18,38),()=>Turn(-1));previous.SetTitle("‹",UIControlState.Normal);
        AddButton(next,"Next styles",new CGRect(11,65,18,41),()=>Turn(1));next.SetTitle("›",UIControlState.Normal);
        var bald=new HudButton();AddButton(bald,"Bald",new CGRect(207,151,56,27),()=>{style=0;DrawPortrait();},true);
        AddButton(buy,"Buy",new CGRect(267,151,66,27),()=>{world.RequestHaircut(offer,style,color);Refresh();},true);
        KeyboardDismiss=new HudButton();
        AddButton(KeyboardDismiss,"Close",new CGRect(337,151,73,27),()=>{world.CloseBarber();DismissViewController(false,null);},true);
        portrait.Layer.MagnificationFilter=CoreAnimation.CALayer.FilterNearest;board.AddSubview(portrait);board.AddSubview(price);
        DrawGallery();DrawPortrait();
    }
    public override void ViewDidLayoutSubviews()
    {
        base.ViewDidLayoutSubviews();if(View is not {} view)return;
        var scale=(float)Math.Min(view.Bounds.Width/PanelSize.Width,view.Bounds.Height/PanelSize.Height);
        board.Transform=CGAffineTransform.MakeScale(scale,scale);board.Center=new CGPoint(view.Bounds.GetMidX(),view.Bounds.GetMidY());
    }
    private void Turn(int direction)
    {
        int count=(offer.Styles+15)/16;page=(page+count+direction)%count;DrawGallery();
    }
    private void DrawGallery()
    {
        foreach(var b in styles)b.SetImage(null,UIControlState.Normal);
        foreach(var image in gallery)image.Dispose();gallery.Clear();
        for(int i=0;i<styles.Count;i++)
        {
            int value=page*16+i+1;var b=styles[i];b.Hidden=value>offer.Styles;
            b.AccessibilityLabel=$"Hair style {value}";
            if(b.Hidden)continue;
            var sprite=WorldRenderer.HairSample(artwork,actor.Gender,value,color);
            if(sprite is null)continue;
            using var data=NSData.FromArray(WorldRenderer.Png(sprite));
            using var source=UIImage.LoadFromData(data)!;var image=source.ImageWithRenderingMode(UIImageRenderingMode.AlwaysOriginal);
            gallery.Add(image);b.SetImage(image,UIControlState.Normal);
            b.ImageView!.ContentMode=UIViewContentMode.ScaleAspectFit;
            b.ImageView.Layer.MagnificationFilter=CoreAnimation.CALayer.FilterNearest;
        }
        UpdateSelection();
    }
    private void UpdateSelection()
    {
        void Mark(UIButton b,bool selected)
        {b.Layer.BorderWidth=selected?1:0;b.Layer.BorderColor=UIColor.FromRGB(226,191,109).CGColor;}
        for(int i=0;i<styles.Count;i++)Mark(styles[i],style==page*16+i+1);
        for(int i=0;i<swatches.Count;i++)Mark(swatches[i],color==i);
    }
    private void DrawPortrait()
    {
        using var data=NSData.FromArray(WorldRenderer.Png(WorldRenderer.Portrait(actor with {HairStyle=style,HairColor=color},artwork)));
        var previous=preview;portrait.Image=preview=UIImage.LoadFromData(data);previous?.Dispose();UpdateSelection();Refresh();
    }
    internal void Refresh()
    {
        if(!IsViewLoaded)return;
        buy.Enabled=world.CanBuyHaircut(offer,style,color);
        price.Text=world.HaircutPending?"Waiting…":offer.Price(world.PlayerLevel) is {} cost?$"{cost:N0} eons":"Waiting for level…";
    }
    protected override void Dispose(bool disposing)
    {
        if(disposing){portrait.Image=null;preview?.Dispose();background?.Dispose();foreach(var image in gallery)image.Dispose();gallery.Clear();}
        base.Dispose(disposing);
    }
}

public sealed partial class GameHudView
{
    private DesktopBarber? desktopBarber;
    internal void UpdateBarber(RechargedWorldState world,WorldArtwork art)
    {
        var offer=sceneLocked || world.HumanVerificationRequired?null:world.HaircutOffer;
        if(desktopBarber is {} existing)
        {
            if(ReferenceEquals(existing.Offer,offer)){existing.Refresh();return;}
            desktopBarber=null;existing.DismissViewController(false,existing.Dispose);
        }
        if(offer is null || world.Player is not {} actor || Window?.RootViewController is not {} host || host.PresentedViewController is not null)return;
        var panel=new DesktopBarber(world,offer,art,actor){ModalPresentationStyle=UIModalPresentationStyle.FormSheet,ModalInPresentation=true,PreferredContentSize=DesktopBarber.PanelSize};
        StopControls();desktopBarber=panel;host.PresentViewController(panel,true,null);
    }
}
#endif
