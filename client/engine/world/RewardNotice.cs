namespace Endless.Apple.World;

/// <summary>Two independent recent rewards, displayed together without inferring a causal relationship.</summary>
public sealed class RewardNotice
{
    private string? item,experience;
    private long itemAt,experienceAt;
    public const int LifetimeMilliseconds=5000;
    public string Add(string text,bool isExperience,long now)
    {
        if(item is not null && now-itemAt>=LifetimeMilliseconds)item=null;
        if(experience is not null && now-experienceAt>=LifetimeMilliseconds)experience=null;
        if(isExperience){experience=text;experienceAt=now;}else{item=text;itemAt=now;}
        return item is null?experience!:experience is null?item:item+"\n"+experience;
    }
}
