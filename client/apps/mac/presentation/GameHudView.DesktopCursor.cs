#if MACCATALYST
using CoreGraphics;
using Endless.Apple.World;
using Foundation;
using UIKit;
namespace Endless.Apple.iOS;

internal enum DesktopCursorFrame { Available, Blocked, Item }

internal readonly record struct DesktopTileCursor(double X,double Y,double Width,double Height,DesktopCursorFrame Art)
{
    internal static DesktopTileCursor Project(WorldView view,int x,int y,DesktopCursorFrame frame)
    {
        var point=view.Project(x,y);
        var width=64*view.Scale;var height=32*view.Scale;
        return new((point.X-width/2)/view.Camera.Width,(point.Y-height/2)/view.Camera.Height,
            width/view.Camera.Width,height/view.Camera.Height,frame);
    }
}

public sealed partial class GameHudView
{
    private readonly UIImageView desktopGridCursor=new(){Hidden=true,UserInteractionEnabled=false,AccessibilityElementsHidden=true};
    private readonly UIImage?[] desktopCursorArt=new UIImage?[3];
    private bool showDesktopGridCursor;
    internal Func<double,double,DesktopTileCursor?>? GridCursorAt {get;set;}

    private void ApplyDesktopGridCursor()
    {
        showDesktopGridCursor=DesktopInputSettings.Read(DesktopInputSettings.GridCursorKey);
        if(!showDesktopGridCursor)desktopGridCursor.Hidden=true;
        else RefreshDesktopPointer(true);
    }

    private void RefreshDesktopGridCursor(double x,double y)
    {
        if(!showDesktopGridCursor || GridCursorAt?.Invoke(x,y) is not {} cursor)
        {
            if(!desktopGridCursor.Hidden)desktopGridCursor.Hidden=true;
            return;
        }
        var image=desktopCursorArt[(int)cursor.Art]??=LoadDesktopCursor(cursor.Art);
        if(!ReferenceEquals(desktopGridCursor.Image,image))desktopGridCursor.Image=image;
        var bounds=World.Bounds;
        var frame=new CGRect(cursor.X*bounds.Width,cursor.Y*bounds.Height,cursor.Width*bounds.Width,cursor.Height*bounds.Height);
        if(desktopGridCursor.Frame!=frame)desktopGridCursor.Frame=frame;
        if(desktopGridCursor.Hidden)desktopGridCursor.Hidden=false;
    }

#if DEBUG
    internal void VerifyDesktopGridCursor()
    {
        var preferences=NSUserDefaults.StandardUserDefaults;
        var key=DesktopInputSettings.GridCursorKey;
        var original=preferences[key];
        try
        {
            preferences.RemoveObject(key);ApplyDesktopGridCursor();LayoutIfNeeded();
            var projected=new WorldView(new WorldCamera(10,10,624,288));
            var variant=DesktopCursorFrame.Available;
            GridCursorAt=(_,_)=>DesktopTileCursor.Project(projected,10,10,variant);
            SetDesktopPointer(new CGPoint(World.Bounds.Width/2,World.Bounds.Height/2));
            if(desktopGridCursor.Hidden || desktopGridCursor.Image is null || Math.Abs((double)(desktopGridCursor.Frame.GetMidX()-World.Bounds.Width/2))>.01)
                throw new InvalidOperationException("Tile cursor did not align to the projected tile.");
            var first=desktopGridCursor.Image;
            variant=DesktopCursorFrame.Blocked;RefreshDesktopPointer();
            if(desktopGridCursor.Image?.Handle==first.Handle)throw new InvalidOperationException("Blocked frame reused the available sprite.");
            var blocked=desktopGridCursor.Image;
            variant=DesktopCursorFrame.Item;RefreshDesktopPointer();
            if(desktopGridCursor.Image?.Handle==first.Handle || desktopGridCursor.Image?.Handle==blocked?.Handle)
                throw new InvalidOperationException("Ground item frame was not selected.");
            CaptureDesktopPreview("eo-tile-cursor-offline");
            var option=moreMenu.ActionButton(key)??throw new InvalidOperationException("Missing tile cursor option.");
            option.SendActionForControlEvents(UIControlEvent.TouchUpInside);
            if(!desktopGridCursor.Hidden)throw new InvalidOperationException("Disabling tile cursor left it visible.");
            option.SendActionForControlEvents(UIControlEvent.TouchUpInside);
            if(desktopGridCursor.Hidden)throw new InvalidOperationException("Tile cursor did not return.");
            Console.WriteLine("PASS: desktop tile cursor projected three original frames and followed the option.");
        }
        finally
        {
            if(original is null)preferences.RemoveObject(key);
            else preferences[key]=original;
            hoveredWorldPoint=null;GridCursorAt=null;desktopGridCursor.Hidden=true;ApplyDesktopGridCursor();
        }
    }
#endif

    private UIImage LoadDesktopCursor(DesktopCursorFrame frame)
    {
        var sheet=ClientAssets.For(desktopAssetRoot).Archive("gfx/gfx003.egf").Bitmap(44);
        const int width=64,height=32;
        var offset=(int)frame*(width+1);
        var rgba=new byte[width*height*4];
        for(var y=0;y<height;y++)
            sheet.Rgba.AsSpan((y*sheet.Width+offset)*4,width*4).CopyTo(rgba.AsSpan(y*width*4));
        for(var i=0;i<rgba.Length;i+=4)
            if((rgba[i]|rgba[i+1]|rgba[i+2])==0)rgba[i+3]=0;
        using var data=NSData.FromArray(WorldRenderer.Png(new Raster(width,height,rgba)));
        var image=UIImage.LoadFromData(data)!;
        images.Add(image);
        desktopGridCursor.Layer.MagnificationFilter=CoreAnimation.CALayer.FilterNearest;
        desktopGridCursor.Layer.MinificationFilter=CoreAnimation.CALayer.FilterNearest;
        return image;
    }
}
#endif
