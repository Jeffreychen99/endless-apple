#if DEBUG
using CoreGraphics;
using UIKit;
using Endless.Apple.Protocol;
namespace Endless.Apple.iOS;
public sealed partial class ConnectionViewController
{
    private void ShowBoardStylePreview()
    {
        foreach(var child in View!.Subviews)child.RemoveFromSuperview();
        var root=ClientBundle.WorldAssets;var art=new DesktopLoginArt(root,"classic");
        using var wood=art.CleanPanel();using var action=art.BlankPlaque();
        var canvas=new UIView(new CGRect(0,0,733,560)){BackgroundColor=UIColor.FromRGB(44,34,23)};View.AddSubview(canvas);
        var x=0;
        foreach(var width in new[]{320,393})
        {
            var panel=new BoardView(root){Frame=new CGRect(x,0,width,560)};canvas.AddSubview(panel);
            panel.PreviewReading(wood,action);x+=width+20;
        }
        void Layout(UIView view){view.SetNeedsLayout();view.LayoutIfNeeded();foreach(var child in view.Subviews)Layout(child);}
        Layout(canvas);
        using var format=new UIGraphicsImageRendererFormat{Scale=2,Opaque=true};
        using var renderer=new UIGraphicsImageRenderer(canvas.Bounds.Size,format);
        using var image=renderer.CreateImage(context=>canvas.Layer.RenderInContext(context.CGContext));
        using var png=image.AsPNG();File.WriteAllBytes("/tmp/eo-board-style.png",png!.ToArray());
        Console.WriteLine("BOARD_STYLE_PREVIEW_SAVED");
#if MACCATALYST
        Environment.Exit(0);
#endif
    }
    private void ShowDialogueStylePreview()
    {
        foreach(var child in View!.Subviews)child.RemoveFromSuperview();
        var root=ClientBundle.WorldAssets;var art=new DesktopLoginArt(root,"classic");
        using var wood=art.CleanPanel();using var action=art.BlankPlaque();using var control=art.BlankPlaque(control:true);
        var board=new UIView(new CGRect(0,0,733,560)){BackgroundColor=UIColor.FromRGB(44,34,23)};View.AddSubview(board);
        var panels=new List<QuestDialogueView>();var x=0;
        foreach(var width in new[]{320,393})
        {
            var view=new QuestDialogueView(root){Frame=new CGRect(x,0,width,560)};panels.Add(view);board.AddSubview(view);
            view.PreviewMaterials(wood,action,control);
            view.Update(new WorldQuestDialog(0,0,0,0,0,[new QuestTitle(0,"A traveler's request")],
                ["Can you help me find my missing journal?"],
                [new QuestChoice(1,"I will search near the village gate and bring the journal back when I find it."),
                 new QuestChoice(2,"Sorry, I am too busy.")]),null);
            x+=width+20;
        }
        void Layout(UIView view){view.SetNeedsLayout();view.LayoutIfNeeded();foreach(var child in view.Subviews)Layout(child);}
        Layout(board);
        using var format=new UIGraphicsImageRendererFormat{Scale=2,Opaque=true};
        using var renderer=new UIGraphicsImageRenderer(board.Bounds.Size,format);
        using var image=renderer.CreateImage(context=>board.Layer.RenderInContext(context.CGContext));
        using var png=image.AsPNG();File.WriteAllBytes("/tmp/eo-dialogue-style.png",png!.ToArray());
        Console.WriteLine("DIALOGUE_STYLE_PREVIEW_SAVED");
#if MACCATALYST
        Environment.Exit(0);
#endif
    }
}
#endif
