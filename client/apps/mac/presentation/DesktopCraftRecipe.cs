#if MACCATALYST
using CoreAnimation;
using CoreGraphics;
using Endless.Apple.Protocol;
using UIKit;

namespace Endless.Apple.iOS;

// Recharged craft board and socket artwork from GFX002/74.
internal sealed class DesktopCraftRecipe(string root,ShopRecipe recipe,WorldInventory? bag,
    Func<int,string> name,Func<int,UIImage?> icon,int? warningGender,Func<bool> canCraft,Action craft)
    :DesktopBitmapPanel(root,74,new CGRect(170,30,290,260))
{
    private UIButton? craftButton;
    private UILabel? warning;
    private bool reviewingWarning;
    protected override UIImage Background()=>new DesktopHudArt(AssetRoot).CropCurrent(74,0,0,290,260);

    public override void ViewDidLoad()
    {
        base.ViewDidLoad();
        Text(name(recipe.ItemId),new CGRect(18,12,254,22));
        using var socket=new DesktopHudArt(AssetRoot).CropCurrent(74,290,1,77,69);
        var positions=recipe.Ingredients.Count switch
        {
            1=>new[]{new CGPoint(30,60)},
            2=>new[]{new CGPoint(18,60),new CGPoint(106,60)},
            3=>new[]{new CGPoint(60,60),new CGPoint(18,135),new CGPoint(106,135)},
            _=>new[]{new CGPoint(18,60),new CGPoint(106,60),new CGPoint(18,135),new CGPoint(106,135)}
        };
        for(var i=0;i<recipe.Ingredients.Count && i<positions.Length;i++)
        {
            var material=recipe.Ingredients[i];
            var owned=bag is null?0:ShopCraftTransaction.Count(bag,material.ItemId);
            DrawSocket(socket,material.ItemId,positions[i],$"{owned:N0} / {material.Amount:N0}",owned>=material.Amount);
        }
        var output=new CGPoint(recipe.Ingredients.Count==1?183:195,recipe.Ingredients.Count switch {3=>135,4=>99,_=>60});
        DrawSocket(socket,recipe.ItemId,output,"Result",true);
        if(recipe.Cost>0)
        {
            var funds=bag is null?0:ShopCraftTransaction.Count(bag,1);
            Text($"Fee {recipe.Cost:N0} {name(1)} · Carrying {funds:N0}",new CGRect(18,210,252,17));
        }
        craftButton=Button("Craft",new CGRect(165,230,95,24),Accept);
        craftButton.Enabled=canCraft();
        if(warningGender is {} gender)
        {
            warning=Text($"This item is for {(gender==0?"female":"male")} characters.",new CGRect(18,35,254,19));
            warning.TextColor=UIColor.FromRGB(249,152,122);
            warning.Hidden=true;
        }
        DismissButton("Back",new CGRect(24,230,95,24),Back);
    }

    private void DrawSocket(UIImage socket,int item,CGPoint at,string quantity,bool available)
    {
        var tile=new UIImageView(socket){Frame=new CGRect(at,new CGSize(77,69)),IsAccessibilityElement=true,
            AccessibilityLabel=$"{name(item)}, {quantity}"};
        tile.Layer.MagnificationFilter=tile.Layer.MinificationFilter=CALayer.FilterNearest;
        Canvas.AddSubview(tile);
        var art=new UIImageView(icon(item))
        {
            Frame=new CGRect(at.X+14,at.Y+14,49,35),ContentMode=UIViewContentMode.ScaleAspectFit
        };
        art.Layer.MagnificationFilter=art.Layer.MinificationFilter=CALayer.FilterNearest;
        Canvas.AddSubview(art);
        var label=Text(name(item),new CGRect(at.X+3,at.Y+3,71,13));
        label.TextAlignment=UITextAlignment.Center;label.Font=EoTypography.Body(10);
        var amount=Text(quantity,new CGRect(at.X+3,at.Y+51,71,15));
        amount.TextAlignment=UITextAlignment.Center;
        if(!available)amount.TextColor=UIColor.FromRGB(249,152,122);
    }

    private void Accept()
    {
        if(!canCraft())return;
        if(warning is not null && !reviewingWarning)
        {
            SetWarningReview(true);
            return;
        }
        craftButton!.Enabled=false;
        DismissViewController(false,null);
        craft();
    }

    private void Back()
    {
        if(reviewingWarning){SetWarningReview(false);return;}
        DismissViewController(false,null);
    }

    private void SetWarningReview(bool visible)
    {
        reviewingWarning=visible;
        warning!.Hidden=!visible;
        var title=visible?"Craft anyway":"Craft";
        craftButton!.SetTitle(title,UIControlState.Normal);
        craftButton.AccessibilityLabel=title;
    }

#if DEBUG
    internal bool PreviewWarningVisible=>warning is {Hidden:false};
    internal void VerifyBack()=>KeyboardDismiss?.SendActionForControlEvents(UIControlEvent.TouchUpInside);
    internal void VerifyCraft()=>craftButton?.SendActionForControlEvents(UIControlEvent.TouchUpInside);
#endif
}
#endif
