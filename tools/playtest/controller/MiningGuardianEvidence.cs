using Endless.Apple.Protocol;

namespace Endless.Apple.Playtest;

/// <summary>Bounded observations of server-reported attacks on this actor; no inferred aggro range.</summary>
public sealed class MiningGuardianEvidence
{
    private readonly Dictionary<int,long> seen=new();
    private readonly Queue<Contact> samples=new();
    private int scene=-1;
    public sealed record Contact(int Definition,int Distance,long? IntervalMs);
    public IReadOnlyList<Contact> Samples=>samples.ToArray();
    public void Observe(int revision,WorldActor player,IEnumerable<WorldNpc> creatures,Func<int,bool> aggressive)
    {
        if(scene!=revision){seen.Clear();samples.Clear();scene=revision;}
        foreach(var npc in creatures)
        {
            if(npc.DiedMilliseconds is not null || !aggressive(npc.DefinitionId) || npc.AttackTargetKind!=1
                || npc.AttackTargetId!=player.Id || npc.AttackObservedMilliseconds is not {} at)continue;
            if(seen.TryGetValue(npc.Id,out var prior) && at<=prior)continue;
            if(seen.Count>=128 && !seen.ContainsKey(npc.Id))continue;
            long? interval=seen.ContainsKey(npc.Id)?at-prior:null;
            seen[npc.Id]=at;
            samples.Enqueue(new(npc.DefinitionId,Math.Abs(npc.X-player.X)+Math.Abs(npc.Y-player.Y),interval));
            while(samples.Count>32)samples.Dequeue();
        }
    }
}
