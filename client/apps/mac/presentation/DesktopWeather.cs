#if MACCATALYST
using CoreAnimation;
using CoreGraphics;
using Endless.Apple.Protocol;
using Endless.Apple.World;
using Foundation;
using UIKit;
namespace Endless.Apple.iOS;

// Animate screen-space weather independently from world painting. A stationary
// camera can keep its cached scene and picking buffer throughout a storm.
internal sealed class DesktopWeather(string root,Action drained):UIView
{
    private MapWeather weather;
    private int detail=DesktopInputSettings.WeatherDetail;
    private CGSize lastSize;
    private long? frostPulse;
    private NSTimer? frostCycleTimer;
    private double frostCycleStart,frostHold;
    private const double FrostActiveSeconds=8,FrostCycleSeconds=16.1;
    private readonly Dictionary<(int Tile,int X,int Y,int Side),UIImage> pictures=[];
    private EgfArchive? weatherArt;
    private readonly List<(CALayer Root,CALayer[] Frames)> rainSplashes=[];
    private NSTimer? rainSplashTimer;
    private UIImage[]? rainSplashFrames;
    private CAKeyFrameAnimation[]? rainSplashAnimations;
    private int rainSplashCursor;
    private NSTimer? drainTimer;
    private double precipitationStarted;
    internal void Set(MapWeather value,long? pulse)
    {
        var changedPulse=pulse!=frostPulse;frostPulse=pulse;
        if(drainTimer is not null)
        {
            StopDrain();
            lastSize=CGSize.Empty;SetNeedsLayout();
        }
        if(weather==value)
        {
            if(changedPulse && value.Kind==4 && pulse is not null)
            {
                var now=CAAnimation.CurrentMediaTime();
                var remainingHold=Math.Max(0,frostCycleStart+frostHold-now);
                StartFrost(now,remainingHold,peak:true);
            }
            return;
        }
        StopFrostClock();
        weather=value;lastSize=CGSize.Empty;SetNeedsLayout();
    }
    internal void SetDetail(int value)
    {
        if(detail==value)return;
        detail=value;
        if(weather.Kind is not (6 or 7))return;
        lastSize=CGSize.Empty;SetNeedsLayout();
    }

    private static int ParticleCount(MapWeather weather,int detail)=>detail switch
    {
        0=>24,1=>40,2=>80,
        _=>weather.Level switch {0=>15,1=>30,2=>weather.Kind==6?50:90,_=>weather.Kind==6?100:120}
    };

    public override void LayoutSubviews()
    {
        base.LayoutSubviews();
        if(drainTimer is not null || lastSize==Bounds.Size || Bounds.IsEmpty)return;
        lastSize=Bounds.Size;ResetLayers();
        var scale=(double)Bounds.Width/624;
        if(weather.Kind==4)
        {
            for(int i=0;i<4;i++)
            {
                var corner=LayerFor(Texture(4,i%2*100,i/2*100,100));
                corner.Frame=new CGRect(i%2==0?0:Bounds.Width-100*scale,i<2?0:Bounds.Height-100*scale,100*scale,100*scale);
            }
            var now=CAAnimation.CurrentMediaTime();
            if(frostCycleTimer is null)StartFrost(now,0,frostPulse is {} at && Environment.TickCount64-at is >=0 and <500);
            else ApplyFrostAnimation();
            return;
        }
        AddPrecipitation(scale);
    }

    private void AddPrecipitation(double scale)
    {
        var snow=weather.Kind==6;
        precipitationStarted=CAAnimation.CurrentMediaTime();
        var rng=new Random(weather.Kind*11+weather.Level);
        int count=ParticleCount(weather,detail);
        var textures=new UIImage[snow?9:weather.Level+1];
        for(int i=0;i<textures.Length;i++)textures[i]=Texture(13,(snow?i:9+i)*8,29,7);
        // Rain shares a wind velocity. Snow uses an individual sway phase.
        var windPerTick=4+rng.Next(15);
        for(int i=0;i<count;i++)
        {
            var node=LayerFor(textures[rng.Next(textures.Length)]);
            node.Bounds=new CGRect(0,0,7*scale,7*scale);
            double x=7+rng.NextDouble()*Math.Max(1,Bounds.Width/scale-15)-(snow?0:rng.Next(100));
            double startY=snow?0:-20;
            double endY=Math.Max(startY+1,Bounds.Height/scale-rng.Next(10)*10);
            double velocity=snow ? .3+.2*rng.Next(1,11) : 20+rng.Next(10);
            var ticks=(endY-startY)/velocity;
            using var path=new CGPath();
            var phase=rng.Next(60);
            path.MoveToPoint((nfloat)((x+(snow?SnowSway(phase,0):0))*scale),(nfloat)(startY*scale));
            int segments=snow?Math.Clamp((int)Math.Ceiling(ticks/3),8,256):1;
            for(int point=1;point<=segments;point++)
            {
                double fraction=(double)point/segments;
                double offset=snow?SnowSway(phase,ticks*fraction):windPerTick*ticks*fraction;
                path.AddLineToPoint((nfloat)((x+offset)*scale),(nfloat)((startY+(endY-startY)*fraction)*scale));
            }
            using var fall=CAKeyFrameAnimation.GetFromKeyPath("position");
            fall.Path=path;fall.Duration=ticks*.1;
            fall.TimeOffset=rng.NextDouble()*fall.Duration;fall.RepeatCount=float.PositiveInfinity;
            fall.BeginTime=node.ConvertTimeFromLayer(precipitationStarted,null);
            node.AddAnimation(fall,"fall");
        }
        if(!snow)StartRainSplashes(scale);
    }

    internal bool FinishPrecipitation()
    {
        if(drainTimer is not null)return true;
        if(weather.Kind is not (6 or 7) || Layer.Sublayers is not {Length:>0} layers)return false;
        var now=CAAnimation.CurrentMediaTime();
        var elapsed=Math.Max(0,now-precipitationStarted);
        var remaining=0.0;
        CATransaction.Begin();
        CATransaction.DisableActions=true;
        foreach(var particle in layers)
        {
            using var animation=particle.AnimationForKey("fall");
            if(animation is not CAKeyFrameAnimation active || active.Duration<=0)continue;
            using var fall=CAKeyFrameAnimation.GetFromKeyPath("position");
            fall.Path=active.Path;fall.Duration=active.Duration;
            fall.TimeOffset=(elapsed+active.TimeOffset)%fall.Duration;
            fall.BeginTime=particle.ConvertTimeFromLayer(now,null);
            fall.RepeatCount=0;
            remaining=Math.Max(remaining,fall.Duration-fall.TimeOffset);
            // Once the final fall completes, its model position is offscreen.
            particle.Position=new CGPoint(-100,-100);
            particle.AddAnimation(fall,"fall");
        }
        CATransaction.Commit();
        if(remaining==0)return false;
        drainTimer=NSTimer.CreateTimer(TimeSpan.FromSeconds(remaining),_=>drained());
        NSRunLoop.Main.AddTimer(drainTimer,NSRunLoopMode.Common);
        return true;
    }

    private void StopDrain()
    {
        drainTimer?.Invalidate();drainTimer?.Dispose();drainTimer=null;
    }

    private void StartRainSplashes(double scale)
    {
        rainSplashFrames=[Texture(13,14*8,29,7),Texture(13,15*8,29,7),Texture(13,16*8,29,7)];
        rainSplashAnimations=new CAKeyFrameAnimation[3];
        using var zero=NSNumber.FromInt32(0);
        using var one=NSNumber.FromInt32(1);
        for(int frame=0;frame<3;frame++)
        {
            var animation=CAKeyFrameAnimation.GetFromKeyPath("opacity");
            animation.Values=[frame==0?one:zero,frame==1?one:zero,frame==2?one:zero,zero];
            animation.KeyTimes=[0,NSNumber.FromDouble(1.0/3),NSNumber.FromDouble(2.0/3),1];
            animation.CalculationMode=CAAnimation.AnimationDiscrete;
            animation.Duration=.3;
            rainSplashAnimations[frame]=animation;
        }
        rainSplashCursor=0;
        rainSplashTimer=NSTimer.CreateRepeatingTimer(TimeSpan.FromMilliseconds(100),_=>SpawnRainSplashes(scale,Random.Shared));
        NSRunLoop.Main.AddTimer(rainSplashTimer,NSRunLoopMode.Common);
    }

    private void SpawnRainSplashes(double scale,Random rng)
    {
        var attempts=weather.Level switch {0=>1,1=>2,2=>4,_=>6};
        var frames=rainSplashFrames!;
        var animations=rainSplashAnimations!;
        CATransaction.Begin();
        CATransaction.DisableActions=true;
        for(var i=0;i<attempts;i++)
        {
            if(rng.Next(3)!=0)continue;
            // Each tick can start at most six splashes, each lasting three ticks.
            if(rainSplashes.Count<=rainSplashCursor)
            {
                var root=new CALayer();
                Layer.AddSublayer(root);
                var sprites=new CALayer[frames.Length];
                for(int frame=0;frame<frames.Length;frame++)
                {
                    var sprite=new CALayer{Contents=frames[frame].CGImage,Opacity=0,
                        Frame=new CGRect(0,0,7*scale,7*scale),MagnificationFilter=CALayer.FilterNearest};
                    root.AddSublayer(sprite);sprites[frame]=sprite;
                }
                rainSplashes.Add((root,sprites));
            }
            var splash=rainSplashes[rainSplashCursor];
            rainSplashCursor=(rainSplashCursor+1)%18;
            splash.Root.Frame=new CGRect(rng.NextDouble()*Bounds.Width,rng.NextDouble()*Bounds.Height,7*scale,7*scale);
            for(int frame=0;frame<animations.Length;frame++)splash.Frames[frame].AddAnimation(animations[frame],"splash");
        }
        CATransaction.Commit();
    }

    private const int SnowPhasePeriod=62;
    private static readonly double[] SnowOffsets=Enumerable.Range(0,SnowPhasePeriod+1)
        .Select(phase=>Math.Sin(phase*.1)*2).ToArray();

    private static double SnowSway(int initialPhase,double ticks)
    {
        int wholeTicks=(int)ticks;
        int phase=initialPhase+4*wholeTicks;
        if(phase>SnowPhasePeriod)phase=(phase-1)%SnowPhasePeriod+1;
        int next=phase+4;
        if(next>SnowPhasePeriod)next-=SnowPhasePeriod;
        return SnowOffsets[phase]+(SnowOffsets[next]-SnowOffsets[phase])*(ticks-wholeTicks);
    }

    private double frostInitialPhase;

    private void StartFrost(double now,double hold,bool peak)
    {
        StopFrostClock();
        frostCycleStart=now;frostHold=hold;frostInitialPhase=peak?4:0;
        ApplyFrostAnimation();
        var duration=frostHold+FrostCycleSeconds-frostInitialPhase;
        frostCycleTimer=NSTimer.CreateTimer(TimeSpan.FromSeconds(duration),_=>
            StartFrost(CAAnimation.CurrentMediaTime(),Random.Shared.Next(50)*.1,peak:false));
        NSRunLoop.Main.AddTimer(frostCycleTimer,NSRunLoopMode.Common);
    }

    private void ApplyFrostAnimation()
    {
        var active=FrostActiveSeconds-frostInitialPhase;
        var duration=frostHold+FrostCycleSeconds-frostInitialPhase;
        using var animation=CAKeyFrameAnimation.GetFromKeyPath("opacity");
        var start=(float)(40+10*frostInitialPhase)/256;
        if(frostInitialPhase==0)
        {
            animation.Values=[NSNumber.FromFloat(start),NSNumber.FromFloat(start),NSNumber.FromFloat(80/256f),
                NSNumber.FromFloat(40/256f),NSNumber.FromFloat(0),NSNumber.FromFloat(0)];
            animation.KeyTimes=[0,NSNumber.FromDouble(frostHold/duration),NSNumber.FromDouble((frostHold+4)/duration),
                NSNumber.FromDouble((frostHold+active-.001)/duration),NSNumber.FromDouble((frostHold+active)/duration),1];
        }
        else
        {
            animation.Values=[NSNumber.FromFloat(start),NSNumber.FromFloat(start),NSNumber.FromFloat(40/256f),
                NSNumber.FromFloat(0),NSNumber.FromFloat(0)];
            animation.KeyTimes=[0,NSNumber.FromDouble(frostHold/duration),NSNumber.FromDouble((frostHold+active-.001)/duration),
                NSNumber.FromDouble((frostHold+active)/duration),1];
        }
        animation.Duration=duration;
        foreach(var corner in Layer.Sublayers??[])
        {
            animation.BeginTime=corner.ConvertTimeFromLayer(frostCycleStart,null);
            corner.Opacity=0;
            corner.AddAnimation(animation,"frost");
        }
    }

    private void StopFrostClock()
    {
        frostCycleTimer?.Invalidate();
        frostCycleTimer?.Dispose();
        frostCycleTimer=null;
    }

#if DEBUG
    internal void VerifyPrecipitation()
    {
        if(SnowSway(58,1)!=SnowOffsets[62] || SnowSway(59,1)!=SnowOffsets[1] ||
            SnowSway(62,1)!=SnowOffsets[4] || SnowSway(62,31)!=SnowOffsets[62] ||
            Math.Abs(SnowSway(62,.5)-(SnowOffsets[62]+SnowOffsets[4])*.5)>1e-12)
            throw new InvalidOperationException("Snow sway does not follow the desktop tick wrap.");
        SetDetail(0);LayoutIfNeeded();
        if(Layer.Sublayers?.Length!=24)throw new InvalidOperationException("Low weather density did not reach the compositor.");
        SetDetail(3);LayoutIfNeeded();
        if(Layer.Sublayers?.Length!=(weather.Kind==6?50:90))
            throw new InvalidOperationException("Best weather density did not use the server level.");
        var particles=Layer.Sublayers;
        if(particles is not {Length:>0})throw new InvalidOperationException("Precipitation has no particles.");
        var cached=pictures.ToArray();
        var size=Bounds;
        Bounds=new CGRect(size.X,size.Y,size.Width-1,size.Height);
        SetNeedsLayout();LayoutIfNeeded();
        if(pictures.Count!=cached.Length || cached.Any(entry=>!ReferenceEquals(entry.Value,pictures[entry.Key])))
            throw new InvalidOperationException("Resizing decoded the storm textures again.");
        Bounds=size;SetNeedsLayout();LayoutIfNeeded();
        foreach(var particle in Layer.Sublayers??[])
        {
            using var fall=particle.AnimationForKey("fall");
            if(fall is not CAKeyFrameAnimation motion || motion.Path is null || motion.Duration<=0 ||
                !double.IsFinite(motion.Duration))
                throw new InvalidOperationException("Invalid compositor particle trajectory.");
        }
        if(weather.Kind==7)
        {
            var rng=new Random(459);
            for(int i=0;i<40;i++)SpawnRainSplashes((double)Bounds.Width/624,rng);
            if(rainSplashes.Count is <1 or >18 ||
                rainSplashes.Any(splash=>splash.Frames.Any(layer=>layer.AnimationForKey("splash") is not CAKeyFrameAnimation {Duration:.3})))
                throw new InvalidOperationException("Rain splash layers failed to animate or exceeded the pool.");
        }
        if(!FinishPrecipitation() || drainTimer is null)
            throw new InvalidOperationException("Precipitation was removed instead of draining.");
        foreach(var particle in Layer.Sublayers??[])
        {
            using var remaining=particle.AnimationForKey("fall");
            if(remaining is CAKeyFrameAnimation {RepeatCount:>0})
                throw new InvalidOperationException("A stopped storm still spawns precipitation.");
        }
        Set(weather,null);LayoutIfNeeded();
        if(drainTimer is not null || Layer.Sublayers?.Length!=ParticleCount(weather,detail))
            throw new InvalidOperationException("Restarting weather did not clear the drain timer.");
    }

    internal void VerifyFrostCycle()
    {
        LayoutIfNeeded();
        var now=CAAnimation.CurrentMediaTime();
        StartFrost(now,3,peak:false);
        var size=Bounds;
        Bounds=new CGRect(size.X,size.Y,size.Width-1,size.Height);
        SetNeedsLayout();LayoutIfNeeded();
        if(frostCycleStart!=now || frostHold!=3 || Layer.Sublayers?.Length!=4)
            throw new InvalidOperationException("Resizing restarted the frost clock.");
        Set(weather,Environment.TickCount64);
        if(frostInitialPhase!=4 || frostHold<=0 || frostHold>3)
            throw new InvalidOperationException("Frost burst failed to preserve the active hold.");
        Bounds=size;SetNeedsLayout();LayoutIfNeeded();
    }
#endif

    private UIImage Texture(int tile,int x,int y,int side)
    {
        var key=(tile,x,y,side);
        if(pictures.TryGetValue(key,out var image))return image;
        weatherArt??=ClientAssets.For(root).Archive("gfx/gfx003.egf");
        image=DesktopHudArt.Crop(weatherArt.Bitmap(tile),x,y,side,side,transparentBlack:true);
        pictures.Add(key,image);
        return image;
    }
    private CALayer LayerFor(UIImage image)
    {
        var part=new CALayer{Contents=image.CGImage,MagnificationFilter=CALayer.FilterNearest};
        Layer.AddSublayer(part);return part;
    }
    private void ResetLayers()
    {
        StopDrain();
        rainSplashTimer?.Invalidate();rainSplashTimer?.Dispose();rainSplashTimer=null;
        if(rainSplashAnimations is {} animations)foreach(var animation in animations)animation.Dispose();
        rainSplashAnimations=null;rainSplashFrames=null;
        foreach(var splash in rainSplashes)
            foreach(var frame in splash.Frames){frame.RemoveFromSuperLayer();frame.Dispose();}
        rainSplashes.Clear();
        foreach(var child in Layer.Sublayers??[]){child.RemoveFromSuperLayer();child.Dispose();}
    }
    protected override void Dispose(bool disposing)
    {
        if(disposing)
        {
            StopFrostClock();
            ResetLayers();
            foreach(var picture in pictures.Values)picture.Dispose();
            pictures.Clear();
        }
        base.Dispose(disposing);
    }
}
public sealed partial class GameHudView
{
    private DesktopWeather? weatherOverlay;
    private int? weatherScene;
    internal void UpdateDesktopWeather(MapWeather value,long? frostPulse=null,bool allowDrain=false,int? scene=null)
    {
        if(weatherScene!=scene){weatherScene=scene;RemoveDesktopWeather();}
        if(!value.Active || Window is null)
        {
            if(!allowDrain || value.Kind!=0 || Window is null || weatherOverlay?.FinishPrecipitation()!=true)
                RemoveDesktopWeather();
            return;
        }
        if(weatherOverlay is null)
        {
            weatherOverlay=new DesktopWeather(desktopAssetRoot,RemoveDesktopWeather){Frame=World.Bounds,AutoresizingMask=UIViewAutoresizing.FlexibleWidth|UIViewAutoresizing.FlexibleHeight,
                UserInteractionEnabled=false,AccessibilityElementsHidden=true,ClipsToBounds=true};
            World.InsertSubview(weatherOverlay,0);
        }
        weatherOverlay.Set(value,frostPulse);
    }
#if DEBUG
    internal void VerifyDesktopPrecipitation(bool snow)
    {
        var weather=new MapWeather(snow?6:7,2);
        UpdateDesktopWeather(weather,scene:1);
        (weatherOverlay??throw new InvalidOperationException("Weather overlay is missing.")).VerifyPrecipitation();
        UpdateDesktopWeather(default,allowDrain:true,scene:2);
        if(weatherOverlay is not null)
            throw new InvalidOperationException("The prior map's weather survived the scene change.");
        UpdateDesktopWeather(weather,scene:2);
        Foundation.NSTimer.CreateScheduledTimer(TimeSpan.FromMilliseconds(350),
            _=>CaptureDesktopPreview(snow?"eo-desktop-snow-motion":"eo-desktop-rain-motion"));
    }

    internal void VerifyDesktopFrost()
    {
        UpdateDesktopWeather(new MapWeather(4,0));
        (weatherOverlay??throw new InvalidOperationException("Frost overlay is missing.")).VerifyFrostCycle();
        Foundation.NSTimer.CreateScheduledTimer(TimeSpan.FromMilliseconds(250),_=>CaptureDesktopPreview("eo-desktop-frost-clock"));
    }
#endif
    private void RemoveDesktopWeather()
    {if(weatherOverlay is {} layer){weatherOverlay=null;layer.RemoveFromSuperview();layer.Dispose();}}
}
#endif
