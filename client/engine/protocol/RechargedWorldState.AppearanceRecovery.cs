namespace Endless.Apple.Protocol;

// Session-owned missing identities, bounded recovery requests and unresolved warnings.
// Draining a request does not resolve the identity; only server evidence does.
public sealed partial class RechargedWorldState
{
    public WorldEntityCoverage? NpcVisibilityCoverage {get;private set;}
    private const int AppearanceRecoveryCapacity=1024;
    private const int NpcAppearanceRetryMilliseconds=1000;
    private int[] missingPlayers = [];
    private int[] missingNpcs = [];
    public int SceneNpcRecoveryRequests {get;private set;}
    public int? LastMissingNpcId {get;private set;}
    private readonly Dictionary<int,long> npcAppearanceRequests=[];
    private readonly HashSet<int> unseenAttackers=[];
    private readonly Dictionary<int,long> npcAppearanceDue=[];
    private const int ExpectedAppearanceGraceMilliseconds=200;
    public bool HasUnseenAttacker=>unseenAttackers.Count>0;
    public string? EntityVisibilityNotice=>unseenAttackers.Count>0?"Unseen attacker—refreshing…"
        :null;
    private bool ResolveMissingNpc(int id)
    {
        unseenAttackers.Remove(id);npcAppearanceDue.Remove(id);
        var removed=npcAppearanceRequests.Remove(id);
        if(removed)missingNpcs=missingNpcs.Where(value=>value!=id).ToArray();
        return removed;
    }
    private void ObserveMissingNpc(int id,bool attackingPlayer=false,bool expectedAppearance=false)
    {
        if(id is <0 or >64008 || npcs.ContainsKey(id))return;
        if(attackingPlayer && (npcAppearanceRequests.ContainsKey(id) || npcAppearanceRequests.Count<AppearanceRecoveryCapacity))unseenAttackers.Add(id);
        if(!expectedAppearance)npcAppearanceDue.Remove(id);
        else if(!npcAppearanceRequests.ContainsKey(id))npcAppearanceDue[id]=NowMilliseconds+ExpectedAppearanceGraceMilliseconds;
        if(npcAppearanceRequests.TryGetValue(id,out var requested) && NowMilliseconds-requested<NpcAppearanceRetryMilliseconds)return;
        if(npcAppearanceRequests.Count>=AppearanceRecoveryCapacity)return;
        npcAppearanceRequests[id]=NowMilliseconds;SceneNpcRecoveryRequests++;LastMissingNpcId=id;
        missingNpcs=missingNpcs.Append(id).Distinct().Take(AppearanceRecoveryCapacity).ToArray();
    }

    public byte[]? TakeAppearanceRequest(RechargedSession session)
    {
        if (missingPlayers.Length + missingNpcs.Length == 0) return null;
        var ready=missingNpcs.Where(id=>!npcAppearanceDue.TryGetValue(id,out var due) || NowMilliseconds>=due).ToArray();
        if(missingPlayers.Length+ready.Length==0)return null;
        var packet = session.RequestAppearances(missingPlayers,ready);
        missingPlayers=[];missingNpcs=missingNpcs.Except(ready).ToArray();
        return packet;
    }

    private void ClearAppearanceRecovery()
    {
        missingPlayers=[];missingNpcs=[];npcAppearanceRequests.Clear();unseenAttackers.Clear();npcAppearanceDue.Clear();NpcVisibilityCoverage=null;
        SceneNpcRecoveryRequests=0;LastMissingNpcId=null;
    }
}
