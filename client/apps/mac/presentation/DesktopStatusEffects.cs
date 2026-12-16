#if MACCATALYST
using CoreAnimation;
using CoreGraphics;
using Endless.Apple.Protocol;
using UIKit;

namespace Endless.Apple.iOS;

internal sealed class DesktopStatusEffects : UIView
{
    private readonly UIImage atlas;
    private readonly Func<int,(string,UIImage?)> skill;
    private readonly List<(UIImageView Icon,UILabel Count,ActiveStatus Value,string Name)> rows=[];
    private readonly UILabel detail=new(){Hidden=true,Font=EoTypography.Body(12),TextColor=UIColor.White,
        BackgroundColor=UIColor.FromRGBA(31,25,17,225),TextAlignment=UITextAlignment.Center};
    private int hover=-1;
    private long shownSecond=-1;

    internal DesktopStatusEffects(string root,Func<int,(string,UIImage?)> skill)
    {
        this.skill=skill;
        atlas=NativeWorldImage.CreateTransparent(ClientAssets.For(root).Archive("gfx/gfx003.egf").Bitmap(20));
        AddSubview(detail);
        AddGestureRecognizer(new UIHoverGestureRecognizer(g=>
        {
            var p=g.LocationInView(this);
            hover=g.State==UIGestureRecognizerState.Ended || g.State==UIGestureRecognizerState.Cancelled
                ?-1:rows.FindIndex(r=>r.Icon.Frame.Contains(p));
            shownSecond=-1;UpdateDetail();
        }));
    }

    public override UIView? HitTest(CGPoint point,UIEvent? evt)=>
        !Hidden && rows.Any(r=>r.Icon.Frame.Contains(point))?this:null;

    internal void Set(IReadOnlyList<ActiveStatus> values)
    {
        foreach(var row in rows){row.Icon.RemoveFromSuperview();row.Count.RemoveFromSuperview();row.Icon.Dispose();row.Count.Dispose();}
        rows.Clear();hover=-1;detail.Hidden=true;
        foreach(var value in values)
        {
            var (name,image)=value.Server?(value.ServerName,atlas):skill(value.Id);
            var icon=new UIImageView(image){IsAccessibilityElement=true,AccessibilityLabel=name,ContentMode=UIViewContentMode.ScaleToFill};
            icon.Layer.MagnificationFilter=CALayer.FilterNearest;
            if(value.Server)icon.Layer.ContentsRect=new CGRect((Math.Clamp(value.Id,0,9)*20+2)/atlas.Size.Width,42/atlas.Size.Height,
                16/atlas.Size.Width,16/atlas.Size.Height);
            var count=new UILabel{Hidden=value.Stacks<2,Text=value.Stacks.ToString(),Font=EoTypography.Body(10),
                TextAlignment=UITextAlignment.Right,TextColor=UIColor.White,ShadowColor=UIColor.Black,ShadowOffset=new CGSize(1,1)};
            rows.Add((icon,count,value,name));AddSubviews(icon,count);
        }
        BringSubviewToFront(detail);SetNeedsLayout();
    }

    public override void LayoutSubviews()
    {
        base.LayoutSubviews();int left=0,right=0;
        foreach(var row in rows)
        {
            double x=row.Value.Server?18+20*left++:Bounds.Width-38-20*right++;
            row.Icon.Frame=new CGRect(x,0,18,18);row.Count.Frame=new CGRect(x+4,8,15,12);
        }
        if(hover>=0)PlaceDetail();
    }

    internal void UpdateDetail()
    {
        if(hover<0 || hover>=rows.Count){detail.Hidden=true;return;}
        var row=rows[hover];bool permanent=row.Value.ExpiresAt==long.MaxValue;
        long seconds=permanent?0:Math.Max(0,row.Value.ExpiresAt-Environment.TickCount64+999)/1000;
        if(shownSecond==seconds)return;
        shownSecond=seconds;
        detail.Text=row.Name+(row.Value.Stacks>1?$" ×{row.Value.Stacks}":"")+
            (permanent?"":$"  {TimeSpan.FromSeconds(seconds):g}");
        detail.Hidden=false;PlaceDetail();
    }
    private void PlaceDetail()
    {
        var width=Math.Min(Bounds.Width,detail.SizeThatFits(new CGSize(Bounds.Width,24)).Width+14);
        detail.Frame=new CGRect(Math.Clamp(rows[hover].Icon.Frame.X,0,Bounds.Width-width),21,width,20);
    }
}

public sealed partial class GameHudView
{
    private DesktopStatusEffects? statusDisplay;
    private IReadOnlyList<ActiveStatus>? shownStatuses;
    internal void UpdateActiveStatuses(IReadOnlyList<ActiveStatus> values)
    {
        if(ReferenceEquals(shownStatuses,values)){statusDisplay?.UpdateDetail();return;}
        shownStatuses=values;
        if(values.Count==0){if(statusDisplay is {} hidden)hidden.Hidden=true;return;}
        if(statusDisplay is null)
        {
            statusDisplay=new(desktopAssetRoot,id=>skills.Catalog.Find(id) is {} s?(s.Name,skills.Icon(s.Icon)):($"Skill {id}",null))
            {
                Frame=new CGRect(0,Math.Max(0,World.Bounds.Height-42),World.Bounds.Width,42),
                AutoresizingMask=UIViewAutoresizing.FlexibleWidth|UIViewAutoresizing.FlexibleTopMargin
            };
            World.AddSubview(statusDisplay);
        }
        statusDisplay.Set(values);statusDisplay.Hidden=false;
    }
}
#endif
