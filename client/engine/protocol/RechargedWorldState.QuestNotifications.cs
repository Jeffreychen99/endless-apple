namespace Endless.Apple.Protocol;

public sealed partial class RechargedWorldState
{
    public WorldQuestNotification? LastQuestNotification {get;private set;}
    public string? QuestNotificationIssue {get;private set;}
    public WorldQuestLimit? LastQuestLimit {get;private set;}
    private long questTaskUntil;
    public WorldQuestTaskNotice? VisibleQuestTask=>NowMilliseconds<questTaskUntil?LastQuestTaskNotice:null;
    public WorldQuestTaskNotice? LastQuestTaskNotice {get;private set;}
    private WorldQuestReward? questReward;
    private long rewardUntil;
    public WorldQuestReward? VisibleQuestReward=>NowMilliseconds<rewardUntil?questReward:null;
    public WorldQuestUpdate? LastQuestUpdate {get;private set;}
    // Session-local, explicit per-quest refusals only. No guessed reset deadline.
    public IReadOnlySet<int> UnavailableQuestOffers {get;private set;}=System.Collections.Frozen.FrozenSet<int>.Empty;
    private void SetQuestOfferUnavailable(int questId,bool unavailable)
    {
        if(UnavailableQuestOffers.Contains(questId)==unavailable)return;
        var updated=UnavailableQuestOffers.ToHashSet();
        if(unavailable)updated.Add(questId);else updated.Remove(questId);
        UnavailableQuestOffers=System.Collections.Frozen.FrozenSet.ToFrozenSet(updated);
        ResolveJournalOffer(QuestRepository);
    }
    private bool questJournalStale;
    private QuestOfferGroups? questOfferGroups;
    public WorldQuestRepository? QuestRepository {get;private set;}
    private void ReconcileQuestRepository(bool completedConfirmed=false)
    {
        if(QuestJournal is not null && QuestHistory is not null && !questJournalStale)
            QuestRepository=new(QuestJournal.Entries.GroupBy(q=>q.QuestId).ToDictionary(g=>g.Key,g=>g.First().StateId),
                !completedConfirmed && QuestRepository is {} known?known.Completed:QuestHistory.QuestIds){OfferGroups=questOfferGroups};
        ResolveJournalOffer(QuestRepository);
    }
    private bool ApplyQuestRepository(ReadOnlySpan<byte> packet)
    {
        try
        {
            var repository=WorldQuestRepository.Parse(packet);
            if(repository.OfferGroups is {} groups)questOfferGroups=groups;
            QuestRepository=repository with {OfferGroups=questOfferGroups};
            ResolveJournalOffer(QuestRepository);QuestNotificationIssue=null;
            QuestHistory=new(repository.Completed);QuestHistoryPending=false;historyDeadline=0;QuestHistoryStatus=null;RefreshPendingConversationFeedback();
            questJournalStale=true;journalRefreshDue=NowMilliseconds+300;
        }
        catch(InvalidDataException){QuestNotificationIssue="An unsupported quest notice was skipped.";}
        return true;
    }
    private bool ApplyQuestUpdate(ReadOnlySpan<byte> packet)
    {
        try
        {
            var update=WorldQuestUpdate.Parse(packet);
            QuestRepository=QuestRepository?.Update(update);
            if(update.Reward is {} reward)
            {
                questTaskUntil=0;questReward=reward;rewardUntil=NowMilliseconds+6500;Sound(120);
            }
            LastQuestUpdate=update;QuestNotificationIssue=null;
            LastQuestStateUpdate=update.QuestId;questJournalStale=true;journalRefreshDue=NowMilliseconds+300;
            if(update.Kind==QuestUpdateKind.Completed)
            {
                LastQuestNotification=new(update.QuestId,QuestNotificationKind.Completed);
                if(QuestHistory is not null && !QuestHistoryPending)QuestHistoryStatus="Refresh for recent completions.";
            }
            // Keep the complete objective/history snapshots until refreshed: a
            // numeric state has no objective text, and removal is not a failure
            // or an acknowledgement of an unrelated pending abandonment.
        }
        catch(InvalidDataException){QuestNotificationIssue="An unsupported quest notice was skipped.";}
        return true;
    }
    private bool ApplyQuestTaskNotice(ReadOnlySpan<byte> packet)
    {
        try
        {
            var notice=WorldQuestTaskNotice.Parse(packet);
            var matches=QuestJournal?.Entries.Where(e=>e.QuestId==notice.QuestId).Take(2).ToArray();
            LastQuestTaskNotice=notice.ForCharacter(Player?.Name,Player?.Gender,ConfirmedClassId is {} id?QuestClassName?.Invoke(id):null)
                .ForRequirements(matches?.Length==1?matches[0]:null,QuestItemName,QuestNpcName);
            questTaskUntil=notice.Visible?NowMilliseconds+6000:0;QuestNotificationIssue=null;
            if(QuestJournal is not null)journalRefreshDue=NowMilliseconds+300;
        }
        catch(InvalidDataException){QuestNotificationIssue="An unsupported quest notice was skipped.";}
        return true;
    }
    private bool ApplyQuestLimit(ReadOnlySpan<byte> packet)
    {
        try
        {
            var limit=WorldQuestLimit.Parse(packet);
            LastQuestLimit=limit;QuestNotificationIssue=null;
            if(limit.QuestId is {} questId)SetQuestOfferUnavailable(questId,true);
        }
        catch(InvalidDataException){QuestNotificationIssue="An unsupported quest notice was skipped.";}
        return true;
    }
    private bool ApplyQuestNotification(ReadOnlySpan<byte> packet)
    {
        try
        {
            var notice=WorldQuestNotification.Parse(packet);
            LastQuestNotification=notice;QuestNotificationIssue=null;
            if(notice.Kind==QuestNotificationKind.Started)
            {
                if(lastJournalOffer?.Value==notice.QuestId)lastJournalOffer=null;
                SetQuestOfferUnavailable(notice.QuestId,false);LastQuestStateUpdate=notice.QuestId;
                QuestRepository=null;questJournalStale=true;journalRefreshDue=NowMilliseconds+300;
            }
            if(notice.Kind is QuestNotificationKind.AlreadyStarted or QuestNotificationKind.AlreadyCompleted)
                SetQuestOfferUnavailable(notice.QuestId,true);
            // Refusal notices do not establish an active/completed-list snapshot
            // or acknowledge a submitted answer, abandonment or reward.
        }
        catch(InvalidDataException){QuestNotificationIssue="An unsupported quest notice was skipped.";}
        return true;
    }
}
