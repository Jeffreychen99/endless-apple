namespace Endless.Apple.Protocol;

/// <summary>Current45980c/4596a8: horizontal displacement, sampled every100ms.</summary>
public sealed record SceneScreenShake(int Intensity,int Ticks,long StartedMilliseconds)
{
    public int Offset(long now)
    {
        if(now<StartedMilliseconds)return 0;
        var tick=(now-StartedMilliseconds)/100;
        if(tick==0 || tick>=Math.Clamp(Ticks,5,50))return 0;
        var amplitude=Math.Clamp(Intensity,1,4) switch {1=>2,2=>5,3=>10,_=>20};
        // A stable mobile sequence replaces the original process-global RNG. It
        // must not change with render frequency, walking or repeated snapshots.
        var sample=unchecked((uint)StartedMilliseconds+(uint)tick*0x9e3779b9u);
        sample^=sample>>16;sample*=0x7feb352du;sample^=sample>>15;
        var magnitude=(int)((sample>>1)%(uint)amplitude);
        return (sample&1)==0?magnitude:-magnitude;
    }
}
