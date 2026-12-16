namespace Endless.Apple.World;

/// <summary>Core row traversal and in-tile layers recovered from40e046–412663.</summary>
internal static class DesktopSceneOrder
{
    internal const int AmbientRowKind=4;
    internal static bool Foreground(int layer)=>layer is 11 or 13;
    internal static int Stage(int layer)=>layer is 1 or 2?0:Foreground(layer)?2:1;
    // Native arrays in draw order: raised b79b8, 19c7d4, 1f80ac, drops,
    // 15f744, NPCs/players/effects, 17df8c, both walls, 140efc, e5624.
    internal static int LayerRank(int layer)=>layer switch
    {
        3=>0,6=>1,7=>2,4=>4,5=>8,8=>9,9=>10,10=>11,12=>12,_=>13
    };
    // 411c11 addresses wall9 at array1226b4 + (currentY+1)*2.
    // Its anchor stays on the stored tile; the paint key belongs one row earlier.
    internal static int Row(int layer,int y)=>layer==9?y-1:y;
    internal static int EntityRank(int kind)=>kind switch{-1 or 0=>3,2=>5,1=>6,3=>7,_=>14};
    internal static int Tile(int ax,int ay,int bx,int by)
    {var order=ay.CompareTo(by);return order!=0?order:ax.CompareTo(bx);}
    internal static int CompareScenery((int Layer,MapTile Tile) a,(int Layer,MapTile Tile) b)
    {
        var stage=Stage(a.Layer);var order=stage.CompareTo(Stage(b.Layer));if(order!=0)return order;
        if(stage==0)
        {
            order=(a.Tile.X+a.Tile.Y).CompareTo(b.Tile.X+b.Tile.Y);if(order!=0)return order;
            order=a.Tile.X.CompareTo(b.Tile.X);return order!=0?order:a.Layer.CompareTo(b.Layer);
        }
        if(stage==2){order=a.Layer.CompareTo(b.Layer);if(order!=0)return order;}
        order=Tile(a.Tile.X,Row(a.Layer,a.Tile.Y),b.Tile.X,Row(b.Layer,b.Tile.Y));
        return order!=0?order:LayerRank(a.Layer).CompareTo(LayerRank(b.Layer));
    }
    internal static int CompareEntities(SceneCompositor.SceneEntity a,SceneCompositor.SceneEntity b)
    {
        var order=Tile(a.X,a.Y,b.X,b.Y);if(order!=0)return order;
        order=EntityRank(a.Kind).CompareTo(EntityRank(b.Kind));if(order!=0)return order;
        order=a.Kind.CompareTo(b.Kind);if(order!=0)return order;
        order=a.Order.CompareTo(b.Order);return order!=0?order:a.Sequence.CompareTo(b.Sequence);
    }
    internal static bool Before(SceneCompositor.SceneEntity entity,PreparedScenery scenery)
    {
        var order=Tile(entity.X,entity.Y,scenery.Tile.X,Row(scenery.Layer,scenery.Tile.Y));
        return order<0 || order==0 && EntityRank(entity.Kind)<LayerRank(scenery.Layer);
    }
}
