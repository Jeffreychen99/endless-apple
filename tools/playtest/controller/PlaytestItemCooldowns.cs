using Endless.Apple.World;

namespace Endless.Apple.Playtest;

/// <summary>Official EIF group71 and duration72(short,100ms). Confirmation starts
/// a conservative local gate; it never confirms or retries an item mutation.</summary>
public sealed class PlaytestItemCooldowns
{
    private readonly Dictionary<int,long> readyAt=new();
    public long Remaining(ItemAppearance? item,long now)=>item is {UseCooldownGroup:>0} && readyAt.TryGetValue(item.UseCooldownGroup,out var deadline)?Math.Max(0,deadline-now):0;
    public void Confirmed(ItemAppearance? item,long now)
    {
        if(item is not {UseCooldownGroup:>0,UseCooldownMilliseconds:>0})return;
        readyAt[item.UseCooldownGroup]=Math.Max(readyAt.GetValueOrDefault(item.UseCooldownGroup),now+item.UseCooldownMilliseconds);
    }
}
