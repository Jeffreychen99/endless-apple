#if MACCATALYST
using Endless.Apple.Protocol;
namespace Endless.Apple.iOS;

public sealed partial class GameHudView
{
    private int? desktopTargetSpell;
    internal bool TryChooseDesktopTarget(int playerId,int? npcId)
    {
        if(desktopTargetSpell is not {} spell)return false;
        if(skillCanUse?.Invoke(spell)!=true){CancelTileSkillSelection();return true;}
        if(npcId is >=0 && ChooseNpcSkillTargets?.Invoke(spell)?.FirstOrDefault(t=>t.NpcId==npcId) is {} npc &&
            CanUseNpcSkill?.Invoke(spell,npc)==true)
        {
            CancelTileSkillSelection();
            NpcSkillRequested?.Invoke(spell,npc);
        }
        else if(playerId>0 && ChoosePlayerSkillTargets?.Invoke(spell)?.FirstOrDefault(t=>t.PlayerId==playerId) is {} player &&
            CanUsePlayerSkill?.Invoke(spell,player)==true)
        {
            CancelTileSkillSelection();
            PlayerSkillRequested?.Invoke(spell,player);
        }
        else SetWorldNotice("Choose a target within spell range.",NoticeSource.SkillTarget,true);
        return true;
    }
}
#endif
