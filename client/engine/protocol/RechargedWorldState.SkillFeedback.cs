namespace Endless.Apple.Protocol;

/// <summary>Read-only skill feedback. Eligibility and dispatch remain in the skill owner.</summary>
public sealed partial class RechargedWorldState
{
    public int SkillCooldownRemaining(int id)=>(SkillCooldownRemainingMilliseconds(id)+999)/1000;
    public int SkillCooldownRemainingMilliseconds(int id)
    {
        var now=NowMilliseconds;
        var remaining=Skills?.Entries.FirstOrDefault(s=>s.Id==id) is {} skill?Skills.RemainingMilliseconds(skill,now):0;
        return SkillDefinition(id)?.Mode==WorldSkillUseMode.Dash
            ?Math.Max(remaining,(int)Math.Max(0,nextDashAt-now)):remaining;
    }
    public string? SkillUnavailableReason(int id)
    {
        if(CanUseSkill(id))return null;
        if(HumanVerificationRequired)return "Verification required.";
        if(!Entered || TransitionPending)return "Waiting for the world…";
        if(CutsceneInputLocked)return "Wait for the scene to finish.";
        if(SkillDefinition(id) is not {} definition)return "This skill cannot be cast here.";
        if(Player is not {Hp:>0,Downed:false})return "Cannot cast right now.";
        if(definition.RequiresFrontTrap && !Player.Sitting)return "Sit down to disarm a trap.";
        if(definition.RequiresFrontTrap && !HasFacingTrap(Player))return "There is no trap in front of you.";
        if(!definition.RequiresFrontTrap && Player.Sitting)return "Stand up before casting.";
        if(definition.Mode==WorldSkillUseMode.Instrument && EquippedInstrument?.Invoke(Player) is null)return "Equip an instrument to play.";
        if(definition.Mode==WorldSkillUseMode.Fishing && FishingRodEquipped?.Invoke(Player)!=true)return "Equip a fishing rod.";
        if(definition.Mode==WorldSkillUseMode.Fishing && FishingTile?.Invoke(Player.X,Player.Y)!=true)return "Stand at a fishing spot.";
        if(Skills is null)return "Skills unavailable. Open Skills to refresh.";
        if(!Skills.Entries.Any(s=>s.Id==id))return "This skill is not learned.";
        if(SkillResourceRestriction(id) is {} resource)return resource;
        if(SkillCooldownRemaining(id) is >0 and var remaining)return $"Cooldown {remaining}s";
        if(SkillsPending)return "Updating skills…";
        if(PendingSkillUse is not null)return "Another spell is in progress.";
        if(MovementRecoveryPending || DashOutcome==WorldActionOutcome.Uncertain)return "Checking position before casting.";
        if(MovePending)return "Finish moving before casting.";
        if(definition.Mode==WorldSkillUseMode.Party && !PartyReady)return "Party required.";
        if(definition.Mode==WorldSkillUseMode.Dash && DashClearDistance(id)==0)return "No clear space to dash.";
        if(!SkillGroupEligible(definition))return "No eligible spell targets.";
        return "Finish the current action before casting.";
    }
}
