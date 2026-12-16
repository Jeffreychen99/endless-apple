#if MACCATALYST
using CoreAnimation;
using CoreGraphics;
using Endless.Apple.Protocol;
using Endless.Apple.World;
using UIKit;

namespace Endless.Apple.iOS;

internal sealed class DesktopWaterSource(string root,WorldWaterSource source,ItemCatalog items,
    Func<int,bool> eligible,Func<WorldWaterSource,ItemDescriptor,bool> fill,Func<bool> close)
    :DesktopBitmapPanel(root,75,new CGRect(380,130,222,162))
{
    private UILabel? status;
    private UIButton? select,submit,exit;
    private readonly UIView level=new(){BackgroundColor=UIColor.FromRGB(61,126,161),Frame=new CGRect(115,107,35,0)};
    private readonly UIImageView icon=new(){Frame=new CGRect(58,56,40,45),ContentMode=UIViewContentMode.ScaleAspectFit,UserInteractionEnabled=false};
    private readonly InventoryItemArt art=new(root,items);
    private ItemDescriptor? container;
    private WorldInventory? shownBag;
    private bool animating;
    internal WorldWaterSource Source=>source;

    public override void ViewDidLoad()
    {
        base.ViewDidLoad();
        Text(source.Name.Length==0?"Water source":source.Name,new CGRect(16,16,187,23));
        status=Text("",new CGRect(16,107,187,13));status.Font=EoTypography.Body(10);status.TextAlignment=UITextAlignment.Center;
        select=Button("",new CGRect(49,51,58,58));
        select.AccessibilityLabel="Choose an empty container";select.ShowsMenuAsPrimaryAction=true;
        Canvas.AddSubview(icon);Canvas.AddSubview(level);
        icon.Layer.MagnificationFilter=CALayer.FilterNearest;
        submit=Button("Fill",new CGRect(22,120,82,27),Fill);
        exit=DismissButton("Close",new CGRect(118,120,82,27),()=>{if(close())DismissViewController(false,null);});
        foreach(var button in new[]{submit,exit})
        {
            using var plaque=new DesktopHudArt(AssetRoot).Button();button.SetBackgroundImage(plaque,UIControlState.Normal);
        }
    }
    private void Fill()
    {
        if(submit?.Enabled!=true || container is not {} item)return;
        if(fill(source,item)){submit.Enabled=select!.Enabled=exit!.Enabled=false;status!.Text="Filling…";}
        else status!.Text="Container unavailable.";
    }
    internal void Update(WorldInventory? bag,bool choosing,string? note,long? remaining)
    {
        if(!IsViewLoaded || status is null || select is null || submit is null || exit is null)return;
        if(!ReferenceEquals(bag,shownBag))
        {
            shownBag=bag;
            var owned=bag?.Entries.Where(entry=>entry.Amount>0 && entry.Descriptor is not null && eligible(entry.ItemId)).ToArray()??[];
            if(container is not null && !owned.Any(entry=>entry.Descriptor==container))Choose(null);
            var options=owned.Select(entry=>UIAction.Create($"{items.Find(entry.ItemId)?.Name??"Container"} ×{entry.Amount}",
                null,null,_=>Choose(entry.Descriptor))).Cast<UIMenuElement>().ToArray();
            select.Menu=UIMenu.Create("Choose an empty container",options);
            select.SetTitle(owned.Length==0?"Empty":"Choose",UIControlState.Normal);
            if(owned.Length==1 && container is null)Choose(owned[0].Descriptor);
        }
        exit.Enabled=choosing;select.Enabled=choosing && select.Menu?.Children.Length>0;
        submit.Enabled=choosing && container is not null;
        status.Text=note??(select.Enabled?"":"No empty container.");
        if(remaining is not {} time || animating)return;
        animating=true;
        var height=55*(1-Math.Clamp(time,0,5000)/5000.0);
        level.Frame=new CGRect(115,107-height,35,height);
        UIView.Animate(time/1000.0,0,UIViewAnimationOptions.CurveLinear,()=>level.Frame=new CGRect(115,52,35,55),()=>{});
    }
    private void Choose(ItemDescriptor? choice)
    {
        container=choice;icon.Image=choice is null?null:art.Get(choice.ItemId);
        select!.SetTitle(choice is null?"Choose":"",UIControlState.Normal);
        select.AccessibilityValue=choice is null?null:items.Find(choice.ItemId)?.Name;
        submit!.Enabled=choice is not null;
    }
    protected override void Dispose(bool disposing){if(disposing){if(select is not null)select.Menu=null;level.Layer.RemoveAllAnimations();art.Dispose();}base.Dispose(disposing);}
#if DEBUG
    internal void VerifyPreview(WorldInventory inventory)
    {
        Update(inventory,true,null,null);
        View!.LayoutIfNeeded();
        if(submit?.Enabled!=true || container is null)throw new InvalidOperationException("Water source did not show the owned container.");
        using var renderer=new UIGraphicsImageRenderer(View.Bounds.Size);
        using var image=renderer.CreateImage(context=>View.Layer.RenderInContext(context.CGContext));
        using var png=image.AsPNG();File.WriteAllBytes("/tmp/mac-water-source-preview.png",png!.ToArray());
    }
#endif
}

public sealed partial class GameHudView
{
    private DesktopWaterSource? waterSourcePanel;
    internal void UpdateWaterSource(RechargedWorldState world)
    {
        var source=sceneLocked || world.HumanVerificationRequired?null:world.WaterSource;
        if(waterSourcePanel is {} shown)
        {
            if(ReferenceEquals(source,shown.Source))
            {
                shown.Update(world.Inventory,world.WaterChoosing,world.WaterStatus,world.WaterFillRemaining);return;
            }
            waterSourcePanel=null;
            if(shown.PresentingViewController is not null)shown.DismissViewController(false,shown.Dispose);
            else shown.Dispose();
        }
        if(source is null || Window?.RootViewController is not {} host || host.PresentedViewController is not null)return;
        var panel=new DesktopWaterSource(desktopAssetRoot,source,itemCatalog,world.CanFillContainer,world.BeginWaterFill,world.CloseWaterSource)
            {ModalPresentationStyle=UIModalPresentationStyle.OverFullScreen,ModalInPresentation=true};
        waterSourcePanel=panel;StopControls();
        host.PresentViewController(panel,false,()=>panel.Update(world.Inventory,world.WaterChoosing,world.WaterStatus,world.WaterFillRemaining));
    }
}
#endif
