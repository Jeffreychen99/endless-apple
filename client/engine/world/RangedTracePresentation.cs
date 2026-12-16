using Endless.Apple.Protocol;
namespace Endless.Apple.World;

public static class RangedTracePresentation
{
    public static WorldRangedTrace? Attack(WorldActor actor,ItemCatalog items,long now)
        =>!actor.Dead && items.Find(actor.Equipment.ElementAtOrDefault(3)) is {Subtype:3} item
            ?new(actor.X,actor.Y,actor.Direction,item.ProjectileRange,Math.Clamp(actor.BeamStyle,0,2),now):null;
    public static IEnumerable<(int X,int Y)> Tiles(WorldMap map,WorldRangedTrace trace,IReadOnlySet<(int X,int Y)>? openDoors=null)
    {
        var x=trace.X;var y=trace.Y;
        if(trace.Direction is <0 or >3 || trace.Range is <0 or >252)yield break;
        // Current46c958 adds a segment before testing its exit, range+1 cells.
        for(var i=0;i<=trace.Range;i++)
        {
            var nx=x+(trace.Direction==1?-1:trace.Direction==3?1:0);
            var ny=y+(trace.Direction==2?-1:trace.Direction==0?1:0);
            if(nx<0 || ny<0 || nx>=map.Width || ny>=map.Height)yield break;
            yield return(nx,ny);
            if(Blocks(map,x,y,nx,ny,trace.Direction,openDoors))yield break;
            x=nx;y=ny;
        }
    }
    private static bool Blocks(WorldMap map,int x,int y,int nx,int ny,int direction,IReadOnlySet<(int X,int Y)>? open)
    {
        // Current4676b8: projectile collision differs from walking collision.
        var source=map.TileTypes.GetValueOrDefault((x,y));var target=map.TileTypes.GetValueOrDefault((nx,ny));
        if(source==3 && direction==3 || source==2 && direction==0)return true;
        if(map.PortalAt(nx,ny) is {} door)return door.Type>0 && !door.StartsOpen && open?.Contains((nx,ny))!=true;
        if(WorldTileRules.Solid(target))return target switch {4 or 5 or 6 or 8=>false,3=>direction==1,2=>direction==2,_=>true};
        return WorldTileRules.Interactive(target) && target!=48;
    }
    // Current41052d/4b4e30, original gfx003/13, with cyan as its color key.
    public static CharacterLayer Layer(WorldRangedTrace trace)=>new(3,13,0,0,false,100+33*Math.Clamp(trace.Style,0,2),155+19*trace.Direction,32,18,240);
}
