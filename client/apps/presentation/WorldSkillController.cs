using Endless.Apple.Protocol;
using Endless.Apple.World;
namespace Endless.Apple.iOS;

/// <summary>One HUD/session's spell metadata, eligibility and target dispatch.</summary>
internal sealed class WorldSkillController
{
    private readonly RechargedWorldState state;
    private readonly ClassCatalog classes;
    private readonly Func<int?> playerLevel;
    internal WorldSkillController(RechargedWorldState state,GameHudView hud,NpcCatalog npcCatalog,ItemCatalog items,ClassCatalog classes,
        Func<WorldMap> map,Func<int?> playerLevel,Action clearInteraction)
    {
        this.state=state;
        this.classes=classes;
        this.playerLevel=playerLevel;
#if MACCATALYST
        state.EquippedInstrument=actor=>items.Find(actor.Equipment.ElementAtOrDefault(3))?.Instrument ??
            items.Find(actor.Equipment.ElementAtOrDefault(4))?.Instrument;
        hud.BindCombatSlots(state);
#endif
        state.SkillUseDefinition=hud.SkillDefinition;state.SkillChant=hud.SkillChant;state.SkillChantPreparation=hud.SkillChantPreparation;
        state.CanTeachSkill=npcCatalog.CanTeachSkill;state.SkillEligibility=Requirement;
        hud.SkillResourceRestriction=state.SkillResourceRestriction;
        hud.SkillUnavailableReason=state.SkillUnavailableReason;hud.SkillCooldownRemainingMilliseconds=state.SkillCooldownRemainingMilliseconds;
        state.CanTargetSkillNpc=npcCatalog.IsCreature;state.NpcDiscoveredWeakness=npcCatalog.HasDiscoveredWeakness;
        hud.ChooseNpcSkillTargets=state.NpcSkillTargets;hud.CanUseNpcSkill=state.CanUseNpcSkill;
        hud.NpcSkillRequested+=(id,target)=>
        {
            hud.StopControls();
            if(hud.SkillDefinition(id)?.Mode==WorldSkillUseMode.NpcInspect)
            {
                var result=state.InspectNpcSkill(id,target);
                hud.UpdateWorldMessage(result is null?"Creature or skill changed. Choose again.":$"{result.Name}: {(result.WeaknessFound?"weakness discovered!":"no weakness found")}");return;
            }
            if(!state.RequestSkill(id,npc:target))hud.UpdateWorldMessage("Creature or skill changed. Choose again.");
        };
        hud.ChoosePlayerSkillTargets=state.PlayerSkillTargets;hud.CanUsePlayerSkill=state.CanUsePlayerSkill;
        state.AttackRestriction=actor=>WorldAttackRules.Restriction(actor,items);
        state.IsPlayerCombatMap=()=>map().PlayerCombatAllowed;
        state.CanTargetSkillTile=(x,y)=>x>=0 && y>=0 && x<map().Width && y<map().Height;hud.ChooseSkillTile=state.ChooseSkillTile;hud.CanUseTileSkill=state.CanUseTileSkill;
        hud.TileSkillRequested+=(id,target)=>
        {
            hud.StopControls();
            if(!state.RequestSkill(id,tile:target))hud.UpdateWorldMessage("Spell or target changed. Choose again.");
        };
        hud.PlayerSkillRequested+=(id,target)=>
        {
            hud.StopControls();
            if(!state.RequestSkill(id,target))hud.UpdateWorldMessage("Player or skill changed. Choose again.");
        };
        Func<int,bool> canUseSkill=state.CanUseSkill;
        void RefreshSkills()=>hud.UpdateSkills(state.Skills,state.SkillsPending,state.SkillsStatus,canUseSkill,state.SkillUseStatus,state.PreparingSkill,state.CanUsePartySkills);
        hud.SkillCanceled+=()=>
        {
            state.CancelUnsentSkillUse();
            RefreshSkills();
        };
        hud.SkillRequested+=id=>
        {
            if(hud.SkillDefinition(id)?.Mode!=WorldSkillUseMode.Dash)hud.StopControls();
            clearInteraction();
            state.RequestSkill(id);
            RefreshSkills();
        };
        hud.SkillsRequested+=()=>
        {
            state.RequestSkills();
            RefreshSkills();
        };
    }
    internal string? Requirement(WorldSkillOffer offer)
    {
        if(state.InventoryUnsupported)return "Reconnect before changing items.";
        var unmet=WorldSkillRules.Unmet(offer,state.Skills,state.Attributes,playerLevel(),
            state.ConfirmedClassId,classes,state.QuestHistory);
        if(unmet is not null)return unmet;
        return state.SkillTrainerEons is not {} amount?"Eons unavailable.":amount<offer.Cost?"Not enough Eons.":null;
    }
}
