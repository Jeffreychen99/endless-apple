#if MACCATALYST
using System.Globalization;
using Endless.Apple.Protocol;
using Foundation;
using UIKit;
namespace Endless.Apple.iOS;

public sealed partial class GameHudView
{
    private static readonly string[] ExperienceDisplays=["TNL","Short TNL","Progress %","Total XP","XP and TNL"];
    private int experienceDisplay=DesktopInputSettings.ReadChoice(DesktopInputSettings.ExperienceDisplayKey,ExperienceDisplays.Length,0);

    private void ChangeDesktopExperienceDisplay()
    {
        experienceDisplay=DesktopInputSettings.CycleChoice(DesktopInputSettings.ExperienceDisplayKey,ExperienceDisplays.Length,0);
        RefreshDesktopExperienceText(experience is {} value?WorldLevelProgress.FromTotal(value.Total):null);
        bars.ExperienceTap.AccessibilityValue=experienceDetails.Text;
        UpdateDesktopExperienceOptionLabel();
    }

    private void UpdateDesktopExperienceOptionLabel()
    {
        if(moreMenu.ActionButton(DesktopInputSettings.ExperienceDisplayKey) is not {} button)return;
        var label=ExperienceDisplays[experienceDisplay];
        button.SetTitle($"Experience display · {label}",UIControlState.Normal);
        button.AccessibilityValue=label;
    }

    private void RefreshDesktopExperienceText(WorldLevelProgress? progress)
    {
        experienceDetails.Text=progress is null?"EXP unavailable":experienceDisplay switch
        {
            1=>FormattableString.Invariant($"{progress.Remaining}"),
            2=>FormattableString.Invariant($"{progress.Remaining}   {(int)(progress.Fraction*100)}%"),
            3=>FormattableString.Invariant($"{progress.Total}"),
            4=>FormattableString.Invariant($"{CompactExperience(progress.Total)}, {progress.Remaining}"),
            _=>FormattableString.Invariant($"TNL: {progress.Remaining}")
        };
    }

    private static string CompactExperience(long value)=>value switch
    {
        <1000=>value.ToString(CultureInfo.InvariantCulture),
        <1_000_000=>FormattableString.Invariant($"{value/1000d:F1}K"),
        <100_000_000=>FormattableString.Invariant($"{value/1_000_000d:F1}M"),
        _=>FormattableString.Invariant($"{value/1_000_000}M")
    };

#if DEBUG
    internal void VerifyDesktopExperienceDisplay()
    {
        var preferences=NSUserDefaults.StandardUserDefaults;
        var key=DesktopInputSettings.ExperienceDisplayKey;
        var original=preferences[key];
        try
        {
            preferences.SetInt(0,key);experienceDisplay=0;
            var total=WorldLevelProgress.Threshold(20)+250;
            UpdateExperience(new(0,total,0));
            bars.SetDesktopMetersAlways(false);
            var progress=WorldLevelProgress.FromTotal(total);
            var button=moreMenu.ActionButton(key)??throw new InvalidOperationException("Missing experience display option.");
            string[] expected=[
                $"TNL: {progress.Remaining}",$"{progress.Remaining}",
                $"{progress.Remaining}   {(int)(progress.Fraction*100)}%",$"{total}",$"1.1M, {progress.Remaining}"
            ];
            bars.ExperienceTap.SendActionForControlEvents(UIControlEvent.TouchUpInside);
            for(var mode=0;mode<expected.Length;mode++)
            {
                if(experienceDetails.Hidden || experienceDetails.Text!=expected[mode] ||
                    bars.ExperienceTap.AccessibilityValue!=expected[mode] ||
                    DesktopInputSettings.ReadChoice(key,expected.Length,0)!=mode)
                    throw new InvalidOperationException($"Wrong experience display for mode {mode}.");
                button.SendActionForControlEvents(UIControlEvent.TouchUpInside);
            }
            CaptureDesktopPreview("eo-experience-display-offline");
            Console.WriteLine("PASS: all five desktop experience modes and persisted selection.");
            bars.VerifyDesktopMeterTiming(()=>Console.WriteLine("PASS: desktop vitals change and click deadlines, scene lock and independent readout modes."));
        }
        finally
        {
            if(original is null)preferences.RemoveObject(key);
            else preferences[key]=original;
        }
    }
#endif
}
#endif
