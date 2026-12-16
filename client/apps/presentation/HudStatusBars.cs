using CoreGraphics;
using UIKit;
using Endless.Apple.Protocol;
using Endless.Apple.World;
namespace Endless.Apple.iOS;

/// <summary>Original status artwork with immediate, local-only fill updates.</summary>
internal sealed partial class HudStatusBars:UIView
{
    private readonly UIImageView[] frames=Enumerable.Range(0,4).Select(_=>new UIImageView()).ToArray();
    private readonly UIView[] clips=Enumerable.Range(0,4).Select(_=>new UIView{ClipsToBounds=true,UserInteractionEnabled=false}).ToArray();
    private readonly UIImageView[] fills=Enumerable.Range(0,4).Select(_=>new UIImageView()).ToArray();
    private readonly double[] fractions=new double[4];
    private readonly PhoneStatusMeter?[] phoneMeters=new PhoneStatusMeter?[4];
    private readonly PresentationValue<(int?,int?,int?,int?,int?,int?)> vitals=new();
    private readonly PresentationValue<(double,string,bool)> experienceState=new();
    internal UIButton ExperienceTap {get;}=new(){AccessibilityIdentifier="hud-tnl",AccessibilityLabel="Experience to next level"};
    internal void Configure(Func<int,int,int,int,int,UIImage> crop,string root)
    {
        string[] names=["Health","TP","Stamina","Experience"];
        for(var i=0;i<4;i++)
        {
#if MACCATALYST
            frames[i].Image=crop(58,i*110,0,107,13);fills[i].Image=crop(58,i*110,14,107,13);
            frames[i].Layer.MagnificationFilter=fills[i].Layer.MagnificationFilter=CoreAnimation.CALayer.FilterNearest;
#endif
            frames[i].IsAccessibilityElement=true;frames[i].AccessibilityIdentifier=$"hud-status-{i}";
            frames[i].AccessibilityLabel=$"{names[i]} unavailable";
#if MACCATALYST
            AddSubview(frames[i]);
#else
            var meter=new PhoneStatusMeter(PhoneHudArtwork.StatusIcon(root,i),PhoneHudArtwork.StatusTile(root,i,false),PhoneHudArtwork.StatusTile(root,i,true),repeats:i!=2);
            meter.AccessibilityIdentifier=$"hud-status-{i}";meter.AccessibilityLabel=$"{names[i]} unavailable";
            phoneMeters[i]=meter;AddSubview(meter);
#endif
        }
#if MACCATALYST
        for(var i=0;i<4;i++){clips[i].AddSubview(fills[i]);AddSubview(clips[i]);}
#endif
        if(phoneMeters[3] is {} experience)experience.Alpha=.45f;
        frames[3].Alpha=.45f;AddSubview(ExperienceTap);
    }
#if DEBUG
    internal void SetPreviewDiagnostics(string value){frames[0].AccessibilityValue=value;if(phoneMeters[0] is {} meter)meter.AccessibilityValue=value;}
#endif
    internal bool UpdateVitals(WorldActor? player)
    {
        if(!vitals.Changed((player?.Hp,player?.MaxHp,player?.Tp,player?.MaxTp,player?.Stamina,player?.MaxStamina)))return false;
        SetMeter(0,player?.Hp,player?.MaxHp,"Health");
        SetMeter(1,player?.Tp,player?.MaxTp,"TP");
        SetMeter(2,player?.Stamina,player?.MaxStamina,"Stamina");
        frames[2].Alpha=player?.MaxStamina is >0?1:.45f;
        if(phoneMeters[2] is {} stamina)stamina.Alpha=frames[2].Alpha;
        return true;
    }
    internal void UpdateExperience(double fraction,string description,bool available)
    {
        var next=available && double.IsFinite(fraction)?Math.Clamp(fraction,0,1):0;
        if(!experienceState.Changed((next,description,available)))return;
        fractions[3]=next;frames[3].Alpha=available?1:.45f;
        if(phoneMeters[3] is {} meter){meter.Alpha=frames[3].Alpha;meter.AccessibilityLabel=available?"Experience":"Experience unavailable";meter.AccessibilityValue=available?description:null;}
        ExperienceTap.AccessibilityValue=description;LayoutFill(3);
    }
    private void SetMeter(int i,int? value,int? maximum,string name)
    {
        var label=value is {} amount?$"{name} {amount} of {maximum}":$"{name} unavailable";
        if(frames[i].AccessibilityLabel!=label)frames[i].AccessibilityLabel=label;
        if(phoneMeters[i] is {} meter)meter.AccessibilityLabel=label;
#if MACCATALYST
        UpdateDesktopVital(i,value,maximum);
#endif
        var fraction=value is {} v && maximum is >0?Math.Clamp((double)v/maximum.Value,0,1):0;
        if(fractions[i]==fraction)return;
        fractions[i]=fraction;LayoutFill(i);
    }
    private void LayoutFill(int i)
    {
        if(phoneMeters[i] is {} meter){meter.Fraction=fractions[i];return;}
        var frame=frames[i].Frame;
        var clip=new CGRect(frame.X,frame.Y,fractions[i]>0?frame.Width*(.18+.82*fractions[i]):0,frame.Height);
        if(clips[i].Frame!=clip)UIView.PerformWithoutAnimation(()=>clips[i].Frame=clip);
    }
    protected override void Dispose(bool disposing)
    {
        if(disposing)
        {
#if MACCATALYST
            DisposeDesktopMeters();
#endif
            foreach(var meter in phoneMeters)meter?.Dispose();
            foreach(var fill in fills)fill.Dispose();
            foreach(var clip in clips)clip.Dispose();
            foreach(var frame in frames)frame.Dispose();
            ExperienceTap.Dispose();
        }
        base.Dispose(disposing);
    }
    public override void LayoutSubviews()
    {
        base.LayoutSubviews();var w=Bounds.Width;
        for(var i=0;i<4;i++)
        {
#if MACCATALYST
            var meterWidth=Math.Min(160,(double)(w-48)/4);
            frames[i].Frame=new CGRect((w-4*meterWidth)/2+i*meterWidth,1,meterWidth-3,20);
#else
            var columnWidth=(w-66)/2;
            frames[i].Frame=new CGRect((i%2)*(columnWidth+12),(i/2)*25,columnWidth,22);
            if(phoneMeters[i] is {} meter){meter.Frame=frames[i].Frame;meter.SetNeedsLayout();}
#endif
            fills[i].Frame=new CGRect(0,0,frames[i].Frame.Width,frames[i].Frame.Height);LayoutFill(i);
        }
        var exp=frames[3].Frame;ExperienceTap.Frame=new CGRect(exp.X,exp.Y,exp.Width,27);
#if MACCATALYST
        LayoutDesktopMeters();
#endif
        if(ViewWithTag(99) is {} exit)
#if MACCATALYST
            exit.Frame=new CGRect(w-38,0,36,Bounds.Height);
#else
            exit.Frame=new CGRect(w-44,1.5f,44,44);
#endif
    }
}
