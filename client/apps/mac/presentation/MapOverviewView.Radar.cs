#if MACCATALYST
using CoreGraphics;
using UIKit;

namespace Endless.Apple.iOS;

internal sealed partial class MapOverviewView
{
    private RadarView? radar;
    internal void HideRadar(){if(radar is not null)radar.Hidden=true;}
    internal void DisplayRadar(UIView world,CGRect frame,bool coordinates)
    {
        if(radar is null){radar=new(canvas);world.AddSubview(radar);}
        bool changed=radar.Hidden || radar.Frame!=frame || radar.Coordinates!=coordinates;
        radar.Hidden=false;radar.Frame=frame;radar.Coordinates=coordinates;
        if(changed)radar.SetNeedsDisplay();
    }
    private sealed class RadarView: UIView
    {
        private readonly MapCanvas source;
        internal bool Coordinates;
        internal RadarView(MapCanvas source)
        {
            this.source=source;UserInteractionEnabled=false;Opaque=false;ClipsToBounds=true;
            BackgroundColor=UIColor.FromRGBA(28,25,20,222);
            Layer.BorderWidth=1;Layer.BorderColor=UIColor.FromRGB(156,130,86).CGColor;
            AccessibilityIdentifier="desktop-radar";ContentMode=UIViewContentMode.Redraw;
        }
        public override void Draw(CGRect rect)
        {
            using var context=UIGraphics.GetCurrentContext();
            if(context is not null)source.DrawRadar(context,Bounds,Coordinates);
        }
    }
    private sealed partial class MapCanvas
    {
        public void DrawRadar(CGContext context,CGRect bounds,bool coordinates)
        {
            if(map is null || own is null || bounds.IsEmpty)return;
            FlushMarkers();
            // Project the same map geometry around the confirmed player tile.
            const double halfWidth=6,halfHeight=3;
            var cx=bounds.GetMidX();var cy=(bounds.Height-(coordinates?16:0))/2;
            context.SaveState();
            context.ClipToRect(new CGRect(0,0,bounds.Width,Math.Max(0,cy*2)));
            context.TranslateCTM((nfloat)(cx-(own.X-own.Y)*halfWidth),(nfloat)(cy-(own.X+own.Y+1)*halfHeight));
            context.ScaleCTM((nfloat)(halfWidth/14),(nfloat)(halfHeight/7));
            context.SetFillColor(UIColor.FromRGB(67,59,47).CGColor);
            context.BeginPath();context.MoveTo(0,0);context.AddLineToPoint(map.Width*14,map.Width*7);
            context.AddLineToPoint((map.Width-map.Height)*14,(map.Width+map.Height)*7);
            context.AddLineToPoint(-map.Height*14,map.Height*7);context.ClosePath();context.FillPath();
            if(restrictedPath is not null)
            {context.AddPath(restrictedPath);context.SetFillColor(UIColor.FromRGB(108,92,74).CGColor);context.FillPath();}
            if(showGrid)
            {
                gridPath??=CreateGrid(map.Width,map.Height);context.AddPath(gridPath);
                context.SetStrokeColor(UIColor.FromRGBA(220,206,175,80).CGColor);context.SetLineWidth(1);context.StrokePath();
            }
            var clip=context.GetClipBoundingBox();
            foreach(var marker in markers)
            {
                var x=(marker.X-marker.Y)*14;var y=(marker.X+marker.Y+1)*7;
                var tile=new CGRect(x-14,y-7,28,14);
                if(!clip.IntersectsWith(tile))continue;
                if(showIcons && markerArt.TryGetValue(marker.DesktopFrame,out var image))
                {context.InterpolationQuality=CGInterpolationQuality.None;image.Draw(tile);continue;}
                context.SetFillColor(marker.Color.CGColor);context.SetStrokeColor(marker.Color.CGColor);
                context.BeginPath();context.MoveTo(x,y-7);context.AddLineToPoint(x+14,y);context.AddLineToPoint(x,y+7);
                context.AddLineToPoint(x-14,y);context.ClosePath();context.DrawPath(marker.Hollow?CGPathDrawingMode.Stroke:CGPathDrawingMode.Fill);
            }
            context.RestoreState();
            if(coordinates)
            {
                using var text=new Foundation.NSString($"{own.X}, {own.Y}");
                text.DrawString(new CGPoint(5,bounds.Height-16),new UIStringAttributes{Font=EoTypography.Body(12),ForegroundColor=UIColor.FromRGB(246,225,178)});
            }
        }
    }
}
#endif
