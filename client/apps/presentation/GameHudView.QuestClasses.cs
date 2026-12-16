using Endless.Apple.Protocol;
namespace Endless.Apple.iOS;
public sealed partial class GameHudView
{
    private ClassResetView questClasses=null!;
    private WorldQuestDialog? shownQuestClassOffer;
    private int? shownQuestClass;
    public event Action<int>? QuestClassRequested;
    public event Action? QuestClassDismissed;
    public Func<int,bool>? CanChooseQuestClass {get;set;}
    public void UpdateQuestClasses(WorldQuestDialog? offer,int? currentClass)
    {
        if(sceneLocked || offer is null || currentClass is null || CanChooseQuestClass is null)
        {shownQuestClassOffer=null;shownQuestClass=null;questClasses.Hide();return;}
        if(ReferenceEquals(shownQuestClassOffer,offer) && shownQuestClass==currentClass)return;
        shownQuestClassOffer=offer;shownQuestClass=currentClass;DismissChatKeyboard();StopControls();CancelItemChoices();
        questClasses.ShowQuest(currentClass.Value,CanChooseQuestClass,id=>QuestClassRequested?.Invoke(id),()=>QuestClassDismissed?.Invoke());
        BringSubviewToFront(questClasses);
    }
}
