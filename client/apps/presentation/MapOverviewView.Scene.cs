using Endless.Apple.World;

namespace Endless.Apple.iOS;

internal sealed partial class MapOverviewView
{
    public event Action? ViewChanged;
    public bool FollowsPlayer=>canvas.FollowsPlayer;
    public void RecenterCamera()=>canvas.RecenterCamera();
    public long ViewRevision {get;private set;}
    public WorldView? RequestedView=>Hidden?null:canvas.RequestedView;
    public void PresentFrame(WorldCamera camera,WorldMap map,double scale,int actors,int npcs)
        =>canvas.PresentFrame(new WorldView(camera,scale),map,actors,npcs);

    private sealed partial class MapCanvas
    {
        private bool overviewVisible,inspecting,followingPlayer=true;
        public bool FollowsPlayer=>followingPlayer;
        private WorldView? presentedView;
        private WorldMap? presentedMap;
        private WorldView? requestedView;
        public WorldView? RequestedView=>overviewVisible && inspecting?requestedView:null;
        public bool HasFrame=>presentedView is not null && ReferenceEquals(presentedMap,map);
        private int renderedActorCount,renderedNpcCount;
        public event Action? ViewChanged;
        public event Action? VisibilityChanged;
        public string? ArtworkStatus=>HasFrame?null:"Loading map…";
        public void SetVisible(bool visible)
        {
            if(overviewVisible==visible)return;
            overviewVisible=visible;
            // Adopt the frame already on screen, including its current camera/zoom.
            requestedView=visible?presentedView:null;inspecting=false;followingPlayer=true;
            if(visible){FlushMarkers();RefreshMarkerTargets();UpdateDescription();SetNeedsDisplay();ArtworkChanged?.Invoke();}
            VisibilityChanged?.Invoke();
            ViewChanged?.Invoke();
        }
        public void PresentFrame(WorldView view,WorldMap frameMap,int actors,int npcs)
        {
            var geometryChanged=presentedView!=view || !ReferenceEquals(presentedMap,frameMap);
            var countsChanged=actors!=renderedActorCount || npcs!=renderedNpcCount;
            presentedView=view;presentedMap=frameMap;renderedActorCount=actors;renderedNpcCount=npcs;
            if(geometryChanged)RefreshProjection();
            // Keep newer gesture requests when a slower, earlier frame arrives.
            // The overlay follows that frame; input keeps its canonical view.
            if(overviewVisible && (!inspecting || followingPlayer))requestedView=view;
            // Standing/attack animation frames reuse the overlay's cached layer.
            if(geometryChanged && overviewVisible){RefreshMarkerTargets();SetNeedsDisplay();}
            if(overviewVisible && (geometryChanged || countsChanged)){UpdateDescription();ArtworkChanged?.Invoke();}
        }
        private void RequestView(WorldView view)
        {
            if(map is null)return;
            inspecting=true;followingPlayer=false;
            requestedView=view with {Camera=new WorldCamera(Math.Clamp(view.Camera.X,0,map.Width-1),
                Math.Clamp(view.Camera.Y,0,map.Height-1),view.Camera.Width,view.Camera.Height)};
            ViewChanged?.Invoke();
        }
        public void RecenterCamera()
        {
            if(!overviewVisible || requestedView is not {} view)return;
            ClearSelection();
            inspecting=true;followingPlayer=true;
            if(own is not null)requestedView=view with {Camera=new WorldCamera(own.X,own.Y,view.Camera.Width,view.Camera.Height)};
            VisibilityChanged?.Invoke();
            ViewChanged?.Invoke();
        }
        private double DisplayFactor=1,originX,originY,tileHalfWidth=32,tileHalfHeight=16;
        private CoreGraphics.CGRect canvasBounds;
        private void RefreshProjection()
        {
            canvasBounds=Bounds;
            if(presentedView is not {} view)return;
            DisplayFactor=Math.Max((double)canvasBounds.Width/view.Camera.Width,(double)canvasBounds.Height/view.Camera.Height);
            var origin=view.Project(-.5,-.5);
            originX=(double)canvasBounds.Width/2+(origin.X-view.Camera.Width/2.0)*DisplayFactor;
            originY=(double)canvasBounds.Height/2+(origin.Y-view.Camera.Height/2.0)*DisplayFactor;
            tileHalfWidth=32*view.Scale*DisplayFactor;tileHalfHeight=16*view.Scale*DisplayFactor;
        }
        private double RequestDisplayFactor=>(requestedView??presentedView) is {} view
            ?Math.Max((double)canvasBounds.Width/view.Camera.Width,(double)canvasBounds.Height/view.Camera.Height):1;
        private (double X,double Y) ImagePoint(double x,double y)=>(requestedView??presentedView) is {} view
            ?(view.Camera.Width/2.0+(x-(double)canvasBounds.Width/2)/RequestDisplayFactor,
              view.Camera.Height/2.0+(y-(double)canvasBounds.Height/2)/RequestDisplayFactor):(x,y);
    }
}
