using Endless.Apple.World;

namespace Endless.Apple.iOS;

public sealed partial class GameHudView
{
    private readonly WorldSpeechView worldSpeech=new();
    public void UpdateWorldSpeech(IReadOnlyList<WorldSpeechPlacement> placements)=>worldSpeech.Update(placements);
    internal int WorldSpeechRasterBuilds=>worldSpeech.RasterBuilds;
#if DEBUG
#if MACCATALYST
    internal void PreviewSpeechDisplay(bool visible,bool names)=>worldSpeech.SetDisplay(visible,names);
    internal void VerifyDesktopBalloonColor()
    {
        var defaults=Foundation.NSUserDefaults.StandardUserDefaults;
        var key=DesktopInputSettings.BalloonColors[0].Key;
        var original=defaults[key];
        try
        {
            defaults.SetInt((int)DesktopSpeechName.Player,key);
            ApplyDesktopSpeechSettings();
            var button=moreMenu.ActionButton(key)??throw new InvalidOperationException("Missing player color setting.");
            button.SendActionForControlEvents(UIKit.UIControlEvent.TouchUpInside);
            if(DesktopInputSettings.BalloonColor(0)!=DesktopSpeechName.Gold || button.AccessibilityValue!="Gold")
                throw new InvalidOperationException("Desktop balloon color did not update or persist.");
            CaptureDesktopPreview("eo-procedural-balloons-gold-offline");
            Console.WriteLine("PASS: original speech name color setting cycles and persists.");
        }
        finally
        {
            if(original is null)defaults.RemoveObject(key);
            else defaults[key]=original;
            ApplyDesktopSpeechSettings();
        }
    }
#endif
    internal void VerifySpeechCacheChurn(){LayoutIfNeeded();worldSpeech.VerifyCacheChurn();}
#endif
}
