#if DEBUG
using System.Diagnostics;
using CoreGraphics;
using UIKit;
namespace Endless.Apple.iOS;

internal sealed partial class MapOverviewView
{
    internal string VerifyRefreshAllocations()
    {
        LayoutIfNeeded();
        return canvas.VerifyRefreshAllocations();
    }
    private sealed partial class MapCanvas
    {
        internal string VerifyRefreshAllocations()
        {
            RefreshMarkerTargets();
            if(markerTargets.Count==0)throw new InvalidOperationException("Visible map markers required for allocation check.");
            const int samples=100;
            for(var i=0;i<10;i++){RefreshMarkerTargetsBaseline();RefreshMarkerTargets();}
            var clock=Stopwatch.StartNew();
            var before=GC.GetAllocatedBytesForCurrentThread();
            for(var i=0;i<samples;i++)RefreshMarkerTargetsBaseline();
            var baseline=GC.GetAllocatedBytesForCurrentThread()-before;
            var baselineMs=clock.Elapsed.TotalMilliseconds;
            clock.Restart();before=GC.GetAllocatedBytesForCurrentThread();
            for(var i=0;i<samples;i++)RefreshMarkerTargets();
            var optimized=GC.GetAllocatedBytesForCurrentThread()-before;
            var optimizedMs=clock.Elapsed.TotalMilliseconds;
            if(optimized>=baseline)throw new InvalidOperationException($"Marker allocation regression: {optimized} >= {baseline}");
            var result=$"Marker refresh: {samples} samples · {markerTargets.Count} markers · {baseline} -> {optimized} bytes · {baselineMs:F2} -> {optimizedMs:F2} ms";
            Console.WriteLine(result);
            return "Marker allocation check passed. "+result;
        }
        private void RefreshMarkerTargetsBaseline()
        {
            var visible=!overviewVisible || map is null || !HasFrame?[]:markers.Where(m=>MarkerTarget(m).IntersectsWith(canvasBounds)).ToArray();
            var keys=visible.Select(m=>m.Key).ToHashSet();
            foreach(var key in markerTargets.Keys.Where(k=>!keys.Contains(k)).ToArray())
            {markerTargets[key].RemoveFromSuperview();markerTargets[key].Dispose();markerTargets.Remove(key);}
            foreach(var marker in visible)
            {
                if(!markerTargets.TryGetValue(marker.Key,out var target))
                {
                    var key=marker.Key;
                    target=new MarkerTargetButton(()=>{if(markers.FirstOrDefault(m=>m.Key==key) is {} current)Inspect(Point(current.X+.5,current.Y+.5));})
                        {BackgroundColor=UIColor.Clear,AccessibilityIdentifier="map-marker-"+key};
                    markerTargets[key]=target;AddSubview(target);
                }
                var frame=MarkerTarget(marker);if(target.Frame!=frame)target.Frame=frame;
                var label=marker.Name+". "+marker.Detail;if(target.AccessibilityLabel!=label)target.AccessibilityLabel=label;
                target.AccessibilityHint="Show map details";
            }
        }
    }
}
#endif
