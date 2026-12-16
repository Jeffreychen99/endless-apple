#if MACCATALYST
using CoreAnimation;
using CoreGraphics;
using Endless.Apple.Protocol;
using Foundation;
using UIKit;

namespace Endless.Apple.iOS;

/// <summary>Native, passive reproduction of the two scoreboard layouts at 71b26c.</summary>
internal sealed class DesktopEventScore: UIView
{
    private const int ScoreWidth=405,TeamWidth=185,TeamSpacing=220;
    private const int HeaderHeight=48,RosterOffset=70,RowHeight=18;
    private const int MeterWidth=133;
    private const string MeterAnimation="meter-flow";
    private static CGRect MeterFrame(int phase) => new(0,phase/3d,1,1/3d);
    private static int FillWidth(int percent) => (int)(Math.Clamp(percent,0,100)*(double)1.33f);
    private readonly UIView canvas=new(){UserInteractionEnabled=false};
    private readonly UIImage frame,rosterFrame,versus,trophy,meterWell;
    private readonly UIImage[] headers=new UIImage[2],bars=new UIImage[2],digits=new UIImage[10],changeArrows=new UIImage[2];
    private readonly Team[] teams;
    private readonly UIImageView separator;
    private int rowCount;
    private EventScore? displayed;
    private sealed class Team
    {
        internal readonly UIImageView Frame=new(),Header=new(),Digit=new(),Award=new(),Meter=new(),Fill=new(),Change=new();
        internal EventScoreChange? LastChange;
        internal readonly UIView Clip=new(){ClipsToBounds=true};
        internal readonly UILabel Value=Text();
        internal readonly List<(UIImageView Frame,UILabel Name,UILabel Points)> Roster=[];
        internal int Count;
    }
    internal DesktopEventScore(string root)
    {
        UserInteractionEnabled=false;IsAccessibilityElement=true;AccessibilityIdentifier="desktop-event-score";
        var sheet=ClientAssets.For(root).Archive("gfx/gfx003.egf").Bitmap(17);
        using var atlas=NativeWorldImage.CreateTransparent(sheet);
        UIImage Cut(int x,int y,int w,int h)
        {
            using var crop=atlas.CGImage!.WithImageInRect(new CGRect(x,y,w,h));
            return UIImage.FromImage(crop!);
        }
        frame=Cut(0,22,185,48);rosterFrame=Cut(0,71,185,17);versus=Cut(121,129,17,9);
        trophy=Cut(145,129,34,32);meterWell=Cut(0,165,137,5);
        for(int i=0;i<2;i++){headers[i]=Cut(0,i*10,172,10);bars[i]=Cut(0,171+i*9,MeterWidth,9);changeArrows[i]=Cut(174,i*10,10,10);}
        for(int i=0;i<10;i++)digits[i]=Cut((i%6)*30,i<6?92:129,29,35);
        teams=[new(),new()];
        for(int i=0;i<2;i++)
        {
            var t=teams[i];t.Frame.Image=frame;t.Header.Image=headers[i];
            t.Award.Image=trophy;t.Meter.Image=meterWell;t.Fill.Image=bars[i];
            foreach(var image in new[]{t.Frame,t.Header,t.Digit,t.Award,t.Meter,t.Fill,t.Change})Pixel(image);
            t.Change.Layer.Opacity=0;
            t.Fill.Layer.ContentsRect=MeterFrame(0);
            t.Clip.AddSubview(t.Fill);
            canvas.AddSubviews(t.Frame,t.Header,t.Digit,t.Award,t.Meter,t.Clip,t.Value,t.Change);
        }
        separator=new UIImageView(versus);Pixel(separator);canvas.AddSubview(separator);AddSubview(canvas);
    }
    private static void Pixel(UIImageView image)=>image.Layer.MagnificationFilter=image.Layer.MinificationFilter=CALayer.FilterNearest;
    private static UILabel Text()=>new(){Font=EoTypography.Body(12),TextColor=UIColor.FromRGB(250,250,250),
        AdjustsFontSizeToFitWidth=true,MinimumScaleFactor=.7f};
    internal int ContentHeight=>rowCount==0?HeaderHeight:RosterOffset+rowCount*RowHeight;
    internal void Set(EventScore score)
    {
        UpdateChange(teams[0], score.Percentage ? null : score.FirstChange, 168);
        UpdateChange(teams[1], score.Percentage ? null : score.SecondChange, 308);
        if(displayed is {} prior && (prior.First,prior.Second,prior.Percentage,prior.HighlightedTeams)==
            (score.First,score.Second,score.Percentage,score.HighlightedTeams) && ReferenceEquals(prior.Players,score.Players))return;
        displayed=score;
        for(int team=0;team<2;team++)
        {
            var t=teams[team];int left=team*TeamSpacing,value=team==0?score.First:score.Second;
            t.Frame.Frame=new CGRect(left,0,TeamWidth,HeaderHeight);t.Frame.Hidden=score.Percentage;
            t.Header.Frame=new CGRect(left+(team==0?13:19),10,172,10);
            t.Digit.Frame=new CGRect(left+(team==0?128:48),16,29,35);
            t.Digit.Hidden=score.Percentage || value is <0 or >9;
            if(!t.Digit.Hidden)t.Digit.Image=digits[value];
            t.Value.Frame=new CGRect(left+(team==0?115:35),16,55,32);
            t.Value.TextAlignment=UITextAlignment.Center;
            t.Value.Hidden=score.Percentage || !t.Digit.Hidden;
            if(!t.Value.Hidden)t.Value.Text=value.ToString();
            t.Award.Frame=new CGRect(left+(team==0?8:162),24,34,32);
            t.Award.Hidden=score.Percentage || (score.HighlightedTeams&(1<<team))==0;
            t.Meter.Frame=new CGRect(left+(team==0?36:11),6,137,5);t.Meter.Hidden=score.Percentage==false;
            int fill=FillWidth(value);
            t.Clip.Frame=new CGRect(left+(team==0?38:147-fill),7,fill,3);
            t.Fill.Frame=new CGRect(0,0,MeterWidth,3);
            t.Clip.Hidden=!score.Percentage || fill==0;
            UpdateMeterAnimation(t);
            int n=0;
            if(!score.Percentage)foreach(var player in score.Players)
            {
                if(player.Team!=team)continue;
                if(n==t.Roster.Count)
                {
                    var bg=new UIImageView(rosterFrame);Pixel(bg);
                    var name=Text();var points=Text();points.TextAlignment=UITextAlignment.Right;
                    canvas.AddSubviews(bg,name,points);t.Roster.Add((bg,name,points));
                }
                var row=t.Roster[n];var y=RosterOffset+n++*RowHeight;
                row.Frame.Frame=new CGRect(left,y,TeamWidth,17);
                row.Name.Frame=new CGRect(left+18,y,130,17);row.Points.Frame=new CGRect(left+148,y,35,17);
                row.Frame.Hidden=row.Name.Hidden=row.Points.Hidden=false;
                row.Name.Text=player.Name;row.Points.Text=player.Points.ToString();
            }
            for(int i=n;i<t.Count;i++)
            {
                var row=t.Roster[i];row.Frame.Hidden=row.Name.Hidden=row.Points.Hidden=true;
            }
            t.Count=n;
        }
        separator.Frame=new CGRect(205,16,17,9);
        rowCount=Math.Max(teams[0].Count,teams[1].Count);
        AccessibilityLabel=$"Red {score.First}; Blue {score.Second}"+(score.Percentage?" percent":"")+
            (score.Players.Count==0?"":". "+string.Join(", ",score.Players.Select(p=>$"{p.Name} {p.Points}")));
        SetNeedsLayout();
    }
    private static void UpdateMeterAnimation(Team team)
    {
        var layer = team.Fill.Layer;
        if (team.Clip.Hidden || UIAccessibility.IsReduceMotionEnabled)
        {
            layer.RemoveAnimation(MeterAnimation);
            return;
        }
        if (layer.AnimationForKey(MeterAnimation) is not null) return;
        using var animation = CAKeyFrameAnimation.GetFromKeyPath("contentsRect");
        using var first = NSValue.FromCGRect(MeterFrame(0));
        using var second = NSValue.FromCGRect(MeterFrame(1));
        using var third = NSValue.FromCGRect(MeterFrame(2));
        animation.Values = [first, second, third, first];
        animation.KeyTimes = [0, 1f/3, 2f/3, 1];
        animation.CalculationMode = CAAnimation.AnimationDiscrete;
        animation.Duration = .3;
        animation.RepeatCount = float.PositiveInfinity;
        layer.AddAnimation(animation,MeterAnimation);
    }

    internal void Hide()
    {
        Hidden=true;
        displayed=null;
        foreach (var team in teams)
        {
            team.Fill.Layer.RemoveAnimation(MeterAnimation);
            team.Change.Layer.RemoveAnimation("score-change");
            team.LastChange=null;
        }
    }

    private void UpdateChange(Team team, EventScoreChange? change, int x)
    {
        if (team.LastChange == change) return;
        team.LastChange = change;
        var layer = team.Change.Layer;
        layer.RemoveAnimation("score-change");
        if (change is not {} pulse) return;

        long age = Math.Max(0, Environment.TickCount64 - pulse.StartedAt);
        if (age >= 1000) return;
        team.Change.Frame = new CGRect(x, 14, 10, 10);
        team.Change.Image = changeArrows[pulse.Increased ? 1 : 0];

        // The original flashes while the remaining 100 ms tick count modulo four is 2 or 3.
        using var animation = CAKeyFrameAnimation.GetFromKeyPath("opacity");
        animation.CalculationMode = CAAnimation.AnimationDiscrete;
        animation.KeyTimes = [0, .1f, .2f, .3f, .4f, .5f, .6f, .7f, .8f, .9f, 1];
        var visible = NSNumber.FromInt32(1);
        var hidden = NSNumber.FromInt32(0);
        using (visible)
        using (hidden)
            animation.Values = [visible, hidden, hidden, visible, visible, hidden, hidden, visible, visible, hidden, hidden];
        animation.Duration = 1;
        animation.TimeOffset = age / 1000d;
        layer.AddAnimation(animation, "score-change");
    }

    public override void LayoutSubviews()
    {
        base.LayoutSubviews();
        var scale=(System.Runtime.InteropServices.NFloat)Math.Min(1,Bounds.Width/ScoreWidth);
        canvas.Bounds=new CGRect(0,0,ScoreWidth,ContentHeight);
        canvas.Transform=CGAffineTransform.MakeScale(scale,scale);
        canvas.Center=new CGPoint(Bounds.Width/2,ContentHeight*scale/2);
    }
#if DEBUG
    internal void VerifyScorePreview(EventScore score,string name)
    {
        LayoutIfNeeded();
        if(score.Percentage)
        {
            if(FillWidth(37)!=49 || FillWidth(80)!=106 || FillWidth(100)!=133)
                throw new InvalidOperationException("Meter scale must use the original truncation.");
            if(teams.Any(t=>!t.Digit.Hidden || !t.Frame.Hidden || t.Clip.Hidden || t.Count!=0) ||
                teams[0].Clip.Frame.Width!=FillWidth(score.First) || teams[1].Clip.Frame.Width!=FillWidth(score.Second))
                throw new InvalidOperationException("Percentage fills or score visibility do not match the mode.");
        }
        else if(teams[0].Count!=2 || teams[1].Count!=1 || teams[0].Digit.Hidden || !teams[1].Digit.Hidden || teams[1].Value.Text!="12")
            throw new InvalidOperationException("Score sprites, fallback number or team rows are wrong.");
        if (!UIAccessibility.IsReduceMotionEnabled && teams.Any(t =>
            (t.Fill.Layer.AnimationForKey(MeterAnimation) is not null) != score.Percentage ||
            (t.Change.Layer.AnimationForKey("score-change") is not null) == score.Percentage))
            throw new InvalidOperationException("Score and meter animations did not follow the active display mode.");
        using var renderer=new UIGraphicsImageRenderer(Bounds.Size);
        using var image=renderer.CreateImage(ctx=>Layer.RenderInContext(ctx.CGContext));
        using var png=image.AsPNG();File.WriteAllBytes($"/tmp/mac-score-original-{name}.png",png!.ToArray());
    }
#endif
    protected override void Dispose(bool disposing)
    {
        if(disposing)
        {
            foreach(var image in headers)image.Dispose();
            foreach(var image in bars)image.Dispose();
            foreach(var image in digits)image.Dispose();
            foreach(var image in changeArrows)image.Dispose();
            frame.Dispose();rosterFrame.Dispose();versus.Dispose();trophy.Dispose();meterWell.Dispose();
        }
        base.Dispose(disposing);
    }
}
public sealed partial class GameHudView
{
    private DesktopEventScore? eventScore;
    private EventScore? lastEventScore;
#if DEBUG
    internal void VerifyEventScore()
    {
        var points=new EventScore(4,12,false,[new(0,"Knight",4),new(0,"Seeker",2),new(1,"Ranger",12)],0){HighlightedTeams=1,
            FirstChange=new(true,Environment.TickCount64),SecondChange=new(false,Environment.TickCount64)};
        UpdateEventScore(points);eventScore!.VerifyScorePreview(points,"points");
        var percentages=points with {First=37,Second=80,Percentage=true};
        UpdateEventScore(percentages);eventScore.VerifyScorePreview(percentages,"meters");
        UpdateEventScore(null);
        if(!eventScore.Hidden)throw new InvalidOperationException("Score did not hide on expiry.");
        UpdateEventScore(points);
        Console.WriteLine("PASS: original scoreboard points, team roster, percentage fills, and expiry.");
    }
#endif
    internal void UpdateEventScore(EventScore? score)
    {
        if(ReferenceEquals(score,lastEventScore))return;
        lastEventScore=score;
        if(score is null){eventScore?.Hide();return;}
        if(eventScore is null)
        {
            eventScore=new DesktopEventScore(desktopAssetRoot){AutoresizingMask=UIViewAutoresizing.FlexibleWidth};
            World.AddSubview(eventScore);
        }
        eventScore.Set(score);
        eventScore.Frame=new CGRect(0,4,World.Bounds.Width,eventScore.ContentHeight);
        eventScore.Hidden=false;
    }
}
#endif
