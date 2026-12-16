namespace Endless.Apple.Protocol;

public sealed partial class RechargedWorldState
{
    public WorldQuestHistory? QuestHistory {get;private set;}
    public string? QuestHistoryStatus {get;private set;}
    public bool QuestHistoryPending {get;private set;}
    private long historyDeadline;
    public bool RequestQuestHistory()
    {
        if(!Entered || TransitionPending || CutsceneInputLocked || QuestHistoryPending)return false;
        if(!moves.Writer.TryWrite(new(CommandKind.QuestHistory,0,Generation:SceneRevision)))
        {QuestHistoryStatus="Busy. Refresh to retry.";return false;}
        QuestHistoryPending=true;historyDeadline=NowMilliseconds+10000;QuestHistoryStatus="Loading completed quests…";return true;
    }
    private void InterruptQuestHistory()
    {if(QuestHistoryPending){QuestHistoryPending=false;historyDeadline=0;QuestHistoryStatus="Refresh completed quests to retry.";}}
    private bool ExpireQuestHistory(long now)
    {
        if(!QuestHistoryPending || now<historyDeadline)return false;
        QuestHistoryPending=false;historyDeadline=0;QuestHistoryStatus="Completed quests did not respond. Refresh to retry.";return true;
    }
    private bool ApplyQuestHistory(ReadOnlySpan<byte> packet)
    {
        try{QuestHistory=WorldQuestHistory.Parse(packet);QuestHistoryStatus=null;RefreshPendingConversationFeedback();ReconcileQuestRepository(completedConfirmed:true);}
        catch(InvalidDataException){QuestHistoryStatus="Completed quests unavailable. Refresh to retry.";}
        QuestHistoryPending=false;historyDeadline=0;return true;
    }
}
