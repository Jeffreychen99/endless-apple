using CoreGraphics;
using Foundation;
using UIKit;
using Endless.Apple.World;

namespace Endless.Apple.iOS;

/// <summary>Crisp cached speech above the independently sized game framebuffer.</summary>
internal sealed class WorldSpeechView:UIView
{
    private sealed class Row
    {
        public readonly UIImageView Body=new(),Tail=new();
        public Raster? BodyRaster,TailRaster;
        public bool Seen;
        public void Dispose(){Body.RemoveFromSuperview();Tail.RemoveFromSuperview();Body.Dispose();Tail.Dispose();}
    }
    private readonly SpeechOverlay artwork=new();
    private readonly Dictionary<(bool Npc,int Id),Row> rows=[];
    private readonly Dictionary<Raster,UIImage> images=new(ReferenceEqualityComparer.Instance);
    private readonly List<(bool Npc,int Id)> removed=[];
    private readonly HashSet<Raster> activeImages=new(ReferenceEqualityComparer.Instance);
    private readonly List<Raster> unusedImages=[];
    private IReadOnlyList<WorldSpeechPlacement> placements=[];
    // The 640-pixel desktop board has an eight-pixel border on each side of the world.
#if MACCATALYST
    private const int LogicalWidth=624;
    private (DesktopSpeechName Player,DesktopSpeechName Npc,DesktopSpeechName Group) desktopColors=
        (DesktopSpeechName.Player,DesktopSpeechName.Npc,DesktopSpeechName.Party);
    internal void SetDesktopColors(DesktopSpeechName player,DesktopSpeechName npc,DesktopSpeechName group)
    {
        if(desktopColors==(player,npc,group))return;
        desktopColors=(player,npc,group);
        if(!Hidden && showNames){SetNeedsLayout();LayoutIfNeeded();}
    }
#else
    private const int LogicalWidth=320;
#endif
    private bool showNames;
    internal void SetDisplay(bool visible,bool names)
    {
        if(Hidden==!visible && showNames==names)return;
        showNames=names;Hidden=!visible;
        if(visible){SetNeedsLayout();LayoutIfNeeded();}
    }
    public int RasterBuilds=>artwork.RasterBuilds;
#if DEBUG
    private int prunePasses;
    internal void VerifyCacheChurn()
    {
        LayoutIfNeeded();var saved=placements;var before=prunePasses;var now=Environment.TickCount64;
        var stable=new Endless.Apple.Protocol.WorldSpeech("Still speaking",now){DurationOverrideMilliseconds=60000};
        try
        {
            for(var i=0;i<SpeechOverlay.CacheLimit*3;i++)
            {
                var changing=new Endless.Apple.Protocol.WorldSpeech($"Message {i}",now){DurationOverrideMilliseconds=60000};
                Update([new(1,changing,100,150,4,320,480),new(1,stable,220,220,4,320,480,true)]);
                foreach(var row in rows.Values)
                    if(row.BodyRaster is not {} body || row.TailRaster is not {} tail || row.Body.Image?.Handle!=images[body].Handle || row.Tail.Image?.Handle!=images[tail].Handle)
                        throw new InvalidOperationException("Active speech image was pruned.");
            }
            if(prunePasses==before || images.Count>SpeechOverlay.CacheLimit*2)throw new InvalidOperationException("Speech cache did not prune or exceeded its bound.");
        }
        finally{Update(saved);}
    }
#endif
    public WorldSpeechView()
    {UserInteractionEnabled=false;AccessibilityElementsHidden=true;ClipsToBounds=true;AutoresizingMask=UIViewAutoresizing.FlexibleWidth|UIViewAutoresizing.FlexibleHeight;}
    public void Update(IReadOnlyList<WorldSpeechPlacement> value)
    {
        placements=value;
        if(Hidden || rows.Count==0 && value.Count==0)return;
        SetNeedsLayout();LayoutIfNeeded();
    }
    private UIImage Image(Raster raster)
    {
        if(images.TryGetValue(raster,out var image))return image;
        // Alpha must be retained; NativeWorldImage deliberately presents opaque world buffers.
        using var data=NSData.FromArray(WorldRenderer.Png(raster));image=UIImage.LoadFromData(data)!;
        images.Add(raster,image);return image;
    }
    public override void LayoutSubviews()
    {
        base.LayoutSubviews();var width=(double)Bounds.Width;var height=(double)Bounds.Height;
        if(Hidden || width<1 || height<1)return;
        var density=width/LogicalWidth;var now=Environment.TickCount64;
        foreach(var row in rows.Values)row.Seen=false;
        foreach(var p in placements)
        {
            if(!p.Speech.Active(now))continue;
            // Match UIImageView.ScaleAspectFill, including subpixel crop margins.
            var scale=Math.Max(width/p.ViewportWidth,height/p.ViewportHeight);
            var x=(int)Math.Round(((width-p.ViewportWidth*scale)/2+p.X*scale)/density);
            var y=(int)Math.Round(((height-p.ViewportHeight*scale)/2+p.HeadY*scale)/density)-p.Gap;
#if MACCATALYST
            var palette=p.IsNpc?desktopColors.Npc:p.Speech.IsParty?desktopColors.Group:desktopColors.Player;
#else
            DesktopSpeechName? palette=null;
#endif
            if(artwork.Layout(LogicalWidth,(int)Math.Round(height/density),p.Speech,x,y,pixelDensity:1,
                speakerName:showNames?p.SpeakerName:null,desktopName:palette) is not {} layout)continue;
            var key=(p.IsNpc,p.SpeakerId);
            if(!rows.TryGetValue(key,out var row))
            {
                row=new();rows.Add(key,row);AddSubviews(row.Body,row.Tail);
                foreach(var view in new[]{row.Body,row.Tail})
                {view.Layer.MagnificationFilter=CoreAnimation.CALayer.FilterNearest;view.Layer.MinificationFilter=CoreAnimation.CALayer.FilterNearest;}
            }
            row.Seen=true;
            if(!ReferenceEquals(row.BodyRaster,layout.Body)){row.Body.Image=Image(layout.Body);row.BodyRaster=layout.Body;}
            if(!ReferenceEquals(row.TailRaster,layout.Tail)){row.Tail.Image=Image(layout.Tail);row.TailRaster=layout.Tail;}
            var bodyFrame=new CGRect(layout.Left*density,layout.Top*density,layout.Body.Width*density,layout.Body.Height*density);
            var tailFrame=new CGRect(layout.TailLeft*density,layout.TailTop*density,layout.Tail.Width*density,layout.Tail.Height*density);
            if(row.Body.Frame!=bodyFrame)row.Body.Frame=bodyFrame;if(row.Tail.Frame!=tailFrame)row.Tail.Frame=tailFrame;
        }
        removed.Clear();foreach(var pair in rows)if(!pair.Value.Seen)removed.Add(pair.Key);
        foreach(var id in removed){rows[id].Dispose();rows.Remove(id);}
        if(images.Count>SpeechOverlay.CacheLimit*2)
        {
#if DEBUG
            prunePasses++;
#endif
            activeImages.Clear();unusedImages.Clear();
            foreach(var row in rows.Values)
            {if(row.BodyRaster is {} body)activeImages.Add(body);if(row.TailRaster is {} tail)activeImages.Add(tail);}
            foreach(var image in images.Keys)if(!activeImages.Contains(image))unusedImages.Add(image);
            foreach(var image in unusedImages){images[image].Dispose();images.Remove(image);}
            activeImages.Clear();unusedImages.Clear();
        }
    }
    protected override void Dispose(bool disposing)
    {if(disposing){foreach(var row in rows.Values)row.Dispose();rows.Clear();foreach(var image in images.Values)image.Dispose();images.Clear();}base.Dispose(disposing);}
}
