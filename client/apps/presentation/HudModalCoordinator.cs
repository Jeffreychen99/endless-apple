using UIKit;
namespace Endless.Apple.iOS;

[Flags]
internal enum HudModalBehavior { None=0,BlocksInvitation=1,CancelChoice=2,SceneLock=4 }

/// <summary>One registry of local modal visibility and cancellation; never sends game actions.</summary>
internal sealed class HudModalCoordinator
{
    private sealed record Entry(UIView View,HudModalBehavior Behavior,Action Cancel,Action Close);
    private readonly List<Entry> entries=[];
    internal void Register(UIView view,HudModalBehavior behavior,Action? cancel=null,Action? close=null)
    {
        if(entries.Any(entry=>ReferenceEquals(entry.View,view)))throw new InvalidOperationException("Modal registered twice.");
        Action hide=()=>view.Hidden=true;
        entries.Add(new(view,behavior,cancel??hide,close??hide));
    }
    internal bool AnyVisible=>entries.Any(entry=>!entry.View.Hidden);
#if MACCATALYST
    internal UIView? FrontVisible(UIView parent)
    {
        var subviews=parent.Subviews;
        for(var i=subviews.Length-1;i>=0;i--)
        {
            var view=subviews[i];
            if(view.Hidden)continue;
            foreach(var entry in entries)if(ReferenceEquals(entry.View,view))return view;
        }
        return null;
    }
#endif
    internal bool BlocksInvitation
    {get{foreach(var entry in entries)if((entry.Behavior & HudModalBehavior.BlocksInvitation)!=0 && !entry.View.Hidden)return true;return false;}}
    internal void CancelChoices(){foreach(var entry in entries)if((entry.Behavior & HudModalBehavior.CancelChoice)!=0)entry.Cancel();}
    internal void CloseForScene(){foreach(var entry in entries)if((entry.Behavior & HudModalBehavior.SceneLock)!=0)entry.Close();}
    internal void Open(UIView view,Action prepare,Action show)
    {prepare();show();view.Superview?.BringSubviewToFront(view);}
}
