#if MACCATALYST
using CoreGraphics;
using Endless.Apple.Protocol;
using Foundation;
using UIKit;
namespace Endless.Apple.iOS;

public sealed partial class GameHudView
{
    private readonly UILabel counterLabel=new(){Hidden=true,UserInteractionEnabled=false,
        AccessibilityIdentifier="desktop-performance-counters",Font=EoTypography.Body(14),TextAlignment=UITextAlignment.Center,
        TextColor=UIColor.FromRGB(250,230,170),BackgroundColor=UIColor.FromRGBA(33,27,18,205)};
    private NSTimer? counterTimer;
    private WorldTrafficMeter? traffic;
    private (long Received,long Sent) previousTraffic;
    private bool showFps,showBandwidth;
    private long sampleStart;
    private int framesInSample;
    private void SetupDesktopCounters()
    {
        World.AddSubview(counterLabel);counterLabel.Frame=new CGRect(6,6,76,24);
    }
    internal void BindDesktopTraffic(WorldTrafficMeter meter)
    {
        if(traffic is not null)traffic.Enabled=false;
        traffic=meter;
        if(Window is not null)ApplyDesktopCounters();
    }
    private void ToggleDesktopCounter(string key)
    {
        DesktopInputSettings.Toggle(key);ApplyDesktopCounters();UpdateDesktopInputLabels();
    }
    private void ApplyDesktopCounters()=>StartDesktopCounters(DesktopInputSettings.Read(DesktopInputSettings.ShowFpsKey),
        DesktopInputSettings.Read(DesktopInputSettings.ShowBandwidthKey));
    private void StartDesktopCounters(bool fps,bool bandwidth)
    {
        StopDesktopCounters();
        showFps=fps;showBandwidth=bandwidth;
        if(!fps && !bandwidth)return;
        if(traffic is not null){traffic.Enabled=bandwidth;previousTraffic=traffic.Totals;}
        sampleStart=Environment.TickCount64;framesInSample=0;
        ShowCounterText(bandwidth?"Bandwidth …":"FPS …");counterLabel.Hidden=false;
        counterTimer=NSTimer.CreateScheduledTimer(TimeSpan.FromSeconds(1),_=>UpdateDesktopCounters(Environment.TickCount64));
    }
    private void ShowCounterText(string text)
    {
        if(counterLabel.Text==text)return;
        counterLabel.Text=text;
        var width=counterLabel.SizeThatFits(new CGSize(480,24)).Width+12;
        counterLabel.Frame=new CGRect(6,6,width,24);
    }
    private void UpdateDesktopCounters(long now)
        =>UpdateDesktopCounters(now,traffic?.Totals);
    private void UpdateDesktopCounters(long now,(long Received,long Sent)? current)
    {
        var elapsed=now-sampleStart;
        if(elapsed<=0)return;
        var fps=showFps?$"{Math.Round(1000.0*framesInSample/elapsed)} FPS":null;
        if(showBandwidth)
        {
            string rate="Bandwidth unavailable";
            if(current is {} totals)
            {
                rate=$"↓ {(totals.Received-previousTraffic.Received)*1000.0/elapsed:0} B/s   ↑ {(totals.Sent-previousTraffic.Sent)*1000.0/elapsed:0} B/s";
                previousTraffic=totals;
            }
            ShowCounterText(fps is null?rate:$"{fps}   {rate}");
        }
        else if(fps is not null)ShowCounterText(fps);
        framesInSample=0;sampleStart=now;
    }
    internal void CountDesktopFrame(){if(showFps)framesInSample++;}
    private void StopDesktopCounters()
    {
        showFps=showBandwidth=false;if(traffic is not null)traffic.Enabled=false;
        counterTimer?.Invalidate();counterTimer?.Dispose();counterTimer=null;counterLabel.Hidden=true;
    }
#if DEBUG
    internal void PreviewDesktopBandwidth()
    {
        var meter=new WorldTrafficMeter();
        BindDesktopTraffic(meter);StartDesktopCounters(false,true);
        UpdateDesktopCounters(sampleStart+1000);
        if(counterLabel.Text!="↓ 0 B/s   ↑ 0 B/s" || !meter.Enabled)throw new InvalidOperationException("Idle bandwidth display failed.");
        UpdateDesktopCounters(sampleStart+2000,(6000,512));
        if(counterLabel.Text!="↓ 3000 B/s   ↑ 256 B/s")throw new InvalidOperationException("Elapsed bandwidth rate incorrect.");
        UpdateDesktopCounters(sampleStart+1000,(6000,512));
        if(counterLabel.Text!="↓ 0 B/s   ↑ 0 B/s")throw new InvalidOperationException("Idle interval retained network traffic.");
        StopDesktopCounters();
        if(meter.Enabled || counterTimer is not null)throw new InvalidOperationException("Hidden bandwidth collection still enabled.");
        StartDesktopCounters(true,true);
    }
    internal void PreviewDesktopFps()
    {
        if(!HandleLookupCommand(WorldChat.DesktopSubmission("#ENGINE",WorldChatChannel.Global,null,null)) ||
            lastWorldMessage?.Contains(ServerProfile.Official.Version)!=true ||
            HandleLookupCommand(WorldChat.DesktopSubmission("!Visitor #engine",WorldChatChannel.Local,null,null)))
            throw new InvalidOperationException("Engine command routing failed.");
        StopDesktopCounters();StartDesktopCounters(true,false);
        for(var i=0;i<30;i++)CountDesktopFrame();
        UpdateDesktopCounters(sampleStart+1000);
        if(counterLabel.Text!="30 FPS")throw new InvalidOperationException("Incorrect presented frame rate.");
        UpdateDesktopCounters(sampleStart+1000);
        if(counterLabel.Text!="0 FPS")throw new InvalidOperationException("Idle frame rate did not clear.");
        StopDesktopCounters();
        if(!counterLabel.Hidden || counterTimer is not null)throw new InvalidOperationException("FPS counter still active.");
        StartDesktopCounters(true,false);
    }
#endif
}
#endif
