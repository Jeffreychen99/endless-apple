namespace Endless.Apple.Playtest;

/// <summary>One explicit standing reconciliation after distinct authoritative move refusals.</summary>
public sealed class PlaytestPostureRecovery
{
    private (int Map,int X,int Y)? origin;
    private readonly HashSet<(int X,int Y)> refused=[];
    private bool requested;
    public void Observe(int map,int x,int y)
    {
        if(origin==(map,x,y))return;
        origin=(map,x,y);refused.Clear();requested=false;
    }
    public bool Refused(int map,int x,int y,int nx,int ny)
    {
        Observe(map,x,y);
        if(Math.Abs(nx-x)+Math.Abs(ny-y)!=1)return false;
        refused.Add((nx,ny));
        return refused.Count>=2 && !requested;
    }
    public void Requested()=>requested=true;
}
