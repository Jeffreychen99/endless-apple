namespace Endless.Apple.Playtest;

/// <summary>Session-only confirmed occupancy exclusions; never treats a timeout as obstruction evidence.</summary>
public sealed class HuntNavigationMemory
{
    private readonly Dictionary<(int,int,int,int),long> blocked=new();
    public void Clear()=>blocked.Clear();
    public void Block(int fx,int fy,int x,int y,long now,int durationMs=3000)
    {
        if(blocked.Count>=256 && !blocked.ContainsKey((fx,fy,x,y)))
            blocked.Remove(blocked.MinBy(k=>k.Value).Key);
        blocked[(fx,fy,x,y)]=Math.Max(blocked.GetValueOrDefault((fx,fy,x,y)),now+durationMs);
    }
    public bool IsBlocked(int fx,int fy,int x,int y,long now)
    {
        if(!blocked.TryGetValue((fx,fy,x,y),out var until))return false;
        if(now<until)return true;
        blocked.Remove((fx,fy,x,y));return false;
    }
    public static bool KeepPreferred(int preferredSteps,int bestSteps)=>
        preferredSteps-bestSteps<3 || bestSteps>preferredSteps*.75;
}
