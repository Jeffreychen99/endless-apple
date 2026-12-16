using Endless.Apple.Protocol;

/// <summary>One explicit OK on choice-free speech; never guesses an offered branch.</summary>
internal sealed class QuestAcknowledgeProbe
{
    private bool attempted, queued;
    private WorldQuestJournal? before;
    private int questId;
    private long? experience;
    public void Update(RechargedWorldState world)
    {
        if(attempted || world.QuestJournal is null || world.QuestDialogue is not {} dialog)return;
        attempted=true;
        if(dialog.Choices.Count!=0 || dialog.Titles.Count!=1)return;
        before=world.QuestJournal;questId=dialog.QuestId;experience=world.Experience?.Total;
        queued=world.RequestQuestReply(null);
    }
    public object Report(RechargedWorldState world) => new
    {
        attempted,queued,questId,
        journalRefreshed=queued && world.QuestJournal is not null && !ReferenceEquals(before,world.QuestJournal),
        before=before?.Entries.FirstOrDefault(q=>q.QuestId==questId),
        after=world.QuestJournal?.Entries.FirstOrDefault(q=>q.QuestId==questId),
        experienceBefore=experience,experienceAfter=world.Experience?.Total,
        itemAwardReceived=world.LastItemAward is not null
    };
}
