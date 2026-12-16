#if MACCATALYST
using CoreAnimation;
using CoreGraphics;
using Endless.Apple.Protocol;
using UIKit;

namespace Endless.Apple.iOS;

internal sealed partial class BoardView
{
    // Constructor 6b90d8 and renderer 4c34dc. The atlas has two 484×290 panels.
    private readonly DesktopExchangePlacement desktopPlacement=new(new CGRect(77,16,484,290),new CGPoint(10,8),new CGPoint(146,19));
    private readonly UILabel author=Label(12);
    private UIImage? listFrame,postFrame;
    private DesktopHudArt? desktopArt;

    private void ConfigureDesktop(DesktopHudArt art)
    {
        desktopArt=art;
        backdrop.Layer.MagnificationFilter=CALayer.FilterNearest;
        scroll.BackgroundColor=UIColor.Clear;
        scroll.Layer.BorderWidth=0;
        title.Font=EoTypography.Body(13);
        title.Lines=1;
        title.LineBreakMode=UILineBreakMode.TailTruncation;
        status.Font=body.Font=EoTypography.Body(12);
        author.Lines=1;
        author.LineBreakMode=UILineBreakMode.TailTruncation;
        panel.AddSubview(author);
        foreach(var control in new[]{write,close,delete,back})control.TitleLabel!.Font=EoTypography.Body(13);
    }

    private static void StyleDesktopRow(UIButton row,WorldBoardEntry entry)
    {
        row.SetTitle(entry.Title+"  —  "+entry.Author,UIControlState.Normal);
        row.HorizontalAlignment=UIControlContentHorizontalAlignment.Left;
    }

    private void RefreshDesktop(WorldBoardEntry? entry)
    {
        if(Hidden)return;
        backdrop.Image=reading?postFrame??=desktopArt!.CropCurrent(59,0,290,484,290)
            :listFrame??=desktopArt!.CropCurrent(59,0,0,484,290);
        author.Hidden=!reading;
        author.Text=reading?entry?.Author:null;
    }

    private void LayoutDesktop()
    {
        if(Hidden)return;
        desktopPlacement.Apply(panel,Bounds);
        backdrop.Frame=panel.Bounds;
        title.Frame=reading?new CGRect(150,41,308,22):new CGRect(20,11,438,23);
        author.Frame=new CGRect(150,10,308,25);
        var wellHeight=reading?172:200;
        scroll.Frame=new CGRect(13,reading?73:44,450,wellHeight);
        if(reading || rows.Count==0)
        {
            var size=body.SizeThatFits(new CGSize(423,nfloat.MaxValue));
            body.Frame=new CGRect(6,4,423,Math.Max(20,size.Height));
            scroll.ContentSize=new CGSize(450,body.Frame.Height+8);
        }
        else
        {
            for(var i=0;i<rows.Count;i++)rows[i].Frame=new CGRect(6,3+i*16,424,16);
            scroll.ContentSize=new CGSize(450,6+rows.Count*16);
        }
        status.Frame=new CGRect(16,247,223,32);
        delete.Frame=new CGRect(245,256,86,24);
        back.Frame=write.Frame=new CGRect(335,256,65,24);
        close.Frame=new CGRect(407,256,65,24);
    }

    internal void DismissDesktopChoice()
    {
        if(!composer.Hidden)composer.Hide();
        else if(deleting || reading && !waiting)back.SendActionForControlEvents(UIControlEvent.TouchUpInside);
        else close.SendActionForControlEvents(UIControlEvent.TouchUpInside);
    }

#if DEBUG
    internal void PreviewDesktopPost()=>rows[0].SendActionForControlEvents(UIControlEvent.TouchUpInside);
    internal bool HasDesktopPost(int id)=>reading && post?.Id==id && backdrop.Image==postFrame;
#endif

    private void DisposeDesktop()
    {
        listFrame?.Dispose();
        postFrame?.Dispose();
    }
}
#endif
