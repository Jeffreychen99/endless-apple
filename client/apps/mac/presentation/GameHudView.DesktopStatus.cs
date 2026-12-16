#if MACCATALYST
using Endless.Apple.Protocol;
using Endless.Apple.World;
using Foundation;
using UIKit;
namespace Endless.Apple.iOS;

public sealed partial class GameHudView
{
    private static readonly string[] StatusWidgetModes=["Clock","Session timer","Weight","Coordinates","TNL","Latency"];
    private readonly UIButton desktopStatusWidget=new HudButton(){AccessibilityIdentifier="desktop-status-widget"};
    private readonly PresentationValue<string> desktopStatusText=new();
    private long desktopStatusStart=Environment.TickCount64;
    private int statusWidgetMode=DesktopInputSettings.ReadChoice(DesktopInputSettings.StatusWidgetKey,StatusWidgetModes.Length,0);
    private NSTimer? desktopStatusClock;
    private (int Map,int X,int Y)? desktopStatusPosition;
    private (int Weight,int Capacity)? desktopStatusBag;
    private long? desktopStatusExperience,desktopStatusPing;

    private void SetupDesktopStatusWidget()
    {
        desktopStatusWidget.SetTitleColor(UIColor.FromRGB(245,225,178),UIControlState.Normal);
        desktopStatusWidget.TitleLabel!.Font=EoTypography.Body(11);
        desktopStatusWidget.TitleLabel.AdjustsFontSizeToFitWidth=true;
        desktopStatusWidget.TouchUpInside+=(_,_)=>CycleDesktopStatusWidget();
        AddSubview(desktopStatusWidget);
    }

    private void CycleDesktopStatusWidget()
    {
        statusWidgetMode=DesktopInputSettings.CycleChoice(DesktopInputSettings.StatusWidgetKey,StatusWidgetModes.Length,0);
        RefreshDesktopStatusWidget();
        UpdateDesktopStatusOptionLabel();
    }

    private void ResetDesktopStatusTimer()
    {
        desktopStatusStart=Environment.TickCount64;
        if(statusWidgetMode==1)UpdateDesktopStatusText();
    }

    private void UpdateDesktopStatusOptionLabel()
    {
        if(moreMenu.ActionButton(DesktopInputSettings.StatusWidgetKey) is not {} option)return;
        var name=StatusWidgetModes[statusWidgetMode];
        option.SetTitle($"Status display · {name}",UIControlState.Normal);
        option.AccessibilityValue=name;
    }

    internal void UpdateDesktopStatusSnapshot(int map,WorldActor? actor,WorldInventory? inventory,WorldExperience? experience,long? ping)
    {
        (int,int,int)? position=actor is null?null:(map,actor.X,actor.Y);
        (int,int)? bag=inventory is {WeightConfirmed:true}?(inventory.Weight,inventory.Capacity):null;
        var changed=statusWidgetMode switch
        {
            2=>desktopStatusBag!=bag,
            3=>desktopStatusPosition!=position,
            4=>desktopStatusExperience!=experience?.Total,
            5=>desktopStatusPing!=ping,
            _=>false
        };
        desktopStatusPosition=position;desktopStatusBag=bag;desktopStatusPing=ping;
        desktopStatusExperience=experience?.Total;
        if(changed)UpdateDesktopStatusText();
    }

    private void RefreshDesktopStatusWidget()
    {
        desktopStatusWidget.Hidden=sceneLocked;
        desktopStatusWidget.AccessibilityLabel=StatusWidgetModes[statusWidgetMode];
        UpdateDesktopStatusText();
        if(Window is not null && !sceneLocked && statusWidgetMode is 0 or 1 or 5)
        {
            desktopStatusClock??=NSTimer.CreateRepeatingScheduledTimer(TimeSpan.FromSeconds(1),_=>TickDesktopStatus());
            TickDesktopStatus();
        }
        else StopDesktopStatusClock();
    }

    private void TickDesktopStatus()
    {
        if(statusWidgetMode==5 && desktopSocialWorld is {} world)
        {
            desktopStatusPing=world.DesktopStatusLatency;
            world.RequestDesktopStatusPing();
        }
        UpdateDesktopStatusText();
    }

    private void UpdateDesktopStatusText()
    {
        if(sceneLocked)return;
        var text=statusWidgetMode switch
        {
            0=>DateTime.Now.ToString("t"),
            1=>FormatDesktopElapsed(TimeSpan.FromMilliseconds(Environment.TickCount64-desktopStatusStart)),
            2=>desktopStatusBag is {} bag?$"{bag.Weight} / {bag.Capacity} w":"—",
            3=>desktopStatusPosition is {} position?$"{position.Map} / {position.X},{position.Y}":"—",
            4=>desktopStatusExperience is {} total?$"{WorldLevelProgress.FromTotal(total).Remaining} tnl":"—",
            _=>desktopStatusPing is {} ping?(ping>=2000?">2000ms.":$"{ping}ms."):"—"
        };
        if(!desktopStatusText.Changed(text))return;
        desktopStatusWidget.SetTitle(text,UIControlState.Normal);
        desktopStatusWidget.AccessibilityValue=text;
    }

    private static string FormatDesktopElapsed(TimeSpan elapsed)=>elapsed.TotalHours>=1
        ?$"{(int)elapsed.TotalHours}h {elapsed.Minutes:00}m {elapsed.Seconds:00}s":$"{elapsed.Minutes:00}m {elapsed.Seconds:00}s";

#if DEBUG
    internal void VerifyDesktopStatusWidget()
    {
        var preferences=NSUserDefaults.StandardUserDefaults;
        var key=DesktopInputSettings.StatusWidgetKey;
        var original=preferences[key];
        var originalMode=statusWidgetMode;
        try
        {
            preferences.SetInt(0,key);statusWidgetMode=0;
            RefreshDesktopStatusWidget();
            if(desktopStatusClock is null || string.IsNullOrEmpty(desktopStatusWidget.AccessibilityValue))
                throw new InvalidOperationException("Clock widget is not active.");
            var actor=new WorldActor(42,"Fixture",7,9,0,0,0,0,0,10,10,[]);
            UpdateDesktopStatusSnapshot(34,actor,new(12,100,[]),new(0,100,0),47);
            var option=moreMenu.ActionButton(key)??throw new InvalidOperationException("Status option is missing.");
            option.SendActionForControlEvents(UIControlEvent.TouchUpInside);
            if(desktopStatusClock is null || desktopStatusWidget.AccessibilityLabel!="Session timer")
                throw new InvalidOperationException("Session counter is not active.");
            desktopStatusStart-=5000;
            moreMenu.ActionButton("desktop-status-reset")?.SendActionForControlEvents(UIControlEvent.TouchUpInside);
            if(desktopStatusWidget.AccessibilityValue!="00m 00s")
                throw new InvalidOperationException("Session counter did not reset.");
            string[] expected=["12 / 100 w","34 / 7,9","33 tnl","47ms."];
            foreach(var value in expected)
            {
                desktopStatusWidget.SendActionForControlEvents(UIControlEvent.TouchUpInside);
                if((desktopStatusClock is not null)!=(statusWidgetMode==5) || desktopStatusWidget.AccessibilityValue!=value)
                    throw new InvalidOperationException("Incorrect status widget value.");
            }
            UpdateDesktopStatusSnapshot(34,actor,new(12,100,[]),new(0,100,0),2300);
            if(desktopStatusWidget.AccessibilityValue!=">2000ms." || DesktopInputSettings.ReadChoice(key,6,0)!=5)
                throw new InvalidOperationException("Latency limit or preference was lost.");
            CaptureDesktopPreview("eo-status-widget-offline");
            desktopStatusWidget.SendActionForControlEvents(UIControlEvent.TouchUpInside);
            if(statusWidgetMode!=0 || desktopStatusClock is null)throw new InvalidOperationException("Status cycle did not wrap.");
            Console.WriteLine("PASS: all six desktop status views and persisted cycling.");
        }
        finally
        {
            if(original is null)preferences.RemoveObject(key);
            else preferences[key]=original;
            statusWidgetMode=originalMode;RefreshDesktopStatusWidget();
        }
    }
#endif

    private void StopDesktopStatusClock()
    {
        desktopStatusClock?.Invalidate();
        desktopStatusClock?.Dispose();
        desktopStatusClock=null;
    }
}
#endif
