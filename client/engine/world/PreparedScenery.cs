namespace Endless.Apple.World;

/// <summary>Asset-dependent static geometry. Door state, animation frame and camera remain per-frame.</summary>
internal sealed record PreparedResource(int Id,PreparedScenery Active);
internal readonly record struct PreparedScenery(int Layer,MapTile Tile,Raster? Sprite,int Left,int Top,int Width,int Frames,int Target,PreparedResource? Resource=null,bool DoorFrames=false,int WallVariant=0,int WallStyle=0,int WallStrength=0,MapSwitchTile? Switch=null,MapMechanism? Mechanism=null,MapTrap? Trap=null)
{
    private static readonly int[] ArchiveIds=[4,25,5,6,7,8,4,7,9,9,7,10,8,7];
    internal int? StockResourceId {get;init;}
    internal static int WallFrameCount(int width)=>width==64?2:width==96?3:width>=120?4:1;

    internal bool FastDesktopAnimation=>Layer==3 && Sprite?.Width==257;
    internal int AnimationFrame(int mobileFrame,long now,bool desktop)
    {
        if(Frames==1)return 0;
        // Windows45b64c wraps its 100ms timer after twenty ticks.
        var frame=desktop
            ?(int)((ulong)(now/100)%20)/(FastDesktopAnimation?1:5)
            :(int)((uint)mobileFrame%4);
        return Math.Min(frame%4,Frames-1);
    }

    internal static bool SharesDefinitions(WorldMap a,WorldMap b)=>ReferenceEquals(a,b)
        || ReferenceEquals(a.Layers,b.Layers) && ReferenceEquals(a.Resources,b.Resources)
        && ReferenceEquals(a.TileTypes,b.TileTypes) && ReferenceEquals(a.Portals,b.Portals)
        && ReferenceEquals(a.Chests,b.Chests) && ReferenceEquals(a.Signs,b.Signs) && a.SpawnPoint==b.SpawnPoint
        && ReferenceEquals(a.SwitchTiles,b.SwitchTiles) && ReferenceEquals(a.Mechanisms,b.Mechanisms) && ReferenceEquals(a.Traps,b.Traps);

    public static PreparedScenery[] Create(WorldMap map,WorldArtwork artwork)
    {
        var desktop=artwork.DesktopEnvironmentEffects;
        var ordered=WorldRenderPlan.For(map).OrderedScenery(desktop);
        var raised=desktop && map.Layers[3].Count>0?map.Layers[3].Where(tile=>tile.Graphic>0)
            .ToDictionary(tile=>(tile.X,tile.Y),tile=>tile.Height):null;
        var southWalls=desktop && map.Layers[10].Count>0?map.Layers[9].Where(tile=>tile.Graphic>0)
            .Select(tile=>(tile.X,tile.Y)).ToHashSet():null;
        var mechanisms=MapMechanismIndex.For(map.Mechanisms);
        Dictionary<(int X,int Y),MapTrap>? traps=null;
        if(artwork.DesktopEnvironmentEffects && map.Traps.Count>0)
        {
            traps=new(map.Traps.Count);
            foreach(var trap in map.Traps)traps.TryAdd((trap.X,trap.Y),trap);
        }
        var result=new PreparedScenery[ordered.Length];
        for(var i=0;i<ordered.Length;i++)
        {
            var (layer,tile)=ordered[i];
            var row=DesktopSceneOrder.Row(layer,tile.Y);
            var lift=layer>=4 && raised?.TryGetValue((tile.X,row),out var height)==true
                ?height-(layer==8?6:0):0;
            var behindWall=layer==10 && southWalls?.Contains((tile.X,tile.Y+1))==true;
            var prepared=Prepare(map,artwork,layer,tile,lift,behindWall);
            if(map.ResourceAt(tile.X,tile.Y) is {} resource)
            {
                // ERF nodes use one two-frame object sheet (full, depleted).
                // Do not alternate those frames on the ordinary animation clock.
                if(resource.PublicationId>0 && layer==4 && prepared.Frames==2)
                    prepared=prepared with {StockResourceId=resource.Id,Frames=1};
                var graphic=layer switch {1 when resource.ActiveObjectGraphic>0=>resource.ActiveShadowGraphic,
                    2 when resource.ActiveOverlayGraphic>0=>resource.ActiveOverlayGraphic,
                    4 when resource.ActiveObjectGraphic>0=>resource.ActiveObjectGraphic,_=>-1};
                if(graphic>=0)
                {
                    var active=Prepare(map,artwork,layer,tile with {Graphic=graphic},lift,behindWall);
                    if(graphic==0 || active.Sprite is not null)prepared=prepared with {Resource=new(resource.Id,active)};
                }
            }
            if(layer is 4 or 8 or 9 && map.SwitchTiles.TryGetValue((tile.X,tile.Y),out var linked))
                prepared=prepared with {Switch=linked};
            // Official object branch 40f9be uses the raw lever state or dial,
            // with numeric switch-linked scenery taking precedence.
            if(layer is 2 or 4 or 10)prepared=prepared with {Mechanism=mechanisms.At(tile.X,tile.Y)};
            if(layer==4 && tile.Graphic!=0 && traps is not null && traps.TryGetValue((tile.X,tile.Y),out var trap))
                prepared=prepared with {Trap=trap};
            result[i]=prepared;
        }
        return result;
    }
    private static PreparedScenery Prepare(WorldMap map,WorldArtwork artwork,int layer,MapTile tile,int lift,bool behindWall)
    {
        // Keep empty tiles in depth order, including optional live resource art.
        if(tile.Graphic==0)return new(layer,tile,null,0,0,0,1,0);
        var archive=layer==5 && artwork.DesktopEnvironmentEffects?10:ArchiveIds[layer];
        var sprite=artwork.Archive(archive).OptionalBitmap(tile.Graphic);
        if(sprite is null)return new(layer,tile,null,0,0,0,1,0);
        var frames=1;var width=sprite.Width;
        var doorFrames=false;var variant=0;var style=0;var strength=0;
        // All four GFX007 layers use official object-sheet loader618fc0.
        if(layer is 4 or 7 or 10 or 13)
        {
            var sheet=artwork.ObjectSheet(tile.Graphic,sprite);sprite=sheet.Sprite;frames=sheet.Frames;width/=frames;
            style=sheet.StyleOperand/8;strength=sheet.StrengthOperand;
        }
        if(layer==2)
        {
            // Map-stamp loader788bcc uses the same embedded frame/blend header
            // as object sheets, in its own GFX005 archive.
            var sheet=artwork.OverlaySheet(tile.Graphic,sprite);sprite=sheet.Sprite;frames=sheet.Frames;width/=frames;
            style=sheet.StyleOperand/8;strength=sheet.StrengthOperand;
        }
        if(layer is 8 or 9)
        {
            var wall=artwork.Wall(tile.Graphic,sprite);sprite=wall.Sprite;frames=wall.Frames;width/=frames;
            variant=wall.HeaderVariant;style=wall.StyleOperand/8;strength=wall.StrengthOperand;
            doorFrames=wall.DoorFrames || frames==2 && map.PortalAt(tile.X,tile.Y) is not null;
        }
        if(layer==3 && sprite.Width>=128)
        {
            frames=sprite.Width>=256?4:sprite.Width==128?2:1;
            if(frames>1)width=64;
        }
        var left=-width/2;var top=16-sprite.Height;
        if(layer==2){left=-width/2;top=-sprite.Height/2;}
        if(layer==6)
        {
            left=-32;top=-48;width=Math.Min(64,sprite.Width);
            // The upper ground branch always passes the ordinary frame to the
            // ground crop helper, even when the texture is a fast ground strip.
            if(artwork.DesktopEnvironmentEffects && sprite.Width is 256 or 257)frames=4;
        }
        if(layer is 8 or 9)left=layer==9?0:-32;
        if(artwork.DesktopEnvironmentEffects)
        {
            // The foreground uses the ordinary object baseline. Layer 7 is one
            // diamond above it, and layer 10 shifts right behind a south wall.
            if(layer==3)
            {
                // 703214 computes a logical width even for the 257px strip.
                var logicalWidth=sprite.Width/frames;
                left=-30-Math.Max(0,(logicalWidth-63)/2);
                top=-14-tile.Height;
            }
            if(layer==6){left=-30;top=-46;}
            if(layer==8){left=-30;top=17-sprite.Height;}
            if(layer==9){left=2;top=1-sprite.Height;}
            if(layer==12){left=-30;top=-78;}
            top-=lift;
            if(layer==7)top-=32;
            if(layer==10){left+=behindWall?18:-14;top-=26;}
        }
        else if(layer==11){left=-32;top=-80;}
        var spawnMarker=layer==4 && artwork.DesktopEnvironmentEffects && map.SpawnPoint is {} spawn &&
            (tile.X,tile.Y)==(spawn.X,spawn.Y);
        var target=layer==4 && map.IsLocker(tile.X,tile.Y)?WorldPicking.LockerTarget(tile.X,tile.Y)
            :(spawnMarker || layer is 4 or 6 && map.IsObjectTile(tile.X,tile.Y))?WorldPicking.ObjectTarget(tile.X,tile.Y)
            :layer is 8 or 9 && map.PortalAt(tile.X,tile.Y) is not null?WorldPicking.DoorTarget(tile.X,tile.Y):0;
        return new(layer,tile,sprite,left,top,width,frames,target,DoorFrames:doorFrames,WallVariant:variant,WallStyle:style,WallStrength:strength);
    }
}
