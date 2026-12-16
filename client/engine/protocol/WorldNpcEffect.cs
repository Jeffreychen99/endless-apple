namespace Endless.Apple.Protocol;

/// <summary>One original-metadata animation attached to an existing NPC presence.</summary>
public sealed record WorldNpcEffect(int NpcId,int DefinitionId,int EffectId,long StartedMilliseconds,long DurationMilliseconds);

public sealed record WorldNpcEffectNotice(int NpcId,int EffectId)
{
    // Incoming-only raw48/45 has no older global action alias.
    internal const byte DomainAction=251;
    public static IReadOnlyList<WorldNpcEffectNotice> Parse(ReadOnlySpan<byte> packet)
    {
        // Current513dfd..513f52: repeated NPC-short/effect-short, no separators.
        if(packet.Length<6 || packet.Length>2+64*4 || packet[0]!=DomainAction || packet[1]!=220 || (packet.Length-2)%4!=0)
            throw new InvalidDataException("Unsupported NPC effect batch.");
        var result=new List<WorldNpcEffectNotice>((packet.Length-2)/4);
        for(var at=2;at<packet.Length;at+=4)
            result.Add(new(EoWire.Number(packet.Slice(at,2)),EoWire.Number(packet.Slice(at+2,2))));
        return result.AsReadOnly();
    }
}

public sealed partial class RechargedWorldState
{
    private sealed record AttachedNpcEffect(WorldNpcEffect Effect,long Presence);
    private readonly List<AttachedNpcEffect> npcEffects=[];
    private readonly Dictionary<int,long> npcPresences=[];
    private long nextNpcPresence;
    public WorldNpcEffect[] NpcEffects
    {
        get
        {
            if(npcEffects.Count==0)return [];
            PruneNpcEffects(NowMilliseconds);
            return npcEffects.Select(e=>e.Effect).ToArray();
        }
    }
    private void PruneNpcEffects(long now)=>npcEffects.RemoveAll(e=>
        now-e.Effect.StartedMilliseconds>=e.Effect.DurationMilliseconds
        || !npcs.TryGetValue(e.Effect.NpcId,out var npc) || npc.DefinitionId!=e.Effect.DefinitionId
        || npcPresences.GetValueOrDefault(e.Effect.NpcId)!=e.Presence);
    private bool RemoveNpc(int id)
    {
        npcPresences.Remove(id);
        var resolved=ResolveMissingNpc(id);
        return npcs.Remove(id) || resolved;
    }
    private bool ApplyNpcEffects(ReadOnlySpan<byte> packet)
    {
        IReadOnlyList<WorldNpcEffectNotice> notices;
        try{notices=WorldNpcEffectNotice.Parse(packet);}
        catch(InvalidDataException){WorldEffectIssue="An unsupported visual effect was skipped.";return true;}
        if(TransitionPending || Player is null)return true;
        var now=NowMilliseconds;PruneNpcEffects(now);
        for(var index=0;index<notices.Count;index++)
        {
            var notice=notices[index];
            // Current6383a0: ignore absent NPCs/metadata and effects below1;
            // admit at most two animations on this existing NPC.
            if(notice.EffectId<1 || !npcs.TryGetValue(notice.NpcId,out var npc)
                || !npcPresences.TryGetValue(notice.NpcId,out var presence)
                || WorldEffectDuration?.Invoke(notice.EffectId) is not long duration || duration is <=0 or >6_400_000
                || npcEffects.Count(e=>e.Effect.NpcId==notice.NpcId)>=2 || npcEffects.Count>=64)continue;
            npcEffects.Add(new(new(npc.Id,npc.DefinitionId,notice.EffectId,now,duration),presence));
            // Only the first wire record may sound, even when that record is skipped.
            if(index==0 && CutsceneEffectSound?.Invoke(notice.EffectId) is int sound)
                QueueWorldEffectSound(sound,npc.X,npc.Y);
        }
        WorldEffectIssue=null;return true;
    }
}
