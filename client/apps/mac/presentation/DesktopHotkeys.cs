#if MACCATALYST
using CoreGraphics;
using UIKit;

namespace Endless.Apple.iOS;

internal static class DesktopHotkeys
{
    internal const int Columns=10;
    internal const int Count=2*Columns;
    internal const int RowHeight=34;

    // Slots 0–15 already own the player's F1–F8 bindings in both rows.
    // Give the four extra keys new storage indices, independent of display order.
    internal static int Slot(int column,bool alternate)=>column<8
        ? column+(alternate?8:0)
        : 16+column-8+(alternate?2:0);
    internal static (int Column,bool Alternate) Key(int slot)=>slot<16
        ? (slot%8,slot>=8)
        : (8+(slot-16)%2,slot>=18);
    internal static int? ForKey(UIKeyboardHidUsage code,UIKeyModifierFlags modifiers)
    {
        int column=(int)code-(int)UIKeyboardHidUsage.KeyboardF1;
        if(column is <0 or >=Columns)return null;
        return Slot(column,(modifiers&(UIKeyModifierFlags.Shift|UIKeyModifierFlags.Alternate))!=0);
    }
    internal static CGRect Frame(int slot,nfloat width,nfloat top)
    {
        var (column,alternate)=Key(slot);
        var cellWidth=width/Columns;
        return new(column*cellWidth,top+(alternate?RowHeight:0),cellWidth,RowHeight);
    }
}
#endif
