#if MACCATALYST
using CoreGraphics;
using Foundation;
using UIKit;
namespace Endless.Apple.iOS;

internal sealed partial class HudStatusBars
{
    // Recharged 0.4.59 decrements these counters every 100 ms.
    private const int ChangeDetailMilliseconds=1400, ClickDetailMilliseconds=4000;
    private readonly long?[] desktopMeterValues=new long?[4];
    private readonly long[] desktopMeterUntil=new long[4];
    private readonly UILabel[] desktopMeterLabels=new UILabel[4];
    private readonly UIButton[] desktopMeterTaps=new UIButton[4];
    private NSTimer? desktopMeterTimer;
    private long desktopMeterTimerAt;
    private readonly int[] desktopMeterModes=new int[4];
    private bool desktopMetersLocked;

    internal void ConfigureDesktopMeters(UILabel experience)
    {
        string[] names=["Health","TP","Stamina"];
        for(var i=0;i<desktopMeterLabels.Length;i++)
        {
            var index=i;
            var label=i==3?experience:new UILabel{AccessibilityIdentifier=$"hud-vital-details-{i}"};
            label.Font=EoTypography.Body(12);
            label.TextColor=UIColor.FromRGB(245,225,178);
            label.TextAlignment=UITextAlignment.Center;
            label.Lines=1;
            label.Hidden=true;
            label.AdjustsFontSizeToFitWidth=true;
            label.BackgroundColor=UIColor.FromRGB(48,36,20);
            label.Layer.BorderWidth=1;
            label.Layer.BorderColor=UIColor.FromRGB(164,123,53).CGColor;
            desktopMeterLabels[i]=label;
            AddSubview(label);
            var tap=i==3?ExperienceTap:new UIButton{AccessibilityLabel=names[i],AccessibilityIdentifier=$"hud-vital-tap-{i}"};
            if(i<3)AddSubview(tap);
            desktopMeterTaps[i]=tap;
            tap.TouchUpInside+=(_,_)=>
            {
                if(desktopMetersLocked || desktopMeterModes[index]==2)return;
                var now=Environment.TickCount64;
                desktopMeterUntil[index]=desktopMeterUntil[index]>now?0:now+ClickDetailMilliseconds;
                RefreshDesktopMeterVisibility();
            };
        }
        ApplyDesktopMeterModes();
    }

    private void UpdateDesktopVital(int index,int? value,int? maximum)
    {
        if(desktopMeterLabels[index] is not {} label)return;
        var text=value is {} amount?$"{amount} / {maximum}":"—";
        if(label.Text!=text)
        {
            label.Text=text;
            desktopMeterTaps[index].AccessibilityValue=text;
        }
        UpdateDesktopMeter(index,value);
    }

    internal void UpdateDesktopExperience(long? value)=>UpdateDesktopMeter(3,value);

    private void UpdateDesktopMeter(int index,long? value)
    {
        var previous=desktopMeterValues[index];
        desktopMeterValues[index]=value;
        if(previous==value || desktopMetersLocked || desktopMeterModes[index]!=1 || previous is null || value is null ||
            (index==3 && value<previous))return;
        desktopMeterUntil[index]=Environment.TickCount64+ChangeDetailMilliseconds;
        RefreshDesktopMeterVisibility();
    }

    internal void SetDesktopMetersAlways(bool always)
    {
        Array.Fill(desktopMeterModes,always?2:1);
        ResetDesktopMeterVisibility();
    }

    internal void ApplyDesktopMeterModes()
    {
        for(var i=0;i<desktopMeterModes.Length;i++)desktopMeterModes[i]=DesktopInputSettings.MeterMode(i);
        ResetDesktopMeterVisibility();
    }

    private void ResetDesktopMeterVisibility()
    {
        Array.Clear(desktopMeterUntil);
        RefreshDesktopMeterVisibility();
    }

    internal void LockDesktopMeters(bool locked)
    {
        if(desktopMetersLocked==locked)return;
        desktopMetersLocked=locked;
        Array.Clear(desktopMeterUntil);
        foreach(var tap in desktopMeterTaps)tap.Hidden=locked;
        RefreshDesktopMeterVisibility();
    }

    private void RefreshDesktopMeterVisibility()
    {
        var now=Environment.TickCount64;
        var next=long.MaxValue;
        for(var i=0;i<desktopMeterLabels.Length;i++)
        {
            var open=desktopMeterUntil[i]>now;
            var always=desktopMeterModes[i]==2;
            var hidden=desktopMetersLocked || (!always && !open);
            if(desktopMeterLabels[i].Hidden!=hidden)desktopMeterLabels[i].Hidden=hidden;
            if(open && !always && !desktopMetersLocked)next=Math.Min(next,desktopMeterUntil[i]);
        }
        if(next!=long.MaxValue)
        {
            if(desktopMeterTimer is not null && desktopMeterTimerAt<=next)return;
            CancelDesktopMeterTimer();
            desktopMeterTimerAt=next;
            desktopMeterTimer=NSTimer.CreateScheduledTimer(TimeSpan.FromMilliseconds(next-now),_=>
            {
                CancelDesktopMeterTimer();
                RefreshDesktopMeterVisibility();
            });
        }
        else CancelDesktopMeterTimer();
    }

    private void CancelDesktopMeterTimer()
    {
        desktopMeterTimer?.Invalidate();
        desktopMeterTimer?.Dispose();
        desktopMeterTimer=null;
    }

    private void LayoutDesktopMeters()
    {
        for(var i=0;i<desktopMeterLabels.Length;i++)
        {
            if(desktopMeterLabels[i] is not {} label)continue;
            var frame=frames[i].Frame;
            desktopMeterTaps[i].Frame=frame;
            label.Frame=new CGRect(frame.X,frame.GetMaxY(),frame.Width,18);
        }
    }

#if DEBUG
    internal void VerifyDesktopMeterTiming(Action completed)
    {
        SetDesktopMetersAlways(true);
        if(desktopMeterLabels.Any(label=>label.Hidden))throw new InvalidOperationException("Always mode hid a readout.");
        LockDesktopMeters(true);
        if(desktopMeterLabels.Any(label=>!label.Hidden))throw new InvalidOperationException("Scene lock left a readout visible.");
        LockDesktopMeters(false);
        SetDesktopMetersAlways(false);
        UpdateDesktopVital(0,90,100);
        desktopMeterTaps[1].SendActionForControlEvents(UIControlEvent.TouchUpInside);
        UpdateDesktopVital(0,89,100);
        if(desktopMeterLabels[0].Hidden || desktopMeterLabels[1].Hidden)throw new InvalidOperationException("Click or change did not reveal its readout.");
        NSTimer.CreateScheduledTimer(TimeSpan.FromSeconds(1.7),_=>
        {
            if(!desktopMeterLabels[0].Hidden || desktopMeterLabels[1].Hidden)throw new InvalidOperationException("Short change deadline disturbed the click deadline.");
            desktopMeterTaps[1].SendActionForControlEvents(UIControlEvent.TouchUpInside);
            if(!desktopMeterLabels[1].Hidden)throw new InvalidOperationException("Second click did not dismiss the readout.");
            desktopMeterModes[0]=0;
            desktopMeterModes[2]=2;
            ResetDesktopMeterVisibility();
            UpdateDesktopVital(0,88,100);
            if(!desktopMeterLabels[0].Hidden || desktopMeterLabels[2].Hidden)
                throw new InvalidOperationException("Mixed readout modes did not respect independent preferences.");
            desktopMeterTaps[0].SendActionForControlEvents(UIControlEvent.TouchUpInside);
            if(desktopMeterLabels[0].Hidden)throw new InvalidOperationException("Click-only readout did not open.");
            ApplyDesktopMeterModes();
            completed();
        });
    }
#endif

    private void DisposeDesktopMeters()
    {
        CancelDesktopMeterTimer();
        foreach(var label in desktopMeterLabels)label?.Dispose();
        for(var i=0;i<3;i++)desktopMeterTaps[i]?.Dispose();
    }
}
#endif
