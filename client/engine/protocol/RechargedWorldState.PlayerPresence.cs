namespace Endless.Apple.Protocol;

public sealed partial class RechargedWorldState
{
    private readonly Dictionary<int,long> playerPresences=[];
    private long nextPlayerPresence;
    private bool PlayerPresenceCurrent(int id,string name,int scene,long presence)=>scene==SceneRevision && presence>0
        && playerPresences.GetValueOrDefault(id)==presence && actors.TryGetValue(id,out var actor)
        && string.Equals(actor.Name,name,StringComparison.Ordinal);
}
