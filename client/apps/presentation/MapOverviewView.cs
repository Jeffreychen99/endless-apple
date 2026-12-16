using CoreGraphics;
using Endless.Apple.Protocol;
using Endless.Apple.World;
using UIKit;

namespace Endless.Apple.iOS;

/// <summary>Desktop minimap projection adapted to a touchable, full-area wireframe.</summary>
internal sealed partial class MapOverviewView : UIView
{
    private readonly UILabel title=Label(16.5f),legend=Label(11),hint=Label(11);
    private readonly MapCanvas canvas;
    public MapOverviewView(NpcCatalog catalog,UIImage buttonArt,string assetRoot)
    {
        AccessibilityIdentifier="hud-map-overview";BackgroundColor=UIColor.Clear;Opaque=false;ClipsToBounds=true;
        canvas=new MapCanvas(catalog,assetRoot);canvas.ArtworkChanged+=RefreshHint;AddSubview(canvas);
        canvas.VisibilityChanged+=()=>ViewRevision++;
        canvas.ViewChanged+=()=>ViewChanged?.Invoke();
        ConfigureInspection(buttonArt,assetRoot);
        title.AccessibilityIdentifier="map-overview-title";
        legend.Lines=4;legend.AccessibilityIdentifier="map-legend";
        hint.Text="Pinch to zoom · Drag to pan";hint.TextAlignment=UITextAlignment.Center;
        foreach(var label in new[]{title,legend,hint})label.BackgroundColor=UIColor.FromRGBA(17,25,32,210);
        AddSubview(title);AddSubview(legend);AddSubview(hint);
    }
    internal void SetMapDisplay(bool grid,bool icons)
    {
        canvas.SetMapDisplay(grid,icons);
#if MACCATALYST
        radar?.SetNeedsDisplay();
#endif
    }
    private static UILabel Label(nfloat size)=>new(){Font=EoTypography.Body(size),TextColor=UIColor.FromRGB(240,225,180)};
    public void Update(WorldMap? map,WorldActor? own,IReadOnlyList<WorldActor> players,IReadOnlyList<WorldNpc> npcs,IReadOnlyDictionary<int,int>? amounts)
    {
        var legendText=(own is null?"Coordinates unavailable":$"You: {own.X}, {own.Y}")+"\nOrange: You · Green: Players\nRed: Creatures · Purple: NPCs\nBlue !: Objects / exits · Cyan: Ore · Brown: Wood";
        if(legend.Text!=legendText)legend.Text=legendText;
        var mapName=map?.Name??"Loading area…";if(title.Text!=mapName)title.Text=mapName;var changed=canvas.Update(map,own,players,npcs,amounts);
#if MACCATALYST
        if(changed && radar is {Hidden:false})radar.SetNeedsDisplay();
#endif
        RefreshHint();
    }
    private void RefreshHint()
    {var text=canvas.ArtworkStatus??"Pinch to zoom · Drag to pan";if(hint.Text!=text)hint.Text=text;}
    public override bool Hidden {get=>base.Hidden;set{base.Hidden=value;canvas.SetVisible(!value);if(value)canvas.ClearSelection();}}
    protected override void Dispose(bool disposing)
    {if(disposing){
#if MACCATALYST
        radar?.RemoveFromSuperview();radar?.Dispose();
#endif
        inspectionBackground.Image=null;inspectionWood?.Dispose();inspectionControl?.Dispose();
        ViewChanged=null;canvas.Dispose();}base.Dispose(disposing);}
    public override void LayoutSubviews()
    {
        base.LayoutSubviews();title.Frame=new CGRect(10,4,Math.Max(0,Bounds.Width-20),36);
        legend.Frame=new CGRect(10,42,Bounds.Width-20,64);
        hint.Frame=new CGRect(6,Bounds.Height-25,Bounds.Width-12,22);
        canvas.Frame=Bounds;
        LayoutInspection();
    }
    private sealed partial class MapCanvas : UIView
    {
        private readonly NpcCatalog catalog;
        private readonly ItemCatalog resourceItems;
        public event Action? ArtworkChanged;
        private WorldMap? map;
        private WorldActor? own;
        private IReadOnlyList<WorldActor> players=[];
        private IReadOnlyList<WorldNpc> npcs=[];
        private IReadOnlyDictionary<int,int>? amounts;
        private readonly Dictionary<int,int> lastAmounts=[];
        private CGSize priorSize;
        private bool markersDirty=true;
        private CGPath? restrictedPath,gridPath;
        private bool showGrid=true,showIcons=true;
        public void SetMapDisplay(bool grid,bool icons)
        {
            if(grid==showGrid && icons==showIcons)return;
            showGrid=grid;showIcons=icons;
            if(overviewVisible)SetNeedsDisplay();
        }
        public MapCanvas(NpcCatalog catalog,string assetRoot)
        {
            this.catalog=catalog;resourceItems=ClientAssets.For(assetRoot).Store.Items;ClipsToBounds=true;Opaque=false;BackgroundColor=UIColor.Clear;
            LoadMarkerArt(assetRoot);
            AccessibilityIdentifier="map-grid";
            var pinch=new UIPinchGestureRecognizer(g=>
            {
                ClearSelection();
                if(requestedView is not {} view)return;
                var p=g.LocationInView(this);var pixel=ImagePoint(p.X,p.Y);
                RequestView(view.ZoomAt(WorldZoom.Scale(WorldZoom.Clamp(WorldZoom.Magnification(view)*(double)g.Scale),view.Camera.Width),pixel.X,pixel.Y));g.Scale=1;
            });AddGestureRecognizer(pinch);
            var pan=new UIPanGestureRecognizer(g=>
            {
                ClearSelection();
                if(requestedView is not {} view)return;
                var delta=g.TranslationInView(this);
                RequestView(view.Pan((double)delta.X/RequestDisplayFactor,(double)delta.Y/RequestDisplayFactor));
                g.SetTranslation(CGPoint.Empty,this);
            }){MaximumNumberOfTouches=1};AddGestureRecognizer(pan);
            var tap=new UITapGestureRecognizer(g=>Inspect(g.LocationInView(this)));
            tap.RequireGestureRecognizerToFail(pan);tap.RequireGestureRecognizerToFail(pinch);AddGestureRecognizer(tap);
        }
        public bool Update(WorldMap? next,WorldActor? player,IReadOnlyList<WorldActor> actors,IReadOnlyList<WorldNpc> creatures,IReadOnlyDictionary<int,int>? values)
        {
            var changed=!ReferenceEquals(map,next);
            var inputsChanged=changed || !ReferenceEquals(own,player) || !ReferenceEquals(players,actors) || !ReferenceEquals(npcs,creatures);
            var amountsChanged=(values?.Count??0)!=lastAmounts.Count;
            if(!amountsChanged && values is not null)foreach(var pair in values)
                if(!lastAmounts.TryGetValue(pair.Key,out var previous) || previous!=pair.Value){amountsChanged=true;break;}
            if(amountsChanged){lastAmounts.Clear();if(values is not null)foreach(var pair in values)lastAmounts.Add(pair.Key,pair.Value);}
            map=next;own=player;players=actors;npcs=creatures;amounts=values;
            if(!inputsChanged && !amountsChanged)return false;
            if(changed)
            {
                ClearSelection();RebuildStaticMap();
                if(overviewVisible)
                {
                    requestedView=null;inspecting=false;followingPlayer=true;
                    VisibilityChanged?.Invoke();
                    ViewChanged?.Invoke();
                }
            }
            markersDirty=true;
            if(overviewVisible){FlushMarkers();UpdateDescription();SetNeedsDisplay();}
            return true;
        }
        private void UpdateDescription()
        {
            AccessibilityLabel=map is null?"Map unavailable":$"{map.Name}, {map.Width} by {map.Height} tiles. "+
                $"{players.Count(a=>a.Id!=own?.Id)} nearby players, {npcs.Count(n=>n.DiedMilliseconds is null && catalog.IsCreature(n.DefinitionId))} creatures, "+
                $"{npcs.Count(n=>n.DiedMilliseconds is null && !catalog.IsCreature(n.DefinitionId))} NPCs, {map.Resources.Count} resource locations."+
                (!HasFrame?"":$" Rendered sprites: {renderedActorCount} players, {renderedNpcCount} NPCs.");
            AccessibilityValue=$"Zoom {(presentedView is {} view?WorldZoom.Magnification(view):1):F2}× · "+(!HasFrame?ArtworkStatus:$"Textured terrain · Camera {(followingPlayer?"centered":"panned")} · Focus {presentedView!.Camera.X:F2}, {presentedView.Camera.Y:F2}");
        }
        public override void LayoutSubviews()
        {base.LayoutSubviews();if(priorSize!=Bounds.Size){priorSize=Bounds.Size;RefreshProjection();RefreshMarkerTargets();SetNeedsDisplay();}}
        // Cache native view geometry once per presented camera/resize, not once
        // per map tile. Aeven has thousands of off-screen restricted tiles.
        private CGPoint Point(double x,double y)=>new(originX+(x-y)*tileHalfWidth,originY+(x+y)*tileHalfHeight);
        private double Scale=>tileHalfWidth/14;
        public override void Draw(CGRect rect)
        {
            using var c=UIGraphics.GetCurrentContext();if(c is null || map is null || !HasFrame)return;
            c.SaveState();c.TranslateCTM((nfloat)originX,(nfloat)originY);
            c.ScaleCTM((nfloat)(tileHalfWidth/14),(nfloat)(tileHalfHeight/7));
            if(restrictedPath is not null)
            {c.AddPath(restrictedPath);c.SetFillColor(UIColor.FromRGBA(35,28,19,85).CGColor);c.FillPath();}
            if(showGrid && map is not null)
                gridPath??=CreateGrid(map.Width,map.Height);
            if(showGrid && gridPath is not null)
            {c.AddPath(gridPath);c.SetStrokeColor(UIColor.FromRGBA(235,235,220,70).CGColor);c.SetLineWidth((nfloat)(.5/Math.Max(.001,Scale)));c.StrokePath();}
            c.RestoreState();
            DrawMarkers(c);
        }
        protected override void Dispose(bool disposing)
        {if(disposing){SetVisible(false);DisposeMarkers();restrictedPath?.Dispose();gridPath?.Dispose();}base.Dispose(disposing);}
    }
}
