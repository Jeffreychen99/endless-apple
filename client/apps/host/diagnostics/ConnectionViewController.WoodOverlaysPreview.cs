#if DEBUG
using CoreGraphics;
using UIKit;
namespace Endless.Apple.iOS;
public sealed partial class ConnectionViewController
{
    // Real shared overlays at compact dimensions; no simulated world or session.
    private void ShowWoodOverlaysPreview()
    {
        using(var overlay=new UIView())using(var inside=new UIView())using(var close=new UIButton())
        {
            overlay.AddSubview(inside);inside.AddSubview(close);
            if(!PanelOutsideDismiss.AcceptsTouch(overlay,overlay,close) ||
                PanelOutsideDismiss.AcceptsTouch(overlay,inside,close) || PanelOutsideDismiss.AcceptsTouch(overlay,close,close))
                throw new InvalidOperationException("Outside dismissal crossed into panel content.");
            close.Enabled=false;
            if(PanelOutsideDismiss.AcceptsTouch(overlay,overlay,close))throw new InvalidOperationException("Dismissal bypassed disabled Close.");
            Console.WriteLine("PANEL_DISMISS_BOUNDARIES_PASSED");
        }
        foreach(var child in View!.Subviews)child.RemoveFromSuperview();
        var root=ClientBundle.WorldAssets;var art=new DesktopLoginArt(root,"classic");
        using var wood=art.CleanPanel();using var button=art.BlankPlaque();using var control=art.BlankPlaque(control:true);
        var board=new UIView(new CGRect(0,0,1179,660)){BackgroundColor=UIColor.FromRGB(44,34,23)};View.AddSubview(board);
        var labels=new[]{"Auction Market","Fast travel","Event schedule","Bank","Item lookup","Refresh world","Players","Audio"};
        var actions=labels.Select((label,index)=>new HudMenuAction("preview-"+index,label,()=>{})).ToArray();
        using var menu=new HudMoreMenu(wood,button,control,actions){Frame=new CGRect(0,0,393,660)};board.AddSubview(menu);menu.Show();
        using var confirmation=new WorldConfirmationView(wood,button){Frame=new CGRect(393,0,393,660)};
        board.AddSubview(confirmation);confirmation.Show("Collect sale proceeds","Collect proceeds from the sold listings?","Collect all",()=>{},()=>{});
        using var map=new MapOverviewView(ClientAssets.For(root).Store.Npcs,button,root){Frame=new CGRect(786,100,393,460)};
        board.AddSubview(map);map.PreviewInspection(wood,control);
        void Layout(UIView view){view.SetNeedsLayout();view.LayoutIfNeeded();foreach(var child in view.Subviews)Layout(child);}
        Layout(board);
        using var format=new UIGraphicsImageRendererFormat{Scale=2,Opaque=true};
        using var renderer=new UIGraphicsImageRenderer(board.Bounds.Size,format);
        using var image=renderer.CreateImage(context=>board.Layer.RenderInContext(context.CGContext));
        using var png=image.AsPNG();File.WriteAllBytes("/tmp/eo-wood-overlays.png",png!.ToArray());
        menu.Hide();Console.WriteLine("WOOD_OVERLAYS_PREVIEW_SAVED");
#if MACCATALYST
        Environment.Exit(0);
#endif
    }
}
#endif
