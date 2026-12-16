using CoreGraphics;
using UIKit;
using Foundation;
using Endless.Apple.Protocol;
using Endless.Apple.World;
namespace Endless.Apple.iOS;

/// <summary>The complete desktop 276x123 card stays at one uniform scale.</summary>
internal sealed class CharacterCard : UIView
{
    private readonly UIImageView panel,portrait;
    private readonly int verticalPadding;
    private readonly UILabel name,level;
    private readonly HudButton login=new();
#if MACCATALYST
    private HudButton? delete;
#endif
    private readonly List<UIImage> images=[];
#if MACCATALYST
    private readonly UIImage?[] portraitAngles=new UIImage?[4];
    private int portraitDirection;
#endif
    public bool Pending {set=>login.Enabled=!value;}
    public CharacterCard(RechargedCharacter character,DesktopLoginArt art,WorldArtwork artwork,Action select,Action? requestDeletion=null,int verticalPadding=0)
    {
        this.verticalPadding=verticalPadding;
        panel=new UIImageView(art.CharacterPanel(verticalPadding)){ContentMode=UIViewContentMode.ScaleAspectFit};
        images.Add(panel.Image!);panel.Layer.MagnificationFilter=CoreAnimation.CALayer.FilterNearest;AddSubview(panel);
        portrait=new UIImageView{ContentMode=UIViewContentMode.ScaleToFill};
        if(character.Appearance is {} appearance)
        {
            UIImage RenderDirection(int direction)
            {
                using var png=NSData.FromArray(WorldRenderer.Png(WorldRenderer.Portrait(appearance with {Direction=direction},artwork)));
                var image=UIImage.LoadFromData(png)!;images.Add(image);return image;
            }
            portrait.Image=RenderDirection(appearance.Direction);
#if MACCATALYST
            portraitDirection=appearance.Direction;
            portraitAngles[portraitDirection]=portrait.Image;
            portrait.UserInteractionEnabled=true;
            portrait.AccessibilityLabel=$"Rotate preview of {character.Name}";
            portrait.AddGestureRecognizer(new UITapGestureRecognizer(()=>
            {
                portraitDirection=(portraitDirection+1)%portraitAngles.Length;
                portrait.Image=portraitAngles[portraitDirection]??=RenderDirection(portraitDirection);
            }));
#endif
        }
        portrait.Layer.MagnificationFilter=CoreAnimation.CALayer.FilterNearest;AddSubview(portrait);
        name=new UILabel{Text=character.Name,TextAlignment=UITextAlignment.Center,TextColor=UIColor.FromRGB(237,221,176),AdjustsFontSizeToFitWidth=true,MinimumScaleFactor=.7f};AddSubview(name);
        level=new UILabel{Text=character.Level?.ToString()??"—",TextColor=UIColor.FromRGB(237,221,176)};AddSubview(level);
        AddSubview(login);art.Button(login,15,2,91,29);
#if MACCATALYST
        if(requestDeletion is not null)
        {
            delete=new HudButton{AccessibilityLabel=$"Delete {character.Name}"};AddSubview(delete);art.Button(delete,15,3,91,29);
            delete.TouchUpInside+=(_,_)=>requestDeletion();
        }
#endif
        login.TouchUpInside+=(_,_)=>select();login.AccessibilityLabel=$"Login as {character.Name}";
    }
    public override void LayoutSubviews()
    {
        base.LayoutSubviews();var scale=Bounds.Width/276;panel.Frame=new CGRect(0,0,Bounds.Width,(123+2*verticalPadding)*scale);
        // Same source-coordinate regions as desktop CharacterInfoPanel; no independent stretching.
        name.Frame=new CGRect(165*scale,(26+verticalPadding)*scale,89*scale,22*scale);name.Font=EoTypography.Body(11*scale);
        level.Frame=new CGRect(29*scale,(99+verticalPadding)*scale,40*scale,16*scale);level.Font=EoTypography.Body(11*scale);
        portrait.Frame=new CGRect(27*scale,(8+verticalPadding)*scale,100*scale,110*scale);
#if MACCATALYST
        login.Frame=new CGRect(150*scale,(54+verticalPadding)*scale,91*scale,29*scale);
        if(delete is not null)delete.Frame=new CGRect(150*scale,(86+verticalPadding)*scale,91*scale,29*scale);
#else
        login.Frame=new CGRect(161*scale,(62+verticalPadding)*scale,91*scale,44);
#endif
    }
    protected override void Dispose(bool disposing){if(disposing)foreach(var image in images)image.Dispose();base.Dispose(disposing);}
}
