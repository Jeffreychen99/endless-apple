namespace Endless.Apple.Playtest;

/// <summary>HP lost beyond the clamp imposed by a lower observed maximum.</summary>
public static class ObservedHealthLoss
{
    public static int Between(int previousHp,int previousMaxHp,int hp,int maxHp)
    {
        var clamp=maxHp<previousMaxHp?Math.Max(0,previousHp-maxHp):0;
        return Math.Max(0,previousHp-hp-clamp);
    }
}
