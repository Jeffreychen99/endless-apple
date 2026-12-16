namespace Endless.Apple.Protocol;
public sealed partial class RechargedWorldState
{
    public string? SkillVitalIssue {get;private set;}
    private bool ApplySkillVitals(ReadOnlySpan<byte> packet)
    {
        try
        {
            var update=WorldSkillVitals.Parse(packet);
            if(update.Kind==0)
            {if(Player is not {} own || TransitionPending)return false;actors[playerId]=own with {Tp=update.Current,MaxTp=update.Maximum};}
            else
            {
                playerStamina=update.Current;playerMaxStamina=update.Maximum;
                // These are connection-owned character values, not an NPC/map
                // effect. The desktop setters do not require a world sprite.
                if(Player is {} own)actors[playerId]=own with {Stamina=update.Current,MaxStamina=update.Maximum};
            }
            SkillVitalIssue=null;
        }
        catch(InvalidDataException){SkillVitalIssue="A skill vital update could not be read.";}
        return true;
    }
}
