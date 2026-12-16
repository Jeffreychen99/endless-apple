namespace Endless.Apple.Protocol;

public sealed record WorldLevelProgress(int Level, long Total, long LevelStart, long NextLevel)
{
    private const int MaxLevel=900;
    private static readonly long[] Thresholds=CreateThresholds();

    public long Remaining => Math.Max(0,NextLevel-Total);
    public double Fraction => Math.Clamp((double)(Total-LevelStart)/(NextLevel-LevelStart),0,1);

    public static long Threshold(int level)
    {
        if((uint)level>=Thresholds.Length)throw new ArgumentOutOfRangeException(nameof(level));
        return Thresholds[level];
    }

    private static long[] CreateThresholds()
    {
        var thresholds=new long[MaxLevel+2];
        for(var level=0;level<thresholds.Length;level++)thresholds[level]=ComputeThreshold(level);
        return thresholds;
    }

    // Official 0.4.58 0x4ed568: truncate (level * 1.1)^3 * 100,
    // then add the two high-level ramps. EXP is an absolute 64-bit total.
    private static long ComputeThreshold(int level)
    {
        var scaled=level*1.1;
        var total=(long)(scaled*scaled*scaled*100);
        for(var i=0;i<10;i++)total+=Math.Max(0,level-(80+i*30))*800000L;
        for(var i=0;i<4;i++)total+=Math.Max(0,level-(150+i*30))*7000000L;
        return total;
    }
    public static WorldLevelProgress FromTotal(long total)
    {
        if(total<0)throw new ArgumentOutOfRangeException(nameof(total));
        var index=Array.BinarySearch(Thresholds,total);
        var level=Math.Min(MaxLevel,index>=0?index:~index-1);
        return new(level,total,Thresholds[level],Thresholds[level+1]);
    }
}
