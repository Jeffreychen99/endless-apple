#if DEBUG && MACCATALYST
using CoreGraphics;
using UIKit;
using Endless.Apple.Protocol;
using Endless.Apple.World;
namespace Endless.Apple.iOS;
public sealed partial class ConnectionViewController
{
    private void ShowPhoneAuctionPreview()
    {
        foreach(var child in View!.Subviews)child.RemoveFromSuperview();
        var root=ClientBundle.WorldAssets;var art=new DesktopLoginArt(root,"classic");
        using var wood=art.CleanPanel();using var plaque=art.BlankPlaque();
        var canvas=new UIView(new CGRect(0,0,1020,540)){BackgroundColor=UIColor.FromRGB(44,34,23)};View.AddSubview(canvas);
        var panels=new List<PhoneAuctionMarketPreview>();
        for(var i=0;i<3;i++)
        {
            var panel=new PhoneAuctionMarketPreview(wood,plaque,root,ClientAssets.For(root).Store.Items){Frame=new CGRect(i*340,0,320,480),KeyboardTop=i==0?nfloat.MaxValue:280};
            panels.Add(panel);canvas.AddSubview(panel);panel.Show();
            panel.SetRows([new("Royal Archer Armor\nSeller: Traveler\nPrice: 1,200 Eons",()=>{}),new("Archer Bow\nSeller: Example\nPrice: 600 Eons",()=>{})]);
            panel.SetStatus("Select an item to review its listing.");
            if(i==0)
            {
                panel.PreviewOwn();panel.SetCollectionAttention(false,true);
                panel.SetRows([new("Cotton ×20\n125 Eons · Sold to Traveler · Tap to collect",()=>{},Sold:true),new("Archer Bow ×1\n600 Eons · Tap to remove",()=>{})]);
                panel.SetCollectAction(()=>{});panel.SetStatus("Your current listings.");
            }
            if(i==2)panel.PreviewSale("Airguard Feathers");
        }
        void Layout(UIView view){view.SetNeedsLayout();view.LayoutIfNeeded();foreach(var child in view.Subviews)Layout(child);}
        Layout(canvas);panels[1].PreviewFocus(false);panels[2].PreviewFocus(true);Layout(canvas);
        foreach(var panel in panels)panel.VerifyPreviewLayout();
        using var format=new UIGraphicsImageRendererFormat{Scale=2,Opaque=true};
        using var renderer=new UIGraphicsImageRenderer(canvas.Bounds.Size,format);
        using var image=renderer.CreateImage(context=>canvas.Layer.RenderInContext(context.CGContext));
        using var png=image.AsPNG();File.WriteAllBytes("/tmp/eo-phone-auction.png",png!.ToArray());
        Console.WriteLine("PHONE_AUCTION_PREVIEW_PASS");Environment.Exit(0);
    }
    private void ShowCompactPanelsPreview()
    {
        foreach(var child in View!.Subviews)child.RemoveFromSuperview();
        var root=ClientBundle.WorldAssets;var art=new DesktopLoginArt(root,"classic");
        using var wood=art.CleanPanel();using var plaque=art.BlankPlaque();using var control=art.BlankPlaque(control:true);
        var canvas=new UIView(new CGRect(0,0,1020,540)){BackgroundColor=UIColor.FromRGB(44,34,23)};View.AddSubview(canvas);
        using var confirmation=new WorldConfirmationView(wood,plaque){Frame=new CGRect(0,0,320,320)};canvas.AddSubview(confirmation);
        confirmation.Show("Review item transfer",string.Join("\n\n",Enumerable.Repeat("Check the recipient and quantity before confirming. This action sends the selected items to the other player.",4)),"Confirm",()=>{},()=>{});
        using var lookup=new WorldLookupView(wood,plaque){Frame=new CGRect(340,0,320,480),KeyboardTop=230};canvas.AddSubview(lookup);
        lookup.Show("Item lookup","archer",true,_=>{});lookup.SetChoices([(1,"Royal Archer Armor"),(2,"Archer Bow")]);
        var designer=new PhoneCharacterDesigner(new WorldArtwork(root),new CharacterCreationLimits(8,35,12));AddChildViewController(designer);canvas.AddSubview(designer.View!);designer.DidMoveToParentViewController(this);
        designer.View!.Frame=new CGRect(680,0,320,480);
        void Layout(UIView view){view.SetNeedsLayout();view.LayoutIfNeeded();foreach(var child in view.Subviews)Layout(child);}
        Layout(canvas);designer.PreviewStyle(wood,plaque,control,true);Layout(designer.View!);
        using var format=new UIGraphicsImageRendererFormat{Scale=2,Opaque=true};
        using var renderer=new UIGraphicsImageRenderer(canvas.Bounds.Size,format);
        using var image=renderer.CreateImage(context=>canvas.Layer.RenderInContext(context.CGContext));
        using var png=image.AsPNG();File.WriteAllBytes("/tmp/eo-compact-panels.png",png!.ToArray());
        Console.WriteLine("COMPACT_PANELS_PREVIEW_SAVED");Environment.Exit(0);
    }
    private void ShowPhoneFormsNativePreview()
    {
        foreach(var child in View!.Subviews)child.RemoveFromSuperview();
        var root=ClientBundle.WorldAssets;var art=new DesktopLoginArt(root,"classic");
        using var wood=art.CleanPanel();using var plaque=art.BlankPlaque();
        var canvas=new UIView(new CGRect(0,0,1360,540)){BackgroundColor=UIColor.FromRGB(44,34,23)};View.AddSubview(canvas);
        var world=new RechargedWorldState(1);
        PhoneServiceForm[] panels=[new PhoneWaypoints(world,root),
            new PhoneWeddingChecklist(root,null,new WeddingPrompt(WeddingStep.Options,120,"Traveler"),_=>true,_=>false,()=>{}),
            new PhoneConfirmation(null,"Collect sale proceeds","Collect proceeds from the sold listings? This example uses the actual compact phone confirmation form.","Collect all",()=>{},()=>{}),
            new PhoneEventSchedule(root,[new("Ocean event",90,1,true,392,100),new("Arena",15,3,false,0,30)],()=>{})];
        for(var i=0;i<panels.Length;i++)
        {
            var panel=panels[i];AddChildViewController(panel);canvas.AddSubview(panel.View!);panel.DidMoveToParentViewController(this);
            panel.View!.Frame=new CGRect(i*340,0,320,480);
            if(panel is PhoneWaypoints travel)travel.PreviewDirectory(new WaypointDirectory(1,[new(1,1,3,4,2),new(2,392,1,4,2)]));
            panel.PreviewMaterial(wood,plaque);
        }
        void Layout(UIView view){view.SetNeedsLayout();view.LayoutIfNeeded();foreach(var child in view.Subviews)Layout(child);}
        Layout(canvas);
        foreach(var panel in panels){panel.ViewDidLayoutSubviews();Layout(panel.View!);panel.VerifyLayoutBounds();}
        using var format=new UIGraphicsImageRendererFormat{Scale=2,Opaque=true};
        using var renderer=new UIGraphicsImageRenderer(canvas.Bounds.Size,format);
        using var image=renderer.CreateImage(context=>canvas.Layer.RenderInContext(context.CGContext));
        using var png=image.AsPNG();File.WriteAllBytes("/tmp/eo-phone-forms-native.png",png!.ToArray());
        Console.WriteLine("PHONE_FORMS_NATIVE_PREVIEW_PASS");Environment.Exit(0);
    }
}
#endif
