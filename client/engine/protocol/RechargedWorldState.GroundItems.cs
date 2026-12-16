namespace Endless.Apple.Protocol;

public sealed partial class RechargedWorldState
{
    private void PruneOutOfRangeGroundItems(int x,int y)
    {
        // Official map-item update 63b181..63b1e8 uses 63cabc's Manhattan
        // radius 12 and retires ordinary items outside it. Quest-local items
        // are map-wide. Use confirmed positions, never camera zoom/prediction.
        // A sent pickup retains its identity until its reply is reconciled.
        foreach(var item in groundItems.Values.Where(item=>!item.IsQuestItem
            && item.Id!=PendingPickup && Math.Abs(item.X-x)+Math.Abs(item.Y-y)>12).ToArray())
            groundItems.Remove(item.Id);
    }
}
