using Endless.Apple.Protocol;
namespace Endless.Apple.iOS;

public sealed partial class GameHudView
{
    private SkillTrainerView skillTrainerView=null!;
    private int learningResultRevision;
    private bool wasLearning,wasTrainerVisible;
    public event Action? SkillTrainerClosed;
    public event Action<WorldSkillOffer>? SkillLearningRequested;
#if MACCATALYST
    internal void ConfigureDesktopSkillRemoval(Func<WorldSkills?> roster,Func<WorldSkill,bool> allowed,Action<WorldSkill> remove)
    {
        skillTrainerView.OwnedSkills=roster;
        skillTrainerView.CanForget=allowed;
        skillTrainerView.ForgetRequested=remove;
    }
#endif
    private void SetupSkillTrainer(string root)
    {
        skillTrainerView=new(root,skills.Catalog,skills.Icon);AddSubview(skillTrainerView);
#if MACCATALYST
        skillTrainerView.ForgetPrompt=dialogs?.Find(127);
#endif
        skillTrainerView.Closed+=()=>SkillTrainerClosed?.Invoke();skillTrainerView.LearningRequested+=offer=>SkillLearningRequested?.Invoke(offer);
    }
    public void UpdateSkillTrainer(WorldSkillTrainer? trainer,WorldInventory? bag,string? status,bool pending,bool visible,
        Func<WorldSkillOffer,bool>? canLearn,Func<WorldSkillOffer,string?>? reason,int resultRevision=0,bool learning=false,bool learned=false)
    {
        visible&=!sceneLocked;
        if(!visible)
        {
            if(resultRevision!=learningResultRevision || wasLearning && !learning)SetWorldNotice(status,NoticeSource.SkillLearning,false);
            else if(learning && (!wasLearning || wasTrainerVisible))SetWorldNotice(status??"Learning…",NoticeSource.SkillLearning,true);
        }
        learningResultRevision=resultRevision;wasLearning=learning;wasTrainerVisible=visible;
        if(!visible && skillTrainerView.Hidden)return;
        if(skillTrainerView.Hidden && visible){DismissChatKeyboard();StopControls();DismissPlayerOptions();TransferOpened?.Invoke();quantityView.Hide();}
        skillTrainerView.Update(trainer,bag,status,pending,visible,canLearn,reason,learned);if(visible)BringSubviewToFront(skillTrainerView);
    }
}
