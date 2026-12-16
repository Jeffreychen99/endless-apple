namespace Endless.Apple.Protocol;

public enum WorldSkillUseMode { Dash, Self, Area, Party, Special, PlayerSupport, Coordinate, Npc, NpcInspect, ActorDamage, Instrument, Fishing }

/// <summary>Verified activation route and local preparation duration.</summary>
public sealed record WorldSkillUse(WorldSkillUseMode Mode,int PreparationMilliseconds)
{
    public int DashDistance {get;init;}
    public int CooldownMilliseconds {get;init;}
    public int TpCost {get;init;}
    public int StaminaCost {get;init;}
    public bool RequiresFrontTrap {get;init;}
    public bool RequiresPlayerCombatMap {get;init;}
    public bool Valid=>TpCost>=0 && StaminaCost>=0 && (!RequiresPlayerCombatMap || Mode==WorldSkillUseMode.ActorDamage) && ((Mode==WorldSkillUseMode.Dash && PreparationMilliseconds==0 && DashDistance is >=1 and <=10 && CooldownMilliseconds>0) || (Mode is WorldSkillUseMode.Self or WorldSkillUseMode.Area or WorldSkillUseMode.Party or WorldSkillUseMode.Special or WorldSkillUseMode.Coordinate or WorldSkillUseMode.Npc or WorldSkillUseMode.ActorDamage
        && PreparationMilliseconds is >=0 and <=3276700) || (Mode is WorldSkillUseMode.PlayerSupport or WorldSkillUseMode.NpcInspect or WorldSkillUseMode.Instrument or WorldSkillUseMode.Fishing) && PreparationMilliseconds==0);
}

/// <summary>Explicit consent bound to one player presence in one scene.</summary>
public sealed record WorldPlayerSkillTarget(int PlayerId,string Name,int SceneRevision,long Presence);
public sealed record WorldTileSkillTarget(int X,int Y,int SceneRevision);

/// <summary>Explicit consent bound to one NPC presence and definition in one scene.</summary>
public sealed record WorldNpcSkillTarget(int NpcId,int DefinitionId,string Name,int X,int Y,int SceneRevision,long Presence);

/// <summary>Local original-metadata result; it does not represent a server cast or changed NPC.</summary>
public sealed record WorldNpcSkillInspection(string Name,bool WeaknessFound);
