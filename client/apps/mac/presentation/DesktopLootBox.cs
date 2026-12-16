#if MACCATALYST
using CoreAnimation;
using CoreGraphics;
using Endless.Apple.Protocol;
using Endless.Apple.World;
using UIKit;
namespace Endless.Apple.iOS;

internal sealed class DesktopLootBox(string root,ItemCatalog items,LootBoxOffer offer,RechargedWorldState world)
    :DesktopBitmapPanel(root,82,new CGRect(170,30,320,250))
{
    internal LootBoxOffer Offer=>offer;
    private readonly InventoryItemArt art=new(root,items);
    private readonly UIScrollView rewards=new(){Frame=new CGRect(18,45,270,135)};
    private UILabel? detail;
    private UIButton? open;
    private (LootBoxResult?,bool,string?)? shown;
    private string Name(int id)=>items.Find(id)?.Name??$"Item {id}";
    public override void ViewDidLoad()
    {
        base.ViewDidLoad();
        Text(offer.Name,new CGRect(21,9,277,24));Canvas.AddSubview(rewards);
        detail=Text("",new CGRect(20,180,266,22));
        open=Button("Open",new CGRect(65,210,87,30),()=>
        {
            if(world.LootBoxResult is not null)world.ViewLootBoxPrizes();
            else if(!world.RequestLootBox(offer))detail.Text=$"Requires {offer.Price} × {Name(offer.CostItem)}";
            Refresh();
        });
        DismissButton("Close",new CGRect(158,210,87,30),()=>{world.CloseLootBox();DismissViewController(false,null);});
        Refresh();
    }
    internal void Refresh()
    {
        if(detail is null || open is null)return;
        var state=(world.LootBoxResult,world.LootBoxPending,world.LootBoxStatus);
        if(shown==state)return;
        shown=state;
        foreach(var view in rewards.Subviews.OfType<HudButton>()){view.RemoveFromSuperview();view.Dispose();}
        bool result=world.LootBoxResult is not null;
        if(world.LootBoxResult is {} win)
        {
            AddItem(win.Item.ItemId,win.Amount,0,1);
            detail.Text=$"{win.Amount:N0} × {Name(win.Item.ItemId)}";
        }
        else
        {
            int columns=offer.Prizes.Count<5?Math.Max(1,offer.Prizes.Count):offer.Prizes.Count<7?3:4;
            for(int i=0;i<offer.Prizes.Count;i++)
            {
                var prize=offer.Prizes[i];
                AddItem(prize.ItemId,prize.Amount,i,columns);
            }
            detail.Text=world.LootBoxStatus??$"Cost: {offer.Price:N0} × {Name(offer.CostItem)}";
            rewards.ContentSize=new CGSize(270,Math.Max(135,45*((offer.Prizes.Count+columns-1)/columns)));
        }
        open.Enabled=!world.LootBoxPending;
        open.SetTitle(result?"Back":"Open",UIControlState.Normal);
    }
    private void AddItem(int id,int amount,int index,int columns)
    {
        var button=new HudButton{Frame=new CGRect((270-columns*63)/2+index%columns*63,index/columns*45+5,63,41),
            AccessibilityLabel=$"{amount:N0} × {Name(id)}"};
        button.SetImage(art.Get(id),UIControlState.Normal);
        if(button.ImageView is {} icon){icon.ContentMode=UIViewContentMode.ScaleAspectFit;icon.Layer.MagnificationFilter=CALayer.FilterNearest;}
        button.TouchUpInside+=(_,_)=>detail!.Text=button.AccessibilityLabel;
        rewards.AddSubview(button);
    }
    protected override void Dispose(bool disposing){if(disposing)art.Dispose();base.Dispose(disposing);}
}
public sealed partial class GameHudView
{
    private DesktopLootBox? lootBoxPanel;
    internal void UpdateLootBox(RechargedWorldState world)
    {
        var offer=sceneLocked || world.HumanVerificationRequired?null:world.LootBox;
        if(lootBoxPanel is {} visible)
        {
            if(ReferenceEquals(visible.Offer,offer)){visible.Refresh();return;}
            lootBoxPanel=null;visible.DismissViewController(false,visible.Dispose);
        }
        if(offer is null || Window?.RootViewController is not {} host || host.PresentedViewController is not null)return;
        lootBoxPanel=new(desktopAssetRoot,itemCatalog,offer,world){ModalPresentationStyle=UIModalPresentationStyle.OverFullScreen,ModalInPresentation=true};
        StopControls();host.PresentViewController(lootBoxPanel,false,null);
    }
}
#endif
