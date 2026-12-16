namespace Endless.Apple.Protocol;

public sealed partial class RechargedWorldState
{
    public Func<int,string?>? SkillChant {get;set;}
    public Func<int,int?>? SkillChantPreparation {get;set;}
    public string? SkillChantIssue {get;private set;}
    private bool ApplySkillChant(ReadOnlySpan<byte> packet)
    {
        WorldSkillChant update;
        try{update=WorldSkillChant.Parse(packet);}
        catch(InvalidDataException){SkillChantIssue="An unsupported skill effect was skipped.";return true;}
        SkillChantIssue=null;
        if(TransitionPending || !actors.TryGetValue(update.PlayerId,out var actor) || actor.MaxHp>0 && actor.Hp<=0)return true;
        // Presentation alone: no learned roster, cooldown, cost, target or
        // outgoing casting action is inferred from another player's preparation.
        if(SkillChant?.Invoke(update.SkillId) is {Length:>0} chant && chant.Length<=2048)
            ShowWorldSpeech(actor.Id,chant,SkillChantPreparation?.Invoke(update.SkillId) is {} prep?WorldSpeech.ChantDuration(prep):null,actorTicks:true);
        return true;
    }
}
