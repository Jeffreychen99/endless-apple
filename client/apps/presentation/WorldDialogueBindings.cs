using Endless.Apple.Protocol;
namespace Endless.Apple.iOS;

/// <summary>One HUD/session's conversation and quest response bindings.</summary>
internal static class WorldDialogueBindings
{
    internal static void Bind(RechargedWorldState state,GameHudView hud)
    {
        hud.QuestHistoryRequested+=()=>
        {
            state.RequestQuestHistory();
            hud.UpdateQuestHistory(state.QuestHistory,state.QuestHistoryPending,state.QuestHistoryStatus);
        };
        hud.QuestJournalRequested+=()=>
        {
            state.RequestJournal();
            hud.UpdateJournal(state.QuestJournal,state.QuestJournalStatus,state.PendingAbandonQuestId);
        };
        hud.QuestAbandonRequested+=(id,questState)=>
        {
            var accepted=state.RequestAbandonQuest(id,questState);
            hud.UpdateJournal(state.QuestJournal,accepted?state.QuestJournalStatus:"Quest changed or busy. Refresh Quests and try again.",state.PendingAbandonQuestId);
        };
        hud.DialogueDismissed+=state.DismissDialogue;
        hud.QuestReplyRequested+=id=>
        {
            if(!state.RequestQuestReply(id))hud.UpdateDialogue(state.QuestDialogue,state.DialogueStatus);
        };
        hud.QuestSelectionRequested+=id=>
        {
            if(!state.RequestQuestSelection(id))hud.UpdateDialogue(state.QuestDialogue,state.DialogueStatus);
        };
        hud.CanChooseQuestClass=state.CanChooseQuestClass;
        hud.QuestClassDismissed+=state.DismissDialogue;
        hud.QuestClassRequested+=id=>
        {
            state.RequestQuestClass(id);
        };
    }
}
