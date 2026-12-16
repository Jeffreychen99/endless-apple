namespace Endless.Apple.Protocol;

/// <summary>Historical completion is feedback, never a reason to suppress a server conversation.</summary>
internal static class WorldConversationFeedback
{
    public static string? CompletedQuest(int? linkedQuest,WorldQuestJournal? active,WorldQuestHistory? completed,Func<int,string?>? name)
    {
        // Unknown active/history snapshots do not establish that a quest is finished.
        // Repeatable quests can be in both snapshots; active state takes precedence.
        if(linkedQuest is not >0 || active is null || completed is null
            || !completed.QuestIds.Contains(linkedQuest.Value)
            || active.Entries.Any(q=>q.QuestId==linkedQuest.Value))return null;
        var title=name?.Invoke(linkedQuest.Value);
        return string.IsNullOrWhiteSpace(title)?"This quest is completed.":$"Completed: {title}";
    }
}
