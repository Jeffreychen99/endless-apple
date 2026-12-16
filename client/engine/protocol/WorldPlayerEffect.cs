namespace Endless.Apple.Protocol;

/// <summary>One original-metadata animation attached to an existing player.</summary>
public sealed record WorldPlayerEffect(int PlayerId,int EffectId,long StartedMilliseconds,long DurationMilliseconds);

public sealed record WorldPlayerEffectNotice(int PlayerId,int EffectId)
{
    public static IReadOnlyList<WorldPlayerEffectNotice> Parse(ReadOnlySpan<byte> packet)
    {
        // Current529327..529463: raw18/12, repeated player-short/effect-short.
        if(packet.Length<6 || packet.Length>2+64*4 || packet[0]!=21 || packet[1]!=80 || (packet.Length-2)%4!=0)
            throw new InvalidDataException("Unsupported player effect batch.");
        var result=new List<WorldPlayerEffectNotice>((packet.Length-2)/4);
        for(var at=2;at<packet.Length;at+=4)
        {
            var player=EoWire.Number(packet.Slice(at,2));var effect=EoWire.Number(packet.Slice(at+2,2));
            if(player<=0 || effect<=0)throw new InvalidDataException("Invalid player effect identity.");
            result.Add(new(player,effect));
        }
        return result.AsReadOnly();
    }
}

public sealed partial class RechargedWorldState
{
    private sealed record AttachedPlayerEffect(WorldPlayerEffect Effect,long Presence);
    private readonly List<AttachedPlayerEffect> playerEffects=[];
    public Func<int,long?>? WorldEffectDuration {get;set;}
    public WorldPlayerEffect[] PlayerEffects
    {
        get
        {
            if(playerEffects.Count==0)return [];
            PrunePlayerEffects(NowMilliseconds);
            return playerEffects.Select(e=>e.Effect).ToArray();
        }
    }
    private void PrunePlayerEffects(long now)=>playerEffects.RemoveAll(e=>
        now-e.Effect.StartedMilliseconds>=e.Effect.DurationMilliseconds || !actors.ContainsKey(e.Effect.PlayerId)
        || playerPresences.GetValueOrDefault(e.Effect.PlayerId)!=e.Presence);
    private bool OwnPlayerEffectActive
    {get{PrunePlayerEffects(NowMilliseconds);return playerEffects.Any(e=>e.Effect.PlayerId==playerId);}}
    private void AddPlayerEffect(int player,int effect,long now,bool playMetadataSound=true)
    {
        if(!actors.TryGetValue(player,out var actor) || !playerPresences.TryGetValue(player,out var presence)
            || WorldEffectDuration?.Invoke(effect) is not long duration || duration is <=0 or >6_400_000
            || playerEffects.Count(e=>e.Effect.PlayerId==player)>=2 || playerEffects.Count>=64)return;
        playerEffects.Add(new(new(player,effect,now,duration),presence));
        if(playMetadataSound && CutsceneEffectSound?.Invoke(effect) is int sound)QueueWorldEffectSound(sound,actor.X,actor.Y);
    }
    private bool ApplyPlayerEffects(ReadOnlySpan<byte> packet)
    {
        IReadOnlyList<WorldPlayerEffectNotice> notices;
        try{notices=WorldPlayerEffectNotice.Parse(packet);}
        catch(InvalidDataException){WorldEffectIssue="An unsupported visual effect was skipped.";return true;}
        if(TransitionPending || Player is null)return true;
        var now=NowMilliseconds;PrunePlayerEffects(now);
        foreach(var notice in notices)
        {
            // Current5b37a4 admits at most two active effects on a known player;
            // unknown actors/metadata never become queued appearances or effects.
            AddPlayerEffect(notice.PlayerId,notice.EffectId,now);
        }
        WorldEffectIssue=null;return true;
    }
}
