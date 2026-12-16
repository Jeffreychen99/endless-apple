using CoreGraphics;
using UIKit;
using Endless.Apple.World;
namespace Endless.Apple.iOS;
public sealed partial class GameHudView
{
    private readonly UIButton[] inventoryPages=[new HudButton(),new HudButton(),new HudButton()];
    private void SetupInventoryPages(string root)
    {
        var art=new DesktopHudArt(root).ControlButton();images.Add(art);
        for(var i=0;i<inventoryPages.Length;i++)
        {
            var page=i;var button=inventoryPages[i];button.SetBackgroundImage(art,UIControlState.Normal);
            button.SetTitle($"{i+1}",UIControlState.Normal);button.TitleLabel!.Font=EoTypography.Body(17);
            button.SetTitleColor(UIColor.FromRGB(245,225,178),UIControlState.Normal);
            button.AccessibilityIdentifier=$"inventory-tab-{i+1}";button.AccessibilityLabel=$"Inventory tab {i+1}";
            button.AccessibilityHint="Drop an inventory item here to organize it in this tab";
            button.TouchUpInside+=(_,_)=>inventory.SelectPage(page);drawer.AddSubview(button);
        }
        inventory.PageChanged+=()=>{selectedItem=null;selectedDescriptor=null;RefreshPanel();};
        inventory.PageAtDropPoint=point=>
        {
            if(selected!="Bag" || !expanded || sceneLocked || inventoryUnsupported || Window is null)return null;
            var local=drawer.ConvertPointFromView(point,Window);
            for(var i=0;i<inventoryPages.Length;i++)if(!inventoryPages[i].Hidden && inventoryPages[i].Frame.Contains(local))return i;
            return null;
        };
    }
    private void RefreshInventoryPages()
    {
        for(var i=0;i<inventoryPages.Length;i++)
        {
            inventoryPages[i].Hidden=selected!="Bag";
            inventoryPages[i].Selected=inventory.ActivePage==i;
            inventoryPages[i].AccessibilityValue=inventory.ActivePage==i?"Selected":"";
        }
    }
}
