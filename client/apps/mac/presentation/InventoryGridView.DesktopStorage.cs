#if MACCATALYST
using CoreGraphics;
using UIKit;

namespace Endless.Apple.iOS;

internal sealed partial class InventoryGridView
{
    private int storageColumns;

    internal void ConfigureDesktopStorage(int columns)
    {
        storageColumns=columns;
        BackgroundColor=UIColor.Clear;
        Layer.BorderWidth=0;
        board.BackgroundColor=UIColor.Clear;
        board.Opaque=false;
        AlwaysBounceVertical=false;
    }

    private bool LayoutDesktopStorage()
    {
        if(storageColumns==0)return false;
        const int height=37;
        var list=storageColumns==1;
        var width=list?Bounds.Width:57;
        var rows=(entries.Count+storageColumns-1)/storageColumns;
        board.Frame=new CGRect(0,0,Bounds.Width,Math.Max(Bounds.Height,rows*height));
        ContentSize=board.Bounds.Size;
        for(var i=0;i<buttons.Count;i++)
        {
            var button=buttons[i];
            var column=i%storageColumns;
            var row=i/storageColumns;
            button.Frame=new CGRect(column*width,row*height,width-2,height-2);
            button.AccessibilityValue=list?$"Row {row+1}":$"Column {column+1}, row {row+1}";
            if(button.ViewWithTag(1) is {} icon)
                icon.Frame=new CGRect(list?4:10,2,31,31);
            if(list)
            {
                var name=button.ViewWithTag(3) as UILabel;
                if(name is null)
                {
                    name=new UILabel{Tag=3,Font=EoTypography.Body(12),Lines=1,
                        TextColor=UIColor.FromRGB(243,227,196),Text=catalog.Find(entries[i].ItemId)?.Name??"Item"};
                    button.AddSubview(name);
                }
                name.Frame=new CGRect(47,0,width-94,height-2);
            }
            if(button.ViewWithTag(2) is {} amount)
                amount.Frame=new CGRect(list?width-47:4,list?10:20,list?43:47,15);
        }
        return true;
    }
}
#endif
