#if DEBUG
using Foundation;
using UIKit;

namespace Endless.Apple.iOS;

public sealed partial class ConnectionViewController
{
    // Offline HUD previews only: exercise the same buttons as touch, without
    // a live session, so full-screen material captures are reproducible.
    private static void ScheduleHudCaptureActions(GameHudView preview)
    {
        const string prefix="--hud-actions=";
        var argument=NSProcessInfo.ProcessInfo.Arguments.FirstOrDefault(value=>value.StartsWith(prefix,StringComparison.Ordinal));
        if(argument is null)return;
        var actions=argument[prefix.Length..].Split(',',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries);
        if(actions.Length>8)throw new ArgumentException("Offline HUD captures support at most eight actions.");
        static UIButton? Find(UIView view,string identifier)
        {
            if(view.Hidden)return null;
            if(view is UIButton button && button.AccessibilityIdentifier==identifier)return button;
            foreach(var child in view.Subviews)if(Find(child,identifier) is {} found)return found;
            return null;
        }
        void Run(int index)
        {
            if(index>=actions.Length || preview.Window is null)return;
            var identifier=actions[index];
            if(Find(preview,identifier) is not {Enabled:true} button)
            {Console.WriteLine($"HUD_CAPTURE_ACTION_UNAVAILABLE {identifier}");return;}
            button.SendActionForControlEvents(UIControlEvent.TouchUpInside);
            preview.LayoutIfNeeded();
            Console.WriteLine($"HUD_CAPTURE_ACTION {identifier}");
            NSTimer.CreateScheduledTimer(TimeSpan.FromMilliseconds(350),_=>Run(index+1));
        }
        NSTimer.CreateScheduledTimer(TimeSpan.FromMilliseconds(800),_=>Run(0));
    }
}
#endif
