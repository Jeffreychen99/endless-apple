using CoreGraphics;
using Endless.Apple.World;
using Foundation;
using UIKit;

namespace Endless.Apple.iOS;

internal sealed partial class MapOverviewView
{
    private sealed record MapMarker(string Key,int X,int Y,string Name,string Detail,UIColor Color,
        bool Hollow=false,bool Self=false,int Destination=0,int DesktopFrame=-1);
    private readonly UIView inspection=new(){Hidden=true,ClipsToBounds=true,AccessibilityIdentifier="map-inspection"};
    private UIImage? inspectionWood,inspectionControl;
    private readonly UIImageView inspectionBackground=new(){UserInteractionEnabled=false};
    private readonly UILabel inspectionTitle=Label(16.5f);
    private readonly UIScrollView inspectionScroll=new(){AccessibilityIdentifier="map-inspection-list"};
    private readonly UIButton inspectionClose=new HudButton(){AccessibilityIdentifier="map-inspection-close",AccessibilityLabel="Close map details"};
    private readonly List<UIView> inspectionRows=[];
    private readonly Dictionary<int,string?> destinationNames=[];
    private string assetRoot="";
    private readonly List<(string Key,string Name,string Detail,int Destination)> inspectionContent=[];

    private void ConfigureInspection(UIImage buttonArt,string root)
    {
        assetRoot=root;WoodPanelStyle.Apply(inspection);
        inspectionWood=new DesktopLoginArt(root).CleanPanel();inspectionBackground.Image=inspectionWood;
        inspection.AddSubview(inspectionBackground);
        inspectionScroll.BackgroundColor=UIColor.FromRGB(49,38,22);
        inspectionClose.SetTitle("Close",UIControlState.Normal);inspectionClose.TitleLabel!.Font=EoTypography.Body(13.75f);
        inspectionClose.SetTitleColor(UIColor.FromRGB(245,226,177),UIControlState.Normal);
        inspectionControl=new DesktopHudArt(root).ControlButton();
        inspectionClose.SetBackgroundImage(inspectionControl,UIControlState.Normal);
        inspectionClose.TouchUpInside+=(_,_)=>canvas.ClearSelection();
        inspection.AddSubviews(inspectionTitle,inspectionScroll,inspectionClose);AddSubview(inspection);
        canvas.SelectionChanged+=ShowInspection;
    }
#if DEBUG
    internal void PreviewInspection(UIImage? panelArt=null,UIImage? controlArt=null)
    {
        if(panelArt is not null)inspectionBackground.Image=panelArt;
        if(controlArt is not null)inspectionClose.SetBackgroundImage(controlArt,UIControlState.Normal);
        title.Hidden=legend.Hidden=hint.Hidden=canvas.Hidden=true;
        ShowInspection([
            new MapMarker("preview-player",12,18,"Traveler","Player marker",UIColor.FromRGB(24,180,0)),
            new MapMarker("preview-exit",14,19,"Village gate","Nearby exit",UIColor.FromRGB(0,139,246))]);
    }
#endif
    private string? DestinationName(int id)
    {
        if(destinationNames.TryGetValue(id,out var name))return name;
        if(ClientAssets.For(assetRoot).MapName(id) is {} published)return destinationNames[id]=published;
        try
        {
            var path=Path.Combine(assetRoot,"data","maps",$"{id:D5}.emf");
            name=File.Exists(path)?WorldMapCache.LoadBundled(assetRoot,id).Name:null;
        }
        catch(Exception error) when(error is IOException or InvalidDataException or UnauthorizedAccessException){name=null;}
        destinationNames[id]=name;return name;
    }
    private void ShowInspection(IReadOnlyList<MapMarker> selected)
    {
        if(selected.Count==0)
        {
            inspection.Hidden=true;
            inspectionContent.Clear();
            return;
        }
        var contentChanged=selected.Count!=inspectionContent.Count;
        var selectionChanged=contentChanged;
        for(var i=0;i<selected.Count;i++)
        {
            var marker=selected[i];
            if(i>=inspectionContent.Count){contentChanged=selectionChanged=true;continue;}
            var previous=inspectionContent[i];
            selectionChanged|=previous.Key!=marker.Key;
            contentChanged|=previous!=(marker.Key,marker.Name,marker.Detail,marker.Destination);
        }
        if(contentChanged)
        {
            if(selectionChanged)inspectionScroll.ContentOffset=CGPoint.Empty;
            inspectionContent.Clear();
            foreach(var row in inspectionRows){row.RemoveFromSuperview();row.Dispose();}inspectionRows.Clear();
            foreach(var marker in selected)
            {
                var name=marker.Destination>0
                    ?$"Exit to {(DestinationName(marker.Destination) is {Length:>0} destination?destination:$"Map {marker.Destination}")}"
                    :marker.Name;
                inspectionContent.Add((marker.Key,marker.Name,marker.Detail,marker.Destination));
                var row=new UIView(){IsAccessibilityElement=true,AccessibilityIdentifier="map-detail-"+marker.Key,AccessibilityLabel=name+". "+marker.Detail};
                var swatch=new UIView(){BackgroundColor=marker.Color,Frame=new CGRect(0,10,3,30),UserInteractionEnabled=false};
                var label=Label(13.75f);label.Text=name;label.IsAccessibilityElement=false;label.AdjustsFontSizeToFitWidth=true;label.MinimumScaleFactor=.8f;label.Tag=1;
                var detail=Label(11);detail.Text=marker.Detail;detail.IsAccessibilityElement=false;detail.Lines=2;detail.Tag=2;
                row.AddSubviews(swatch,label,detail);inspectionScroll.AddSubview(row);inspectionRows.Add(row);
            }
        }
        inspectionTitle.Text=selected.Count==1?"Map details":$"{selected.Count} nearby markers";
        inspection.Hidden=false;BringSubviewToFront(inspection);SetNeedsLayout();
    }
    private void LayoutInspection()
    {
        if(inspection.Hidden)return;
        var height=Math.Min(72+inspectionRows.Count*54,Math.Min(170,Math.Max(116,(double)Bounds.Height-130)));
        var y=(double)Bounds.Height-height-30;
        if(canvas.SelectionY is {} selectedY && selectedY>=y-12 && 110+height<=Bounds.Height-28)y=110;
        inspection.Frame=new CGRect(10,y,Bounds.Width-20,height);
        var width=inspection.Bounds.Width;const int inset=WoodPanelStyle.ContentInset;
        inspectionBackground.Frame=inspection.Bounds;
        inspectionTitle.Frame=new CGRect(inset,inset,width-86,32);inspectionClose.Frame=new CGRect(width-62,inset,50,44);
        inspectionScroll.Frame=new CGRect(inset,60,width-2*inset,height-72);
        for(var i=0;i<inspectionRows.Count;i++)
        {
            var row=inspectionRows[i];row.Frame=new CGRect(0,i*54,width-2*inset,52);
            row.ViewWithTag(1)!.Frame=new CGRect(10,0,width-2*inset-14,22);row.ViewWithTag(2)!.Frame=new CGRect(10,22,width-2*inset-14,30);
        }
        inspectionScroll.ContentSize=new CGSize(width-2*inset,inspectionRows.Count*54);
    }

    private sealed partial class MapCanvas
    {
        // Accessibility proxies must never intercept ordinary touches: their
        // padded rectangles overlap, while the canvas resolves the actual tile.
        private sealed class MarkerTargetButton(Action activate):UIButton
        {
            private string? markerName,markerDetail;
            internal void UpdateLabel(MapMarker marker)
            {
                if(markerName==marker.Name && markerDetail==marker.Detail)return;
                markerName=marker.Name;
                markerDetail=marker.Detail;
                AccessibilityLabel=marker.Name+". "+marker.Detail;
            }
            public override UIView? HitTest(CGPoint point,UIEvent? uievent)=>null;
            public override bool AccessibilityActivate(){activate();return true;}
        }
        private static readonly UIColor orange=UIColor.FromRGB(255,139,41),cream=UIColor.FromRGB(255,241,194),green=UIColor.FromRGB(24,180,0),
            red=UIColor.FromRGB(255,65,49),purple=UIColor.FromRGB(164,0,189),blue=UIColor.FromRGB(0,139,246),
            cyan=UIColor.FromRGB(65,225,225),wood=UIColor.FromRGB(199,143,75);
        private MapMarker[] markers=[],staticMarkers=[];
        private readonly Dictionary<int,UIImage> markerArt=[];
        private string[] selectedKeys=[];
        private readonly Dictionary<string,MarkerTargetButton> markerTargets=[];
        private readonly List<MapMarker> visibleMarkers=[];
        private readonly HashSet<string> visibleMarkerKeys=[];
        private readonly List<string> removedMarkerKeys=[];
        public double? SelectionY=>selectedKeys.Length==0?null:markers.Where(m=>selectedKeys.Contains(m.Key)).Select(m=>(double)Point(m.X+.5,m.Y+.5).Y).DefaultIfEmpty().Average();
        public event Action<IReadOnlyList<MapMarker>>? SelectionChanged;
        private void LoadMarkerArt(string root)
        {
#if MACCATALYST
            // Current gfx003/9, first row: original isometric map diamonds.
            var sheet=ClientAssets.For(root).Archive("gfx/gfx003.egf").Bitmap(9);
            foreach(var (frame,column) in new[]{(4,5),(5,7),(6,10),(7,8),(8,4)})
            {
                var pixels=new byte[27*14*4];
                for(var y=0;y<14;y++)
                    Buffer.BlockCopy(sheet.Rgba,(y*sheet.Width+column*28)*4,pixels,y*27*4,27*4);
                for(var i=0;i<pixels.Length;i+=4)
                    if(pixels[i]==0 && pixels[i+1]==0 && pixels[i+2]==0)pixels[i+3]=0;
                using var data=NSData.FromArray(WorldRenderer.Png(new Raster(27,14,pixels)));
                markerArt[frame]=UIImage.LoadFromData(data)!;
            }
#else
            // MonoGame MiniMapRenderer: classic gfx002/45 has nine 27×14 cells.
            // 4/5/6/8 are player/creature/self/NPC portraits; 7 is the blue !.
            // The current client's graphic 45 is unrelated button artwork.
            var source=ClientAssets.For(root).Archive("classic/gfx002.egf").Bitmap(45);
            var width=source.Width/9;
            foreach(var frame in new[]{4,5,6,7,8})
            {
                var pixels=new byte[width*source.Height*4];
                for(var y=0;y<source.Height;y++)
                    Buffer.BlockCopy(source.Rgba,(y*source.Width+frame*width)*4,pixels,y*width*4,width*4);
                using var data=NSData.FromArray(WorldRenderer.Png(new Raster(width,source.Height,pixels)));
                using var raw=UIImage.LoadFromData(data)!;
                using var format=new UIGraphicsImageRendererFormat(){Opaque=false,Scale=2};
                using var renderer=new UIGraphicsImageRenderer(new CGSize(28,14),format);
                markerArt[frame]=renderer.CreateImage(ctx=>
                {
                    var c=ctx.CGContext;
                    c.SetFillColor((frame switch{4=>green,5=>red,6=>orange,7=>blue,_=>purple}).CGColor);
                    c.BeginPath();c.MoveTo(14,0);c.AddLineToPoint(28,7);c.AddLineToPoint(14,14);c.AddLineToPoint(0,7);c.ClosePath();c.FillPath();
                    c.InterpolationQuality=CGInterpolationQuality.None;raw.Draw(new CGRect(.5,0,27,14));
                });
            }
#endif
        }
        public void ClearSelection()
        {if(selectedKeys.Length==0)return;selectedKeys=[];SelectionChanged?.Invoke([]);SetNeedsDisplay();}
        private void FlushMarkers(){if(markersDirty){markersDirty=false;RebuildMarkers();}}
        private void RebuildStaticMap()
        {
            var next=new List<MapMarker>();
            restrictedPath?.Dispose();gridPath?.Dispose();restrictedPath=gridPath=null;
            if(map is not null)
            {
                var occupied=map.Portals.Select(p=>(p.X,p.Y)).Concat(map.Resources.Select(r=>(r.X,r.Y))).ToHashSet();
                foreach(var tile in map.TileTypes.Where(t=>WorldTileRules.Interactive(t.Value) && !occupied.Contains(t.Key)))
                {
                    var (name,hint)=tile.Value switch
                    {
                        60 or 61=>("Quest device","Close Map and tap nearby. Quest progress may be required."),
                        62=>("Quest exit","Close Map and tap nearby to review leaving the quest."),
                        67 when map.ChestAt(tile.Key.X,tile.Key.Y) is not null=>("Shared chest","Close Map and tap nearby to open. Others can take stored items."),
                        67=>("Chest","Chest interaction details are unavailable."),
                        69=>("Personal locker","Close Map and tap while standing next to it to open."),
                        >=70 and <=77=>("Notice board","Close Map and tap nearby to read its posts."),
                        _=>("Special map object","Its purpose is not identified. No supported action is known.")
                    };
                    next.Add(new($"object-{tile.Key.X}-{tile.Key.Y}",tile.Key.X,tile.Key.Y,name,$"{tile.Key.X}, {tile.Key.Y} · {hint}",blue,DesktopFrame:7));
                }
                for(var i=0;i<map.Portals.Count;i++)
                {
                    var portal=map.Portals[i];var name=portal.IsOrdinaryDoor && portal.DestinationMapId==0?"Door":"Exit";
                    next.Add(new($"exit-{i}",portal.X,portal.Y,name,$"{name} · {portal.X}, {portal.Y}"+
                        (portal.DestinationMapId==0 && name=="Exit"?" · Destination unknown":""),blue,Destination:portal.DestinationMapId,DesktopFrame:7));
                }
                restrictedPath=new CGPath();
                foreach(var tile in map.RestrictedTiles)
                {
                    var x=(tile.X-tile.Y)*14;var y=(tile.X+tile.Y+1)*7;
                    restrictedPath.MoveToPoint(x,y-7);restrictedPath.AddLineToPoint(x+14,y);
                    restrictedPath.AddLineToPoint(x,y+7);restrictedPath.AddLineToPoint(x-14,y);restrictedPath.CloseSubpath();
                }

            }
            staticMarkers=next.ToArray();
        }
        private static CGPath CreateGrid(int width,int height)
        {
            var path=new CGPath();
            for(var x=0;x<=width;x++){path.MoveToPoint(x*14,x*7);path.AddLineToPoint((x-height)*14,(x+height)*7);}
            for(var y=0;y<=height;y++){path.MoveToPoint(-y*14,y*7);path.AddLineToPoint((width-y)*14,(width+y)*7);}
            return path;
        }
        private void RebuildMarkers()
        {
            var next=new List<MapMarker>(staticMarkers);
            if(map is not null)
            {
                foreach(var node in map.Resources)
                {
                    var inspection=WorldResourceInspection.Describe(node,resourceItems,amounts is not null && amounts.TryGetValue(node.Id,out var reported)?reported:null);
                    var name=inspection.Name;
                    var amount=amounts?.GetValueOrDefault(node.Id,-1)??-1;
                    var detail=$"{inspection.Availability} · {node.X}, {node.Y}";
                    next.Add(new($"resource-{node.Id}",node.X,node.Y,name,detail,node.Type is 3 or 4?cyan:wood,Hollow:amount==0));
                }
                foreach(var npc in npcs.Where(n=>n.DiedMilliseconds is null))
                {
                    var creature=catalog.IsCreature(npc.DefinitionId);
                    var role=creature?"Creature":catalog.CanShop(npc.DefinitionId)?"Merchant":catalog.CanTalk(npc.DefinitionId)?"Quest NPC":catalog.CanTransport(npc.DefinitionId)?"Transport NPC":"NPC";
                    next.Add(new($"npc-{npc.Id}",npc.X,npc.Y,catalog.Name(npc.DefinitionId)??(creature?"Unknown creature":"Unknown NPC"),$"{role} · {npc.X}, {npc.Y}",creature?red:purple,DesktopFrame:creature?5:8));
                }
                foreach(var player in players.Where(p=>p.Id!=own?.Id))
                    next.Add(new($"player-{player.Id}",player.X,player.Y,player.Name,$"Player · {player.X}, {player.Y}",green,DesktopFrame:4));
                if(own is {} self)next.Add(new($"player-{self.Id}",self.X,self.Y,self.Name+" (You)",$"Your character · {self.X}, {self.Y}",orange,Self:true,DesktopFrame:6));
            }
            markers=next.ToArray();RefreshMarkerTargets();
            if(selectedKeys.Length>0)
            {
                var selection=selectedKeys.Select(key=>markers.FirstOrDefault(m=>m.Key==key)).OfType<MapMarker>().ToArray();
                selectedKeys=selection.Select(m=>m.Key).ToArray();SelectionChanged?.Invoke(selection);
            }
        }
        private void Inspect(CGPoint point)
        {
            if(map is null || !HasFrame)return;
            double Distance(MapMarker marker,CGPoint from){var p=Point(marker.X+.5,marker.Y+.5);return Math.Pow((double)(p.X-from.X),2)+Math.Pow((double)(p.Y-from.Y),2);}
            bool InsideTile(MapMarker marker)
            {
                var p=Point(marker.X+.5,marker.Y+.5);
                return Math.Abs((double)(point.X-p.X))/(14*Scale)+Math.Abs((double)(point.Y-p.Y))/(7*Scale)<=1;
            }
            var hits=markers.Where(m=>InsideTile(m) || Distance(m,point)<=22*22).OrderByDescending(InsideTile)
                .ThenBy(m=>Distance(m,point)).ThenBy(m=>m.Key,StringComparer.Ordinal).ToArray();
            if(hits.Length==0){ClearSelection();return;}
            var nearest=Point(hits[0].X+.5,hits[0].Y+.5);
            var selected=hits.Where(m=>Distance(m,nearest)<=12*12).ToArray();
            selectedKeys=selected.Select(m=>m.Key).ToArray();SelectionChanged?.Invoke(selected);SetNeedsDisplay();
        }
        private CGRect MarkerTarget(MapMarker marker)
        {
            var p=Point(marker.X+.5,marker.Y+.5);
            var halfWidth=Math.Max(22,14*Scale);var halfHeight=Math.Max(22,7*Scale);
            return new CGRect(p.X-halfWidth,p.Y-halfHeight,halfWidth*2,halfHeight*2);
        }
        private void RefreshMarkerTargets()
        {
            visibleMarkers.Clear();
            visibleMarkerKeys.Clear();
            removedMarkerKeys.Clear();
            if(overviewVisible && map is not null && HasFrame)
                foreach(var marker in markers)
                    if(MarkerTarget(marker).IntersectsWith(canvasBounds))
                    {
                        visibleMarkers.Add(marker);
                        visibleMarkerKeys.Add(marker.Key);
                    }
            foreach(var key in markerTargets.Keys)
                if(!visibleMarkerKeys.Contains(key))removedMarkerKeys.Add(key);
            foreach(var key in removedMarkerKeys)
            {
                var target=markerTargets[key];
                target.RemoveFromSuperview();
                target.Dispose();
                markerTargets.Remove(key);
            }
            foreach(var marker in visibleMarkers)
            {
                if(!markerTargets.TryGetValue(marker.Key,out var target))
                {
                    var key=marker.Key;
                    target=new MarkerTargetButton(()=>{if(markers.FirstOrDefault(m=>m.Key==key) is {} current)Inspect(Point(current.X+.5,current.Y+.5));})
                        {BackgroundColor=UIColor.Clear,AccessibilityIdentifier="map-marker-"+key,AccessibilityHint="Show map details"};
                    markerTargets[key]=target;AddSubview(target);
                }
                var frame=MarkerTarget(marker);if(target.Frame!=frame)target.Frame=frame;
                target.UpdateLabel(marker);
            }
        }
        private void DrawMarkers(CGContext context)
        {
            foreach(var marker in markers)
            {
                var p=Point(marker.X+.5,marker.Y+.5);
                var halfWidth=(nfloat)(14*Scale);var halfHeight=(nfloat)(7*Scale);
                if(!new CGRect(p.X-halfWidth-2,p.Y-halfHeight-2,halfWidth*2+4,halfHeight*2+4).IntersectsWith(canvasBounds))continue;
                void TilePath()
                {
                    context.BeginPath();context.MoveTo(p.X,p.Y-halfHeight);context.AddLineToPoint(p.X+halfWidth,p.Y);
                    context.AddLineToPoint(p.X,p.Y+halfHeight);context.AddLineToPoint(p.X-halfWidth,p.Y);context.ClosePath();
                }
                // The backing + original sprite are composed once at load time.
                // A single translucent blit avoids a temporary layer per marker.
                if(showIcons && markerArt.TryGetValue(marker.DesktopFrame,out var art))
                {
                    context.InterpolationQuality=CGInterpolationQuality.None;
                    var width=halfWidth*2;var height=halfHeight*2;
                    art.Draw(new CGRect(p.X-width/2,p.Y-height/2,width,height),CGBlendMode.Normal,.5f);
                }
                else
                {
                    context.SaveState();context.SetAlpha(.5f);
                    TilePath();context.SetFillColor(marker.Color.CGColor);context.SetStrokeColor(marker.Color.CGColor);context.SetLineWidth(1.25f);
                    context.DrawPath(marker.Hollow?CGPathDrawingMode.Stroke:CGPathDrawingMode.Fill);context.RestoreState();
                }
                if(marker.Self || selectedKeys.Contains(marker.Key))
                {
                    TilePath();context.SetStrokeColor(cream.CGColor);context.SetLineWidth(1.25f);context.StrokePath();
                }
            }
        }
        private void DisposeMarkers()
        {
            foreach(var target in markerTargets.Values)target.Dispose();markerTargets.Clear();
            foreach(var image in markerArt.Values)image.Dispose();markerArt.Clear();
        }
    }
}
